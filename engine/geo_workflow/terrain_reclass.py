"""地形因子提取与地类重分类流水线（terrain_reclass.py）。

【所属模块与职责】基于输入 DEM 自动计算 Horn 3×3 窗口坡度、坡向（兼顾投影坐标系与地理坐标系椭球距）、
  17 类坡向重分类、5 级高程重分类（等间距或自然断点 DP），并可选将土地覆盖栅格重采样对齐后按映射表重分类与统计面积。
【上游谁调用本文件】由 engine\\workflow_cli.py 在 pipeline=terrain-reclass 时调用。
【本文件向下调用谁】复用 common.py 的 job_path / write_raster / write_csv / write_json / layer / metric，
  底层基于 numpy / rasterio / pyproj 完成数值与投影运算。
【核心运行流程】1.读取 DEM 并计算逐像元物理距离 dx/dy → 2.执行 Horn 算法输出坡度/坡向及 17 类坡向与 5 级高程
  → 3.若提供土地覆盖栅格则最近邻对齐并按分类表映射 → 4.输出全部 GeoTIFF、terrain_stats.csv/json 与面积指标。
"""

from __future__ import annotations

import csv
import re
from pathlib import Path

import numpy as np
import rasterio
from affine import Affine
from pyproj import CRS
from rasterio.enums import Resampling
from rasterio.warp import reproject

from .common import WorkflowResult, job_path, layer, metric, read_json, write_csv, write_json, write_raster

TERRAIN_NODATA = -9999.0
CLASS_COLUMNS = ("layer", "class_id", "label", "pixel_count", "share_pct", "area_km2")


def pixel_dimensions(transform: Affine, crs: CRS, height: int) -> tuple[np.ndarray | float, np.ndarray | float]:
    if crs.is_projected:
        factor = crs.axis_info[0].unit_conversion_factor
        return factor * np.hypot(transform.a, transform.d), factor * np.hypot(transform.b, transform.e)
    if not crs.is_geographic or transform.b or transform.d or transform.a <= 0 or transform.e >= 0:
        raise ValueError("Geographic DEMs require a north-up longitude/latitude raster")
    converter = crs.axis_info[0].unit_conversion_factor * 180 / np.pi
    lat = (transform.f + (np.arange(height) + 0.5) * transform.e) * converter
    lon = np.full_like(lat, (transform.c + transform.a / 2) * converter)
    step_x, step_y = transform.a * converter, abs(transform.e * converter)
    geod = crs.get_geod()
    _, _, dx = geod.inv(lon - step_x / 2, lat, lon + step_x / 2, lat)
    _, _, dy = geod.inv(lon, lat - step_y / 2, lon, lat + step_y / 2)
    if not (np.isfinite(dx).all() and np.isfinite(dy).all() and (dx > 0).all() and (dy > 0).all()):
        raise ValueError("Geographic DEM has invalid pixel distances")
    return dx, dy


def horn_terrain(data: np.ndarray, valid: np.ndarray, transform: Affine, crs: CRS,
                 dx: np.ndarray | float, dy: np.ndarray | float) -> tuple[np.ndarray, np.ndarray]:
    """按 256 行分块执行经典 Horn 3×3 差分窗口计算坡度（度）与坡向（0–360°，平地=-1）。"""
    slope = np.full(data.shape, TERRAIN_NODATA, dtype=np.float32)
    aspect = np.full_like(slope, TERRAIN_NODATA)
    determinant = transform.a * transform.e - transform.b * transform.d
    if not np.isfinite(determinant) or determinant == 0:
        raise ValueError("DEM has a singular transform")
    factor = crs.axis_info[0].unit_conversion_factor
    for first in range(1, data.shape[0] - 1, 256):
        last = min(data.shape[0] - 1, first + 256)
        top, mid, bot = data[first - 1:last - 1], data[first:last], data[first + 1:last + 1]
        vtop, vmid, vbot = valid[first - 1:last - 1], valid[first:last], valid[first + 1:last + 1]
        neighborhood = (vtop[:, :-2] & vtop[:, 1:-1] & vtop[:, 2:]
                        & vmid[:, :-2] & vmid[:, 1:-1] & vmid[:, 2:]
                        & vbot[:, :-2] & vbot[:, 1:-1] & vbot[:, 2:])
        dcol = ((top[:, 2:] - top[:, :-2]) + 2 * (mid[:, 2:] - mid[:, :-2])
                + (bot[:, 2:] - bot[:, :-2])) / 8
        drow = ((bot[:, :-2] - top[:, :-2]) + 2 * (bot[:, 1:-1] - top[:, 1:-1])
                + (bot[:, 2:] - top[:, 2:])) / 8
        if crs.is_projected:
            east = (transform.e * dcol - transform.d * drow) / (determinant * factor)
            north = (transform.a * drow - transform.b * dcol) / (determinant * factor)
        else:
            east = dcol / dx[first:last, np.newaxis]
            north = -drow / dy[first:last, np.newaxis]
        gradient = np.hypot(east, north)
        angles = np.degrees(np.arctan2(-east, -north)) % 360
        angles[gradient == 0] = -1.0
        slope[first:last, 1:-1][neighborhood] = np.degrees(np.arctan(gradient[neighborhood]))
        aspect[first:last, 1:-1][neighborhood] = angles[neighborhood]
    return slope, aspect


def aspect_classes(aspect: np.ndarray) -> np.ndarray:
    output = np.zeros(aspect.shape, dtype=np.uint8)
    output[aspect == -1] = 1
    for first in range(0, aspect.shape[0], 256):
        subset = aspect[first:first + 256]
        valid = (subset >= 0) & (subset <= 360)
        output[first:first + 256][valid] = 2 + np.minimum(15, (subset[valid] / 22.5).astype(np.uint8))
    return output


def _natural_breaks(values: np.ndarray) -> np.ndarray:
    levels, counts = np.unique(values, return_counts=True)
    if levels.size > 512:
        counts, edges = np.histogram(values, bins=512)
        levels = (edges[:-1].astype(np.float64) + edges[1:]) / 2
        levels, counts = levels[counts > 0], counts[counts > 0]
    groups = min(5, levels.size)
    if groups <= 1:
        return np.array([], dtype=float)
    levels = levels.astype(np.float64)
    weight = np.r_[0, counts.cumsum(dtype=np.float64)]
    total = np.r_[0, (counts * levels).cumsum()]
    squares = np.r_[0, (counts * levels**2).cumsum()]
    cost = np.full((groups + 1, levels.size + 1), np.inf)
    split = np.zeros(cost.shape, dtype=int)
    cost[0, 0] = 0
    for number in range(1, groups + 1):
        for end in range(number, levels.size + 1):
            starts = slice(number - 1, end)
            variance = squares[end] - squares[starts] - (
                (total[end] - total[starts])**2 / (weight[end] - weight[starts])
            )
            candidates = cost[number - 1, starts] + variance
            idx = int(np.argmin(candidates))
            cost[number, end] = candidates[idx]
            split[number, end] = number - 1 + idx
    end = levels.size
    boundaries = []
    for number in range(groups, 1, -1):
        end = split[number, end]
        boundaries.append((levels[end - 1] + levels[end]) / 2)
    return np.array(boundaries[::-1])


def elevation_classes(data: np.ndarray, valid: np.ndarray, method: str) -> tuple[np.ndarray, list[float]]:
    """支持 equal_interval（等间距）与 natural_breaks（最优自然断点）将高程划分为 1–5 级。"""
    values = data[valid]
    if not values.size:
        raise ValueError("DEM has no valid elevation cells")
    if method == "equal_interval":
        low, high = float(values.min()), float(values.max())
        cuts = np.linspace(low, high, 6)[1:-1] if high > low else np.array([])
    elif method == "natural_breaks":
        cuts = _natural_breaks(values)
    else:
        raise ValueError(f"Unsupported dem_reclass_method: {method}")
    output = np.zeros(data.shape, dtype=np.uint8)
    output[valid] = np.searchsorted(cuts, values, side="right") + 1
    return output, cuts.tolist()


def _landcover_table(config: dict) -> dict[int, tuple[int, str]]:
    if config.get("class_table_path"):
        path = job_path(config, config["class_table_path"])
        if path.suffix.lower() == ".json":
            raw = read_json(path)
        elif path.suffix.lower() == ".csv":
            with path.open(encoding="utf-8-sig", newline="") as stream:
                raw = {row["code"]: row for row in csv.DictReader(stream)}
        else:
            raw = {}
            for line in path.read_text(encoding="utf-8-sig").splitlines():
                if line.strip():
                    match = re.fullmatch(r"\s*(\d+)[.、:：\s]+\s*(.+?)\s*", line)
                    if match is None:
                        raise ValueError(f"Unrecognized landcover table row: {line}")
                    raw[match[1]] = match[2]
    else:
        raw = config.get("landcover_mapping", config.get("class_mapping", {}))
    table = {}
    for key, descriptor in raw.items():
        code = int(key)
        if isinstance(descriptor, dict):
            target = int(descriptor.get("class_id") or code)
            label = str(descriptor.get("label") or target)
        elif isinstance(descriptor, int):
            target, label = descriptor, str(descriptor)
        else:
            target, label = code, str(descriptor)
        if not 1 <= target <= 255:
            raise ValueError(f"Landcover target class must be within 1 to 255: {target}")
        table[code] = (target, label)
    return table


def _aligned_landcover(config: dict, result: WorkflowResult, shape: tuple[int, int],
                       crs: rasterio.crs.CRS, transform: Affine) -> tuple[np.ndarray, dict[int, str]]:
    path = job_path(config, config["landcover_path"])
    aligned = np.full(shape, np.nan, dtype=np.float32)
    with rasterio.open(path, "r") as source:
        if source.crs is None:
            raise ValueError("Landcover raster has no CRS")
        reproject(rasterio.band(source, 1), aligned, dst_transform=transform, dst_crs=crs,
                  dst_nodata=np.nan, resampling=Resampling.nearest)
    valid = np.isfinite(aligned) & (aligned != 0)
    values = np.unique(aligned[valid])
    if not values.size or np.any(values != values.astype(int)):
        raise ValueError("Aligned landcover has no valid categorical coverage or includes fractional classes")
    table = _landcover_table(config) or {int(code): (int(code), str(int(code))) for code in values}
    output = np.zeros(shape, dtype=np.uint8)
    labels: dict[int, str] = {}
    unknown = []
    for code in table:
        target, label = table[code]
        if not 1 <= target <= 255:
            raise ValueError(f"Landcover class is outside the byte range: {target}")
        labels.setdefault(target, label)
        output[valid & (aligned == code)] = target
    for code in values:
        if int(code) not in table:
            unknown.append(int(code))
    if not output.any():
        raise ValueError("No aligned landcover pixels match the configured class mapping")
    if unknown:
        result.warnings.append(f"Unmapped landcover classes assigned NoData: {unknown}")
    return output, labels


def class_statistics(name: str, classes: np.ndarray, labels: dict[int, str],
                     area: np.ndarray | float) -> list[dict]:
    counts = np.bincount(classes.ravel(), minlength=256)
    pixels = int(counts[1:].sum())
    if np.ndim(area) == 0:
        areas = counts * area
    else:
        areas = np.zeros(256, dtype=float)
        for row, pixel_area in zip(classes, area, strict=True):
            areas += np.bincount(row, minlength=256) * pixel_area
    return [
        {"layer": name, "class_id": value, "label": label, "pixel_count": int(counts[value]),
         "share_pct": float(100 * counts[value] / pixels) if pixels else 0.0,
         "area_km2": float(areas[value]) / 1_000_000}
        for value, label in sorted(labels.items())
    ]


def run(config: dict, result: WorkflowResult) -> None:
    """地形与地类重分类流水线入口：输出坡度、坡向、17类坡向、5级高程及可选地类统计。"""
    dem_path = job_path(config, config["dem_path"])
    with rasterio.open(dem_path, "r") as source:
        if source.crs is None:
            raise ValueError("DEM raster has no CRS")
        raster_crs, transform = source.crs, source.transform
        crs = CRS.from_wkt(raster_crs.to_wkt())
        data = source.read(1, masked=True, out_dtype="float32").filled(np.nan)
    valid = np.isfinite(data)
    minimum = config.get("dem_min_valid", 0.0)
    if minimum is not None:
        valid &= data >= float(minimum)
    dx, dy = pixel_dimensions(transform, crs, data.shape[0])
    if crs.is_geographic:
        result.warnings.append("Geographic DEM distances and pixel area use row-wise ellipsoidal estimates")
        pixel_area = dx * dy
    else:
        pixel_area = abs(transform.a * transform.e - transform.b * transform.d) * crs.axis_info[0].unit_conversion_factor**2
    dem_classes, breaks = elevation_classes(data, valid, config.get("dem_reclass_method", "equal_interval"))
    slope, aspect = horn_terrain(data, valid, transform, crs, dx, dy)
    if not (slope != TERRAIN_NODATA).any():
        result.warnings.append("DEM lacks complete valid 3×3 neighborhoods")

    def save(name: str, values: np.ndarray, hint: str, nodata: float | int) -> None:
        path = result.run_dir / f"{name}.tif"
        inputs = {dem_path}
        if config.get("landcover_path"):
            inputs.add(job_path(config, config["landcover_path"]))
        if path.resolve() in inputs:
            raise ValueError(f"Output resolves to an input raster: {path}")
        write_raster(path, values, raster_crs, transform, nodata)
        result.layers.append(layer(path, name, hint, nodata))

    save("slope", slope, "continuous", TERRAIN_NODATA)
    save("aspect", aspect, "aspect", TERRAIN_NODATA)
    classes = aspect_classes(aspect)
    save("aspect_reclass_17", classes, "categorical", 0)
    save("dem_reclass_5", dem_classes, "categorical", 0)
    aspect_labels = {1: "平地", **{i + 2: f"{i * 22.5:g}°–{(i + 1) * 22.5:g}°" for i in range(16)}}
    rows = class_statistics("aspect_reclass_17", classes, aspect_labels, pixel_area)
    rows.extend(class_statistics("dem_reclass_5", dem_classes, {i: str(i) for i in range(1, 6)}, pixel_area))

    if config.get("landcover_path"):
        try:
            landcover, labels = _aligned_landcover(config, result, data.shape, raster_crs, transform)
            save("landcover_classes", landcover, "categorical", 0)
            rows.extend(class_statistics("landcover_classes", landcover, labels, pixel_area))
        except Exception as error:
            result.errors.append(f"Landcover: {error}")

    csv_path, json_path = (result.run_dir / "terrain_stats.csv", result.run_dir / "terrain_stats.json")
    write_csv(csv_path, rows, CLASS_COLUMNS)
    write_json(json_path, {"crs": crs.to_string(), "dem_class_breaks": breaks, "classes": rows})
    result.stats_csv, result.report_json = str(csv_path), str(json_path)
    result.metrics.extend(metric(row["layer"], row["label"], row["area_km2"], "km²") for row in rows)
    result.finish(2 if result.errors else 0, f"Terrain raster products: {len(result.layers)}")
