"""Google Earth Engine 遥感合成与导出辅助模块（gee_export.py）。

【所属模块与职责】在遥感预处理流水线显式启用 enable_gee_export=true 时，从 GEE 拉取
  Landsat 9 或 Sentinel-2 地表反射率影像，执行云掩膜与中值合成，并优先直连下载至本地；
  若超过 32MB 或单边 10000 像元直连上限，则自动提交为 Google Drive 异步导出任务。
【上游谁调用本文件】由同目录 rs_preprocess.py 的 run() 在配置 enable_gee_export=true 时按需导入调用。
【本文件向下调用谁】调用 earthengine-api（ee）、requests 与 rasterio；复用 common.py 的 Grid、atomic_output 与 safe_name。
【核心运行流程】1.ee.Initialize 绑定用户 GEE 项目 → 2.按传感器执行去云与中值合成裁剪
  → 3.未超限则直连流式下载并核验投影/尺寸/波段数 → 4.超限或直连失败则回退提交 Export.image.toDrive。
"""

from __future__ import annotations

from datetime import date
from pathlib import Path

from pyproj import Transformer
from shapely.geometry import mapping
from shapely.ops import transform as transform_geometry

from .common import Grid, atomic_output, safe_name

DIRECT_LIMIT_BYTES = 32_000_000
DIRECT_LIMIT_AXIS = 10_000
EXPORT_NODATA = -9999.0


def wgs84_geometry(grid: Grid) -> dict:
    converter = Transformer.from_crs(grid.crs, 4326, always_xy=True)
    return mapping(transform_geometry(converter.transform, grid.geometry))


def direct_parameters(grid: Grid) -> dict:
    return {"crs": grid.crs.to_string(), "crs_transform": list(grid.transform)[:6],
            "dimensions": [grid.width, grid.height], "format": "GEO_TIFF"}


def can_download_direct(grid: Grid, band_count: int) -> bool:
    return (max(grid.width, grid.height) <= DIRECT_LIMIT_AXIS
            and grid.width * grid.height * band_count * 4 < DIRECT_LIMIT_BYTES)


def _prepare_image(ee, settings: dict, roi):
    sensor = settings.get("sensor", "landsat")
    start, end = settings["start"], settings["end"]
    if date.fromisoformat(start) >= date.fromisoformat(end):
        raise ValueError("Earth Engine date range must satisfy start < end")
    if sensor == "landsat":
        collection = settings.get("collection", "LANDSAT/LC09/C02/T1_L2")

        def prepare(image):
            clear = image.select("QA_PIXEL").bitwiseAnd(63).eq(0)
            return image.select(["SR_B4", "SR_B5"]).multiply(0.0000275).add(-0.2).updateMask(clear)
    elif sensor in {"sentinel", "s2"}:
        collection = settings.get("collection", "COPERNICUS/S2_SR_HARMONIZED")

        def prepare(image):
            cloudy = image.select("SCL").remap([0, 1, 3, 7, 8, 9, 10, 11], [1] * 8, 0)
            return image.select(["B4", "B8"]).multiply(0.0001).updateMask(cloudy.eq(0))
    else:
        raise ValueError(f"Unsupported Earth Engine export sensor: {sensor}")
    images = ee.ImageCollection(collection).filterBounds(roi).filterDate(start, end)
    if images.size().getInfo() == 0:
        raise ValueError("The Earth Engine collection has no imagery for the AOI and date range")
    return images.map(prepare).median().clip(roi).unmask(EXPORT_NODATA, False).toFloat()


def _download(image, grid: Grid, target: Path) -> None:
    import rasterio
    import requests

    with atomic_output(target, suffix=".tif") as temporary:
        try:
            url = image.getDownloadURL(direct_parameters(grid))
            with requests.get(url, stream=True, timeout=(15, 180)) as response:
                response.raise_for_status()
                if int(response.headers.get("Content-Length", 0)) >= DIRECT_LIMIT_BYTES:
                    raise ValueError("Earth Engine response exceeded the direct download limit")
                total = 0
                with temporary.open("wb") as stream:
                    for chunk in response.iter_content(chunk_size=256 * 1024):
                        total += len(chunk)
                        if total >= DIRECT_LIMIT_BYTES:
                            raise ValueError("Earth Engine response exceeded the direct download limit")
                        stream.write(chunk)
        except requests.RequestException as error:
            raise RuntimeError("Earth Engine direct download failed") from error
        with rasterio.open(temporary, "r+") as data:
            if (data.crs != grid.raster_crs or not data.transform.almost_equals(grid.transform, precision=1e-6)
                    or data.shape != (grid.height, grid.width) or data.count != 2):
                raise ValueError("Earth Engine direct download does not match the requested grid")
            data.nodata = EXPORT_NODATA


def export_scene(config: dict, grid: Grid, output: Path) -> dict:
    """执行 GEE 中值合成导出：小区域直连下载 GeoTIFF，大区域或失败自动转为 Drive 异步任务。"""
    import ee

    settings = config.get("gee") or {}
    project = settings.get("project") or config.get("ee_project")
    if not project:
        raise ValueError("Earth Engine export requires gee.project")
    name = safe_name(settings.get("name", "gee_composite"))
    if not name.isascii() or any(not (char.isalnum() or char in "_-") for char in name):
        raise ValueError("gee.name must contain ASCII letters, digits, underscores or hyphens")
    ee.Initialize(project=project)
    roi = ee.Geometry(wgs84_geometry(grid), proj="EPSG:4326", geodesic=False)
    image = _prepare_image(ee, settings, roi)
    direct_error = None
    if can_download_direct(grid, 2):
        target = output / "gee_download" / f"{name}.tif"
        try:
            _download(image, grid, target)
            return {"path": str(target), "status": "downloaded"}
        except Exception as error:
            direct_error = type(error).__name__
    region = ee.Geometry.Rectangle(list(grid.bounds), proj=grid.crs.to_string(), geodesic=False)
    task = ee.batch.Export.image.toDrive(
        image=image, description=name, folder=settings.get("drive_folder", "GeoAutoWorkflowGIS"),
        fileNamePrefix=name, region=region, crs=grid.crs.to_string(),
        crsTransform=list(grid.transform)[:6], maxPixels=grid.width * grid.height,
        fileFormat="GeoTIFF", formatOptions={"noData": EXPORT_NODATA},
    )
    task.start()
    return {"status": "submitted_to_drive", "task_id": task.id,
            "drive_folder": settings.get("drive_folder", "GeoAutoWorkflowGIS"), "direct_error": direct_error}
