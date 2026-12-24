"""遥感影像批量预处理与 NDVI 计算流水线（rs_preprocess.py）。

【所属模块与职责】实现“遥感批量预处理与 NDVI”手动批处理流程：自动扫描单波段/多波段影像分组为景，
  执行 Landsat QA_PIXEL 或 Sentinel-2 SCL 云掩膜、反射率缩放、重投影对齐至统一 AOI 网格、
  NDVI 计算与统计，并维护支持增量跳过（skip_existing）的 manifest.json / manifest.csv。
【上游谁调用本文件】由 engine\\workflow_cli.py 在 pipeline=rs-preprocess 时调用。
【本文件向下调用谁】复用 common.py 的 build_grid / write_raster / write_csv / write_json；
  当启用云端导出时按需导入同目录 gee_export.export_scene()。
【核心运行流程】1.构建统一目标投影网格并扫描本地影像（可选叠加 GEE 合成下载）
  → 2.逐景识别波段与 QA 云掩膜，双线性重采样对齐至目标网格 → 3.计算 NDVI 并写出 GeoTIFF 与统计 JSON
  → 4.合并写入增量 manifest 并向 WorkflowResult 返回全部图层与指标。
"""

from __future__ import annotations

import csv
import os
import re
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import rasterio
from rasterio.enums import Resampling
from rasterio.features import geometry_mask
from rasterio.warp import reproject
from shapely.geometry import mapping

from .common import (
    Grid, WorkflowResult, build_grid, job_path, layer, metric, read_json, safe_name,
    write_csv, write_json, write_raster,
)

SUFFIXES = {".tif", ".tiff", ".vrt"}
BAND_SUFFIX = re.compile(r"(.+)_(SR_B\d{1,2}|B\d{1,2}A?|QA_PIXEL|QA_RADSAT|SCL|BQA)$", re.I)
QA_BANDS = {"QA_PIXEL": "landsat", "SCL": "scl", "QA_RADSAT": None, "BQA": None}
CSV_COLUMNS = ("output", "scene", "status", "sources", "mask", "scale", "ndvi", "ndvi_stats", "error")


@dataclass(frozen=True)
class Band:
    path: Path
    index: int
    name: str


def _band_name(value: str) -> str:
    value = value.strip().upper()
    return re.sub(r"^(SR_B|B)0+(\d+A?)$", r"\1\2", value)


def select_inputs(config: dict, output_dir: Path) -> list[Path]:
    values = config.get("input_paths") or []
    if not isinstance(values, list):
        raise ValueError("input_paths must be a JSON array")
    paths = [job_path(config, value) for value in values]
    if config.get("input_path"):
        paths.append(job_path(config, config["input_path"]))
    if config.get("input_dir"):
        directory = job_path(config, config["input_dir"])
        if not directory.is_dir():
            raise FileNotFoundError(f"Input directory does not exist: {directory}")
        if directory == output_dir or (config.get("recursive") and output_dir.is_relative_to(directory)):
            raise ValueError("The raster output directory must be outside the input scan")
        candidates = directory.rglob("*") if config.get("recursive") else directory.iterdir()
        paths.extend(path.resolve() for path in candidates if path.is_file() and path.suffix.lower() in SUFFIXES)
    return sorted(set(paths))


def collect_scenes(paths: list[Path]) -> tuple[dict[str, list[Band]], dict[str, str]]:
    """将待处理影像路径按文件名规则聚合为多景波段列表（兼容单波段拆文件与多波段合文件）。"""
    scenes: dict[str, list[Band]] = {}
    errors: dict[str, str] = {}
    parents: dict[str, Path] = {}
    for path in paths:
        name = path.stem
        try:
            name = safe_name(name)
            with rasterio.open(path, "r") as dataset:
                suffix = BAND_SUFFIX.fullmatch(path.stem) if dataset.count == 1 else None
                if suffix:
                    name, band = safe_name(suffix[1]), _band_name(suffix[2])
                    if (name.casefold() in parents and parents[name.casefold()] != path.parent
                            or any(item.name == band for item in scenes.get(name, []))):
                        raise ValueError("Duplicate scene name or band")
                    parents[name.casefold()] = path.parent
                    scenes.setdefault(name, []).append(Band(path, 1, band))
                else:
                    if name.casefold() in parents:
                        raise ValueError("Duplicate scene name")
                    parents[name.casefold()] = path.parent
                    scenes[name] = [
                        Band(path, index, _band_name(description or f"band_{index}"))
                        for index, description in enumerate(dataset.descriptions, 1)
                    ]
        except Exception as error:
            errors[name] = f"{path.name}: {error}"
    for name, bands in scenes.items():
        if len({band.path for band in bands}) > 1:
            def sort_band(band: Band) -> tuple[int, str]:
                match = re.search(r"\d+", band.name)
                return (int(match[0]) if match else 999, band.name)

            bands.sort(key=sort_band)
    return scenes, errors


def _mask_selection(config: dict, bands: list[Band]) -> tuple[str, Band | None]:
    mode = str(config.get("mask_mode", "auto") or "auto").lower()
    mode = {"qa_pixel": "landsat", "s2": "scl", "sentinel": "scl", "sentinel-2": "scl"}.get(mode, mode)
    if mode not in {"auto", "none", "scl", "landsat"}:
        raise ValueError(f"Unknown mask_mode: {mode}")
    if mode == "none":
        return mode, None
    if config.get("qa_band") is not None:
        value = config["qa_band"]
        if isinstance(value, int):
            if not 1 <= value <= len(bands):
                raise ValueError("qa_band is outside the scene band range")
            selected = bands[value - 1]
        else:
            selected = next((band for band in bands if band.name == _band_name(value)), None)
        if selected is None:
            raise ValueError(f"qa_band does not identify a scene band: {value}")
        kind = mode if mode != "auto" else QA_BANDS.get(selected.name)
        if kind is None:
            raise ValueError("An unlabeled QA band requires a mask_mode")
        return kind, selected
    for band in bands:
        kind = QA_BANDS.get(band.name)
        if kind is not None and mode in {"auto", kind}:
            return kind, band
    if mode != "auto":
        raise ValueError(f"No QA band matches mask_mode={mode}")
    return "none", None


def cloud_mask(values: np.ndarray, mode: str, scl_bad: list[int]) -> np.ndarray:
    missing = ~np.isfinite(values)
    codes = np.where(missing, 0, values).astype(np.uint32)
    if mode == "landsat":
        return missing | ((codes & 0b111111) != 0)
    return missing | np.isin(codes, scl_bad)


def _scale(config: dict, band: Band, source: rasterio.DatasetReader, mask_mode: str,
           all_names: set[str]) -> tuple[float, float, str]:
    mode = str(config.get("scale_mode", "auto") or "auto").lower()
    mode = {"s2": "sentinel", "sentinel-2": "sentinel", "landsat_c2": "landsat"}.get(mode, mode)
    if mode == "auto":
        scale, offset = source.scales[band.index - 1], source.offsets[band.index - 1]
        if scale != 1 or offset != 0:
            return scale, offset, "metadata"
        kind = np.dtype(source.dtypes[band.index - 1]).kind
        if kind in {"u", "i"} and band.name.startswith("SR_B"):
            mode = "landsat"
        elif kind in {"u", "i"} and (mask_mode == "scl" or {"B4", "B8"} <= all_names):
            mode = "sentinel"
        else:
            mode = "none"
    if mode == "landsat":
        return 0.0000275, -0.2, mode
    if mode == "sentinel":
        return 0.0001, 0.0, mode
    if mode == "none":
        return 1.0, 0.0, mode
    raise ValueError(f"Unknown scale_mode: {mode}")


def _aligned_band(band: Band, qa: Band | None, mask_mode: str, names: set[str],
                  config: dict, grid: Grid) -> tuple[np.ndarray, str]:
    dst = np.full((grid.height, grid.width), np.nan, dtype=np.float32)
    with rasterio.open(band.path, "r") as source:
        if source.crs is None:
            raise ValueError(f"Raster has no CRS: {band.path}")
        scale, offset, label = _scale(config, band, source, mask_mode, names)
        data = rasterio.band(source, band.index)
        src_nodata = source.nodatavals[band.index - 1]
        if qa is not None:
            data = source.read(band.index, masked=True, out_dtype="float32").filled(np.nan)
            with rasterio.open(qa.path, "r") as quality:
                if quality.crs is None:
                    raise ValueError(f"QA raster has no CRS: {qa.path}")
                codes = np.full(source.shape, np.nan, dtype=np.float32)
                reproject(rasterio.band(quality, qa.index), codes, dst_transform=source.transform,
                          dst_crs=source.crs, dst_nodata=np.nan, resampling=Resampling.nearest)
            data[cloud_mask(codes, mask_mode, config.get("scl_bad_classes", [0, 1, 3, 7, 8, 9, 10, 11]))] = np.nan
            src_nodata = np.nan
        reproject(data, dst, src_transform=source.transform, src_crs=source.crs, src_nodata=src_nodata,
                  dst_transform=grid.transform, dst_crs=grid.raster_crs, dst_nodata=np.nan,
                  resampling=Resampling.bilinear)
    if scale != 1 or offset != 0:
        dst *= scale
        dst += offset
    return dst, label


def ndvi_indices(config: dict, names: list[str]) -> tuple[int, int]:
    pairs = (("SR_B4", "SR_B5"), ("B4", "B8"), ("B4", "B5"))
    detected = next(((names.index(red) + 1, names.index(nir) + 1)
                     for red, nir in pairs if red in names and nir in names),
                    (1, 2) if len(names) == 2 else (None, None))
    red, nir = (config.get("red_band", detected[0]), config.get("nir_band", detected[1]))
    if any(type(index) is not int or not 1 <= index <= len(names) for index in (red, nir)) or red == nir:
        raise ValueError("NDVI requires distinct 1-based Red and NIR bands present in the aligned image")
    return red - 1, nir - 1


def calculate_ndvi(red: np.ndarray, nir: np.ndarray, clip: bool = True) -> np.ndarray:
    """按 (NIR - Red) / (NIR + Red) 计算 NDVI，分母为零或无效像元置 NaN 并可选裁剪至 [-1, 1]。"""
    denominator = nir + red
    valid = np.isfinite(red) & np.isfinite(nir) & (denominator != 0)
    values = np.full(red.shape, np.nan, dtype=np.float32)
    np.divide(nir - red, denominator, out=values, where=valid)
    values[~np.isfinite(values)] = np.nan
    if clip:
        np.clip(values, -1, 1, out=values)
    return values


def ndvi_stats(values: np.ndarray, grid: Grid) -> dict:
    valid = values[np.isfinite(values)]
    height, width = values.shape
    return {
        "crs": grid.crs.to_string(), "bounds": grid.bounds, "width": width, "height": height,
        "min": float(valid.min()) if valid.size else None, "max": float(valid.max()) if valid.size else None,
        "mean": float(valid.mean(dtype=np.float64)) if valid.size else None,
        "std": float(valid.std(dtype=np.float64)) if valid.size else None,
        "total_pixels": values.size, "valid_pixels": valid.size,
        "valid_percentage": 100 * valid.size / values.size,
    }


def _manifest_rows(directory: Path) -> list[dict]:
    csv_path = directory / "manifest.csv"
    json_path = directory / "manifest.json"
    rows = []
    if csv_path.is_file():
        with csv_path.open(encoding="utf-8-sig", newline="") as stream:
            rows.extend(csv.DictReader(stream))
    if json_path.is_file():
        document = read_json(json_path)
        rows.extend(document["rows"] if isinstance(document, dict) else document)
    return rows


def _merge_manifest(directory: Path, new_rows: list[dict]) -> None:
    merged: dict[str, dict] = {}
    for row in (*_manifest_rows(directory), *new_rows):
        path = row.get("output")
        if not isinstance(path, str) or not path or None in row:
            raise ValueError("Manifest row is missing an output path or has invalid columns")
        key = os.path.normcase(str((directory / path).resolve()))
        merged[key] = {**merged.get(key, {}), **row}
    rows = list(merged.values())
    fields = list(dict.fromkeys((*CSV_COLUMNS, *(name for row in rows for name in row))))
    write_json(directory / "manifest.json", rows)
    write_csv(directory / "manifest.csv", rows, fields)


def _process_scene(config: dict, grid: Grid, bounds_mask: np.ndarray, bands: list[Band],
                   aligned: Path, ndvi: Path | None, statistics: Path | None) -> tuple[str, list[str], dict | None]:
    mask_kind, qa = _mask_selection(config, bands)
    data_bands = [band for band in bands if band != qa and band.name not in QA_BANDS]
    if not data_bands:
        raise ValueError("Scene contains no spectral bands")
    names = [band.name for band in data_bands]
    values = np.empty((len(names), grid.height, grid.width), dtype=np.float32)
    scales = []
    for i, band in enumerate(data_bands):
        values[i], scale = _aligned_band(band, qa, mask_kind, set(names), config, grid)
        values[i, ~bounds_mask] = np.nan
        scales.append(scale)
    if not np.isfinite(values).any():
        raise ValueError("Scene has no valid raster coverage within the AOI")
    stats = None
    if ndvi is not None and statistics is not None:
        red, nir = ndvi_indices(config, names)
        vegetation = calculate_ndvi(values[red], values[nir], config.get("clip_ndvi", True))
        stats = ndvi_stats(vegetation, grid)
        write_raster(ndvi, vegetation, grid.raster_crs, grid.transform, np.nan, ["NDVI"])
        write_json(statistics, stats)
    write_raster(aligned, values, grid.raster_crs, grid.transform, np.nan, names)
    return mask_kind, scales, stats


def run(config: dict, result: WorkflowResult) -> None:
    """遥感批量预处理流水线入口：完成网格对齐、云掩膜、缩放、NDVI 统计与增量清单合并。"""
    grid = build_grid(config)
    result.metrics.extend(metric("grid", key, value) for key, value in grid.describe().items())
    paths = select_inputs(config, result.run_dir)
    pending = False
    export_failed = False
    if config.get("enable_gee_export"):
        from .gee_export import export_scene

        try:
            export = export_scene(config, grid, result.run_dir)
            result.metrics.extend(metric("gee_export", key, value) for key, value in export.items())
            if export.get("path"):
                paths = sorted(set([*paths, Path(export["path"])]))
            else:
                pending = True
                result.warnings.append("Earth Engine Drive export is queued")
        except Exception as error:
            export_failed = True
            result.errors.append(f"Earth Engine export: {error}")

    scenes, errors = collect_scenes(paths)
    mask = geometry_mask([mapping(grid.geometry)], (grid.height, grid.width), grid.transform, invert=True)
    rows = []
    completed = skipped = 0
    for name in sorted(set(scenes) | set(errors)):
        aligned = result.run_dir / f"{safe_name(name)}_aligned.tif"
        ndvi = result.run_dir / f"{safe_name(name)}_ndvi.tif" if config.get("compute_ndvi", True) else None
        statistics = ndvi.with_name(f"{ndvi.stem}_stats.json") if ndvi else None
        bands = scenes.get(name, [])
        row = {"scene": name, "output": str(aligned), "sources": sorted({str(band.path) for band in bands})}
        try:
            if name in errors:
                raise ValueError(errors[name])
            if config.get("skip_existing") and aligned.is_file() and (
                    ndvi is None or (ndvi.is_file() and statistics.is_file())):
                row["status"] = "skipped"
                stats = read_json(statistics) if statistics else None
                skipped += 1
            else:
                mask_kind, scales, stats = _process_scene(config, grid, mask, bands, aligned, ndvi, statistics)
                row.update(status="completed", mask=mask_kind, scale=scales)
                completed += 1
            row.update(ndvi=str(ndvi) if ndvi else None, ndvi_stats=str(statistics) if statistics else None,
                       error="")
            result.layers.append(layer(aligned, "aligned", "multiband", np.nan))
            if stats is not None and ndvi is not None:
                result.layers.append(layer(ndvi, "ndvi", "ndvi", np.nan))
                result.metrics.extend(metric(name, key, stats[key], "%" if key == "valid_percentage" else "")
                                      for key in ("min", "max", "mean", "std", "valid_pixels", "valid_percentage"))
        except Exception as error:
            row.update(status="failed", error=str(error))
            result.errors.append(f"{name}: {error}")
        rows.append(row)
    if rows:
        _merge_manifest(result.run_dir, rows)
        result.manifest_json = str(result.run_dir / "manifest.json")
        result.stats_csv = str(result.run_dir / "manifest.csv")
    failed = len(rows) - completed - skipped
    if completed + skipped:
        code = 2 if failed or pending or export_failed else 0
    else:
        code = 2 if pending else 1
        if not rows and not pending and not export_failed:
            result.errors.append("No local raster scenes were found")
    result.finish(code, f"Scenes completed: {completed}, skipped: {skipped}, failed: {failed}")
