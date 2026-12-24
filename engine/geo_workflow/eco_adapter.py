"""传统五因子生态敏感性引擎适配器（eco_adapter.py）。

【所属模块与职责】桥接手动批处理工作台的“生态敏感性五因子评价”选项卡与外部遗留 eco_factors 包，
  支持 100m 严格 NoData 规则下的验证(validate)、探源(probe)、拉取(fetch)、对齐(align)、
  综合评价(evaluate)以及独立 5×5 AHP 权重与 CR 一致性计算。
【上游谁调用本文件】由 engine\\workflow_cli.py 在 pipeline=eco-evaluate 或 ahp 子命令时调用。
【本文件向下调用谁】通过 importlib 按独立别名动态加载 eco_engine_dir 下的 eco_factors 包
  （config / evaluation / aoi / pipeline 模块），并复用 common.py 写出结果表与 JSON。
【核心运行流程】1.校验运行目录与输入目录隔离及 100m 正北网格约束 → 2.动态加载 eco_factors 执行对应 action
  → 3.将最终敏感性分级图、得分图、五因子分类图与面积统计 CSV 注册到 WorkflowResult → 4.返回退出码(0/1/2)。
"""

from __future__ import annotations

import hashlib
import importlib
import importlib.util
import math
import sys
from copy import deepcopy
from pathlib import Path
from threading import RLock
from types import ModuleType

import numpy as np
import rasterio

from .common import WorkflowResult, job_path, layer, metric, write_csv, write_json

DEFAULT_ENGINE_DIR = Path("eco_factors")
FACTORS = ("dem", "slope", "population_density", "ndvi", "landcover")
_IMPORT_LOCK = RLock()


def _library(config: dict, *modules: str) -> tuple[ModuleType, ...]:
    root = job_path(config, config.get("eco_engine_dir") or DEFAULT_ENGINE_DIR)
    package = root if root.name == "eco_factors" else root / "eco_factors"
    initializer = package / "__init__.py"
    if not initializer.is_file():
        raise FileNotFoundError(f"Missing eco_factors package: {initializer}")
    alias = "_geo_workflow_eco_" + hashlib.sha256(str(package).encode("utf-8")).hexdigest()[:16]
    with _IMPORT_LOCK:
        previous = sys.dont_write_bytecode
        sys.dont_write_bytecode = True
        try:
            if alias not in sys.modules:
                spec = importlib.util.spec_from_file_location(
                    alias, initializer, submodule_search_locations=[str(package)]
                )
                module = importlib.util.module_from_spec(spec)
                sys.modules[alias] = module
                try:
                    spec.loader.exec_module(module)
                except Exception:
                    sys.modules.pop(alias, None)
                    raise
            return tuple(importlib.import_module(f".{name}", alias) for name in modules)
        finally:
            sys.dont_write_bytecode = previous


def compute_ahp(config: dict, matrix: list) -> dict:
    """校验 5×5 正互反判断矩阵并委托外部 eco_factors.evaluation 计算权重与 CR。"""
    values = np.asarray(matrix, dtype=np.float64)
    if (values.shape != (5, 5) or not np.isfinite(values).all() or (values <= 0).any()
            or not np.allclose(np.diag(values), 1, atol=1e-8, rtol=0)):
        raise ValueError("AHP requires a finite, positive 5×5 matrix with diagonal entries equal to 1")
    evaluation, = _library(config, "evaluation")
    return evaluation.compute_ahp_weights(values.tolist())


def _config_for_library(config: dict, directory: Path, action: str) -> dict:
    native_config, evaluation = _library(config, "config", "evaluation")
    payload = deepcopy(config.get("eco_config") or {})
    for key in native_config.DEFAULT_CONFIG:
        if key in config:
            payload[key] = deepcopy(config[key])
    if float(payload.get("resolution_m", 100)) != 100:
        raise ValueError("Ecological analysis requires 100 m resolution")
    payload["resolution_m"] = 100
    payload["factors"] = dict.fromkeys(FACTORS, True)
    payload["output_dir"] = str(directory)
    if action == "evaluate" and "aoi" not in payload:
        # The evaluator obtains the grid from the processed rasters.
        payload["aoi"] = {"mode": "bbox", "bbox": [0.0, 0.0, 1.0, 1.0], "crs": "EPSG:4326"}
    aoi = payload.get("aoi", {})
    if aoi.get("path"):
        aoi["path"] = str(job_path(config, aoi["path"]))
    settings = payload.setdefault("evaluation", {})
    settings["rules"] = deepcopy(evaluation.DEFAULT_RULES)
    settings["strict_nodata"] = True
    if settings.get("ahp_matrix") is not None:
        compute_ahp(config, settings["ahp_matrix"])
    return native_config.normalize_config(payload)


def _validate_processed(directory: Path) -> None:
    for factor in FACTORS:
        with rasterio.open(directory / f"{factor}.tif", "r") as source:
            if source.crs is None or not source.crs.is_projected:
                raise ValueError(f"{factor} requires a projected CRS in meters")
            _, scale = source.crs.linear_units_factor
            if (not math.isclose(scale, 1, rel_tol=1e-9)
                    or not np.allclose([source.transform.a, source.transform.e,
                                       source.transform.b, source.transform.d], [100, -100, 0, 0])):
                raise ValueError(f"{factor} requires a north-up 100 m grid")


def _publish_evaluation(report: dict, result: WorkflowResult, directory: Path) -> None:
    outputs = report["outputs"]
    result.layers.extend([
        layer(Path(outputs["final_class"]), "sensitivity_class", "categorical", 255),
        layer(Path(outputs["score"]), "sensitivity_score", "continuous", np.nan),
    ])
    for factor in FACTORS:
        path = Path(outputs["reclass_dir"]) / f"{factor}_class.tif"
        result.layers.append(layer(path, f"{factor}_class", "categorical", 255))
    pixel_area = report["grid"]["pixel_area_km2"]
    rows = []
    for factor in (*FACTORS, "final"):
        if factor == "final":
            counts, shares = report["final_class_counts"], report["final_class_share_pct"]
        else:
            summary = report["factor_rules"][factor]
            counts, shares = summary["class_counts"], summary["class_share_pct"]
        rows.extend({"factor": factor, "class_id": int(key), "pixel_count": count,
                     "share_pct": shares[key], "area_km2": count * pixel_area}
                    for key, count in counts.items())
    stats = result.run_dir / "eco_stats.csv"
    write_csv(stats, rows, ("factor", "class_id", "pixel_count", "share_pct", "area_km2"))
    result.stats_csv = str(stats)
    result.report_json = str(directory / "evaluation_report.json")
    result.metrics.extend(metric("eco_class_pixels", key, count, "pixels")
                          for key, count in report["final_class_counts"].items())
    result.metrics.extend(metric("ahp_weights", name, weight) for name, weight in report["weights"].items())
    result.metrics.extend(metric("ahp", key, value) for key, value in report["ahp"].items() if value is not None)
    result.metrics.append(metric("eco_grid", "valid_area", report["grid"]["valid_area_km2"], "km²"))
    if not report["grid"]["valid_pixel_count"]:
        result.errors.append("The five factors have no common valid pixels")
    if not all(report["final_class_counts"].values()):
        result.warnings.append("Some of the five final classes have no pixels")


def run(config: dict, result: WorkflowResult, log) -> None:
    """执行传统生态评价动作（ahp / validate / probe / fetch / align / evaluate）并回填结果契约。"""
    action = config.get("action", "evaluate")
    root = job_path(config, config.get("eco_engine_dir") or DEFAULT_ENGINE_DIR)
    if result.run_dir.is_relative_to(root):
        raise ValueError("Ecological run output must be outside the legacy engine directory")
    if action == "ahp":
        matrix = config.get("matrix", config.get("ahp_matrix"))
        report = compute_ahp(config, matrix)
        path = result.run_dir / "ahp_report.json"
        write_json(path, report)
        result.report_json = str(path)
        result.metrics.extend(metric("ahp_weights", name, weight) for name, weight in report["weights"].items())
        result.metrics.extend(metric("ahp", key, value) for key, value in report.items() if key != "weights")
        if not report["consistent"]:
            result.warnings.append("AHP consistency ratio is at least 0.10")
        result.finish(0, "AHP weights calculated")
        return
    if action not in {"validate", "probe", "fetch", "align", "evaluate"}:
        raise ValueError(f"Unsupported ecological action: {action}")
    if action in {"probe", "fetch"} and not config.get("enable_gee_export"):
        raise ValueError("Online ecological actions require enable_gee_export=true")

    native = _config_for_library(config, result.run_dir, action)
    if action == "evaluate":
        processed = job_path(config, config["processed_dir"])
        if result.run_dir.is_relative_to(processed) or processed.is_relative_to(result.run_dir):
            raise ValueError("Processed factor and evaluation directories must be separate")
        _validate_processed(processed)
        evaluation, = _library(config, "evaluation")
        report = evaluation.evaluate_factors(native, processed, result.run_dir)
        _publish_evaluation(report, result, result.run_dir)
        if native["evaluation"]["mode"] == "auto" and not (
                (config.get("evaluation") or (config.get("eco_config") or {}).get("evaluation", {}))
                .get("ahp_matrix")):
            result.warnings.append("The inherited default AHP matrix is for demonstration")
        result.finish(1 if result.errors else 0, "Ecological sensitivity evaluation finished")
        return
    if action == "validate":
        aoi, = _library(config, "aoi")
        grid = aoi.build_grid(native)
        report = {"crs": grid.target_crs, "transform": grid.gee_transform, "bounds": grid.bounds,
                  "width": grid.width, "height": grid.height, "area_km2": grid.area_km2}
    else:
        pipeline, = _library(config, "pipeline")
        if action == "probe":
            report = pipeline.probe_sources(native, project=native.get("ee_project"), logger=log)
        elif action == "fetch":
            report = pipeline.run_pipeline(native, project=native.get("ee_project"), logger=log)
        else:
            inputs = job_path(config, config["input_dir"])
            if result.run_dir.is_relative_to(inputs):
                raise ValueError("Ecological alignment output must be outside the input directory")
            report = pipeline.align_existing_files(native, inputs, logger=log)
    path = result.run_dir / f"eco_{action}_report.json"
    write_json(path, report)
    result.report_json = str(path)
    code = 0
    if action in {"align", "fetch"}:
        native_run = Path(report["run_dir"])
        result.manifest_json = str(native_run / "manifest.json")
        result.stats_csv = str(native_run / "manifest.csv")
        if action == "align":
            rows = report["factors"]
            good = [row for row in rows if row["status"] == "completed"]
            bad = [row for row in rows if row["status"] != "completed"]
            for row in good:
                factor = row["factor"]
                factor_path = Path(row["output"])
                with rasterio.open(factor_path, "r") as raster:
                    result.layers.append(layer(factor_path, factor, "continuous" if factor != "landcover"
                                               else "categorical", raster.nodata))
            result.errors.extend(f"{row['factor']}: {row.get('error') or row['status']}" for row in bad)
            code = 2 if good and bad else 0 if good else 1
        else:
            complete, pending, failed = (report[key] for key in ("completed", "submitted_to_drive", "failed"))
            if pending:
                result.warnings.append(f"Drive exports queued: {pending}")
            if failed:
                result.errors.append(f"Ecological factor downloads failed: {failed}")
            code = 2 if (complete or pending) and (pending or failed) else 0 if complete else 1
            if report.get("evaluation"):
                _publish_evaluation(report["evaluation"], result, native_run / "evaluation")
    result.finish(code, f"Ecological action finished: {action}")
