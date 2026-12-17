from __future__ import annotations

import csv
import json
import math
import os
import re
import tempfile
import time
from collections.abc import Iterator, Sequence
from contextlib import contextmanager
from dataclasses import dataclass, field, fields
from pathlib import Path
from typing import Any

import numpy as np
import rasterio
from affine import Affine
from pyproj import CRS, Transformer
from rasterio.transform import array_bounds, from_origin
from shapely.geometry import box, shape
from shapely.geometry.base import BaseGeometry
from shapely.ops import transform as transform_geometry, unary_union


def read_json(path: Path) -> Any:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def job_path(config: dict, value: str | Path) -> Path:
    path = Path(value).expanduser()
    return (Path(config.get("_base_dir", Path.cwd())) / path).resolve()


def safe_name(value: str) -> str:
    name = re.sub(r'[<>:"/\\|?*\x00-\x1f]+', "_", value).strip(" .")
    if not name or name.split(".")[0].upper() in {
        "CON", "PRN", "AUX", "NUL", *(f"{p}{i}" for p in ("COM", "LPT") for i in range(1, 10))
    }:
        raise ValueError(f"Invalid output name: {value!r}")
    return name


def _geojson_shapes(document: dict) -> list[BaseGeometry]:
    if document["type"] == "FeatureCollection":
        return [shape(feature["geometry"]) for feature in document["features"] if feature["geometry"]]
    if document["type"] == "Feature":
        return [shape(document["geometry"])]
    return [shape(document)]


def load_aoi(config: dict) -> tuple[BaseGeometry, CRS]:
    params = config.get("aoi") or {
        "path": config.get("aoi_path"), "bbox": config.get("bbox"), "crs": config.get("aoi_crs")
    }
    mode = params.get("mode") or ("file" if params.get("path") else "bbox")
    if mode == "bbox":
        bounds = tuple(map(float, params.get("bbox") or ()))
        if (len(bounds) != 4 or not all(map(math.isfinite, bounds))
                or not (bounds[0] < bounds[2] and bounds[1] < bounds[3])):
            raise ValueError("AOI bbox must be [minx, miny, maxx, maxy] with positive area")
        return box(*bounds), CRS.from_user_input(params.get("crs") or "EPSG:4326")
    if mode != "file":
        raise ValueError(f"Unsupported AOI mode: {mode}")

    path = job_path(config, params["path"])
    if path.suffix.lower() in {".geojson", ".json"}:
        document = read_json(path)
        embedded_crs = (document.get("crs") or {}).get("properties", {}).get("name")
        geometries = _geojson_shapes(document)
        crs = CRS.from_user_input(params.get("crs") or embedded_crs or "EPSG:4326")
    else:
        import fiona

        options = {"layer": params["layer"]} if params.get("layer") is not None else {}
        with fiona.open(path, mode="r", **options) as source:
            crs = CRS.from_user_input(params.get("crs") or source.crs_wkt or source.crs)
            geometries = [shape(feature.geometry) for feature in source if feature.geometry]
    if not geometries or any(not geometry.is_valid for geometry in geometries):
        raise ValueError("AOI contains no geometries or contains invalid geometries")
    geometry = unary_union(geometries)
    if geometry.is_empty or geometry.geom_type not in {"Polygon", "MultiPolygon"}:
        raise ValueError("AOI must contain polygon geometry")
    return geometry, crs


@dataclass(frozen=True)
class Grid:
    crs: CRS
    transform: Affine
    width: int
    height: int
    geometry: BaseGeometry
    area_km2: float

    @property
    def bounds(self) -> tuple[float, float, float, float]:
        return array_bounds(self.height, self.width, self.transform)

    @property
    def raster_crs(self) -> rasterio.crs.CRS:
        return rasterio.crs.CRS.from_wkt(self.crs.to_wkt())

    def describe(self) -> dict:
        return {
            "crs": self.crs.to_string(), "transform": list(self.transform)[:6],
            "width": self.width, "height": self.height, "bounds": self.bounds,
            "area_km2": self.area_km2,
        }


def build_grid(config: dict) -> Grid:
    geometry, source = load_aoi(config)
    target = config.get("target_crs", "AUTO_UTM")
    if str(target).upper() == "AUTO_UTM":
        wgs84 = transform_geometry(Transformer.from_crs(source, 4326, always_xy=True).transform, geometry)
        lon, lat = wgs84.centroid.coords[0]
        if not (-180 <= lon <= 180 and -80 <= lat <= 84):
            raise ValueError("AUTO_UTM requires an AOI within UTM latitude limits")
        zone = min(60, math.floor((lon + 180) / 6) + 1)
        target = (32600 if lat >= 0 else 32700) + zone
    crs = CRS.from_user_input(target)
    if not crs.is_projected:
        raise ValueError("Target CRS must be projected")
    resolution = float(config.get("resolution_m", config.get("res", 30)))
    if not math.isfinite(resolution) or resolution <= 0:
        raise ValueError("resolution_m must be finite and positive")
    meters_per_unit = crs.axis_info[0].unit_conversion_factor
    pixel = resolution / meters_per_unit
    if source != crs:
        geometry = transform_geometry(Transformer.from_crs(source, crs, always_xy=True).transform, geometry)
    left, bottom, right, top = geometry.bounds
    if not all(map(math.isfinite, geometry.bounds)) or not math.isfinite(geometry.area) or geometry.area <= 0:
        raise ValueError("Projected AOI has invalid bounds or no area")
    xmin, ymin = math.floor(left / pixel), math.floor(bottom / pixel)
    xmax, ymax = math.ceil(right / pixel), math.ceil(top / pixel)
    area = geometry.area * meters_per_unit**2 / 1_000_000
    return Grid(crs, from_origin(xmin * pixel, ymax * pixel, pixel, pixel),
                xmax - xmin, ymax - ymin, geometry, area)


@contextmanager
def atomic_output(path: Path, suffix: str = ".tmp") -> Iterator[Path]:
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, prefix=f".{path.stem}-", suffix=suffix,
                                     delete=False) as handle:
        temporary = Path(handle.name)
    try:
        yield temporary
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


@contextmanager
def run_lock(directory: Path, timeout: float = 30) -> Iterator[None]:
    """Serialize runs sharing an output directory, including manifest updates."""
    directory.mkdir(parents=True, exist_ok=True)
    with (directory / ".workflow.lock").open("a+b") as handle:
        if os.name == "nt":
            import msvcrt

            def lock(acquire: bool) -> None:
                handle.seek(0)
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK if acquire else msvcrt.LK_UNLCK, 1)
        else:
            import fcntl

            def lock(acquire: bool) -> None:
                fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB if acquire else fcntl.LOCK_UN)

        deadline = time.monotonic() + timeout
        while True:
            try:
                lock(True)
                break
            except OSError as error:
                if time.monotonic() >= deadline:
                    raise TimeoutError(f"Output directory is busy: {directory}") from error
                time.sleep(0.1)
        try:
            yield
        finally:
            lock(False)


def write_json(path: Path, document: Any) -> None:
    with atomic_output(path) as temporary:
        temporary.write_text(json.dumps(document, ensure_ascii=False, indent=2, allow_nan=False) + "\n",
                             encoding="utf-8")


def write_csv(path: Path, rows: Sequence[dict], columns: Sequence[str]) -> None:
    with atomic_output(path) as temporary:
        with temporary.open("w", encoding="utf-8-sig", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=columns)
            writer.writeheader()
            for row in rows:
                writer.writerow({
                    key: json.dumps(value, ensure_ascii=False) if isinstance(value, (dict, list)) else value
                    for key, value in row.items()
                })


def write_raster(path: Path, data: np.ndarray, crs: rasterio.crs.CRS, transform: Affine,
                 nodata: float | int, descriptions: Sequence[str] = ()) -> None:
    bands = data[np.newaxis, ...] if data.ndim == 2 else data
    count, height, width = bands.shape
    with atomic_output(path, suffix=".tif") as temporary:
        with rasterio.open(temporary, "w", driver="GTiff", crs=crs, transform=transform,
                           width=width, height=height, count=count, dtype=bands.dtype, nodata=nodata,
                           compress="deflate", tiled=True, BIGTIFF="IF_SAFER") as destination:
            destination.write(bands)
            if descriptions:
                destination.descriptions = tuple(descriptions)


def layer(path: Path, role: str, render_hint: str, nodata: float | int | None) -> dict:
    return {"name": path.stem, "role": role, "path": str(path), "render_hint": render_hint,
            "nodata": "NaN" if isinstance(nodata, float) and math.isnan(nodata) else nodata}


def metric(group: str, label: str, value: Any, unit: str = "") -> dict:
    return {"group": group, "label": label, "value": value, "unit": unit}


@dataclass
class WorkflowResult:
    pipeline: str
    run_id: str
    run_dir: Path
    schema_version: str = "1.0"
    status: str = "success"
    exit_code: int = 0
    summary: str = ""
    layers: list[dict] = field(default_factory=list)
    metrics: list[dict] = field(default_factory=list)
    stats_csv: str | None = None
    manifest_json: str | None = None
    report_json: str | None = None
    warnings: list[str] = field(default_factory=list)
    errors: list[str] = field(default_factory=list)

    @property
    def path(self) -> Path:
        return self.run_dir / "workflow_result.json"

    def finish(self, code: int, summary: str) -> None:
        self.exit_code = code
        self.status = {0: "success", 1: "failed", 2: "partial_success"}[code]
        self.summary = summary

    def write(self, result_out: Path | None = None) -> None:
        payload = {item.name: getattr(self, item.name) for item in fields(self)}
        payload["run_dir"] = str(self.run_dir)
        if result_out is not None and result_out != self.path:
            write_json(result_out, payload)
        write_json(self.path, payload)

    def pointer(self, *, result_exists: bool) -> dict:
        return {"status": self.status, "exit_code": self.exit_code, "run_dir": str(self.run_dir),
                "result_json": str(self.path) if result_exists else None, "summary": self.summary}
