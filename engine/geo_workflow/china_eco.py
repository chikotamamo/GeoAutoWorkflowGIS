"""中国五因子生态敏感性自动化评价引擎（china_eco.py，V2 独立内核）。

【所属模块与职责】自包含的全国双尺度（100m / 1km）五因子（DEM / 坡度 / NDVI / 土地利用 / 气候类型）
  生态敏感性评价内核，支持本地离线包、公开 HTTPS 与私有腾讯云 COS 远程 COG（零 HEAD 窗口读取）、
  本地切片缓存、中国 Albers 等面积投影对齐、动态自然断点重分类及 AHP/自定义双模式加权评价。
【上游谁调用本文件】由 engine\\workflow_cli.py 在 pipeline=china-extract / china-reclass / china-evaluate /
  china-all、china-cache、check-env 以及 mode=china 的 ahp 子命令时调用。
【本文件向下调用谁】私有 COS 模式下按需导入同目录 cos_client.py 生成预签名 URL；
  复用 common.py 的原子写入与契约对象；读取 engine\\assets\\china_admin_boundaries.gpkg 与默认规则 JSON。
【核心运行流程】1.run_extract 解析四级行政区或 BBOX，自动路由 100m/1km 并窗口读取五因子重投影至 Albers + 输出红框边界 .shp
  → 2.run_reclass 对连续因子自然断点分级、对分类因子查表映射为 1–5 级
  → 3.run_evaluate 校验 AHP CR<0.10 或归一化自定义权重，联合 NoData 加权叠加并输出敏感性分级图与 china_eco_stats.csv。
"""

from __future__ import annotations

import hashlib
import json
import math
import os
import shutil
import sqlite3
import sys
from contextlib import closing
from pathlib import Path
from typing import Any
from urllib.parse import urljoin, urlsplit

import numpy as np
import rasterio
import requests
from affine import Affine
from pyproj import CRS, Transformer
from rasterio.enums import Resampling
from rasterio.features import geometry_mask
from rasterio.transform import from_origin
from rasterio.warp import reproject
from rasterio.windows import Window, from_bounds
from shapely import wkb
from shapely.geometry import box, mapping
from shapely.geometry.base import BaseGeometry
from shapely.ops import transform as transform_geometry, unary_union

from .common import (
    WorkflowResult, atomic_output, ensure_ascii_ca_bundle, job_path, layer, metric,
    read_json, sanitize_remote_error, write_csv, write_json, write_raster,
)

if getattr(sys, "frozen", False):
    PROJECT_ROOT = Path(sys.executable).resolve().parent.parent
    ENGINE_ROOT = Path(sys._MEIPASS) / "engine"
else:
    ENGINE_ROOT = Path(__file__).resolve().parents[1]
    PROJECT_ROOT = ENGINE_ROOT.parent
DEFAULT_ADMIN_GPKG = ENGINE_ROOT / "assets" / "china_admin_boundaries.gpkg"
DEFAULT_RULES_PATH = ENGINE_ROOT / "configs" / "china_eco_default_rules.json"
DEFAULT_PILOT_BUNDLE = PROJECT_ROOT / "sample_data" / "eco_luding" / "china_pilot_bundle"
DEFAULT_CACHE_DIR = PROJECT_ROOT / "output" / "cache"


def _sanitize_error_text(text: str) -> str:
    """Strip query strings, presigned tokens, and bucket AppID suffixes from error messages."""
    return sanitize_remote_error(text)


def _classify_remote_error(factor_name: str, exc: Exception) -> str:
    """将远程栅格异常分类为脱敏且可定位的中文提示，不再吞掉底层根因。"""
    import re

    raw = _sanitize_error_text(f"{type(exc).__name__}: {exc}")
    low = raw.lower()
    http_match = re.search(r"\bhttp(?:\s+error|\s+response|\s+code)?\s*[:=]?\s*(\d{3})\b", low)
    status = int(http_match.group(1)) if http_match else None
    if status == 403 or "accessdenied" in low:
        return f"远程栅格访问被拒绝（{factor_name}，HTTP 403），请检查只读凭据、签名有效期或存储桶权限。"
    if status == 401 or "unauthorized" in low:
        return f"远程栅格认证失败（{factor_name}，HTTP 401），请检查 COS 凭据配置。"
    if status == 404 or "nosuchkey" in low:
        return f"远程栅格对象不存在（{factor_name}，HTTP 404），请检查 COS 对象前缀或清单路径。"
    if status is not None and 400 <= status <= 599:
        return f"远程栅格服务返回错误（{factor_name}，HTTP {status}），请稍后重试或检查数据源状态。"
    if isinstance(exc, UnicodeDecodeError) or "unicodedecodeerror" in low:
        return f"远程栅格读取失败（{factor_name}）：本地 CA 证书或环境路径存在编码异常。"
    if any(k in low for k in ("ssl", "tls", "certificate", "cert ", "cacert", "ca bundle")):
        return f"远程栅格 SSL/TLS 证书校验失败（{factor_name}），请检查系统时间、CA 证书或校园网/代理 HTTPS 拦截。"
    if any(k in low for k in ("proxy", "timed out", "timeout", "could not resolve", "resolve host",
                              "failed to connect", "connection", "unreachable", "name or service", "reset by peer")):
        return f"远程栅格网络或代理连接失败（{factor_name}），请检查网络连接、防火墙或系统 HTTP/HTTPS 代理设置。"
    brief = raw[:200]
    return f"远程栅格读取失败（{factor_name}）：{brief}"

FACTORS = ("dem", "slope", "ndvi", "landcover", "climate")
CONTINUOUS_FACTORS = ("dem", "slope", "ndvi")
CATEGORICAL_FACTORS = ("landcover", "climate")
FACTOR_LABELS = {
    "dem": "高程 (DEM)",
    "slope": "坡度 (Slope)",
    "ndvi": "植被指数 (NDVI)",
    "landcover": "土地利用",
    "climate": "气候类型",
}
LEVEL_LABELS = {1: "极低敏感", 2: "低敏感", 3: "中敏感", 4: "中高敏感", 5: "高敏感"}
PRESET_DIRECTIONS = {
    "habitat_conservation": {"dem": "positive", "slope": "positive", "ndvi": "positive"},
    "soil_water_conservation": {"dem": "positive", "slope": "positive", "ndvi": "negative"},
}

CHINA_ALBERS_PROJ = (
    "+proj=aea +lat_0=0 +lon_0=105 +lat_1=25 +lat_2=47 "
    "+x_0=0 +y_0=0 +datum=WGS84 +units=m +no_defs"
)
FLOAT_NODATA = -9999.0
CLASS_NODATA = 255
CAT_NODATA = 0
SCALE_AREA_THRESHOLD_KM2 = 150_000.0
RI_TABLE = {1: 0.0, 2: 0.0, 3: 0.58, 4: 0.90, 5: 1.12, 6: 1.24, 7: 1.32, 8: 1.41, 9: 1.45}

DEFAULT_AHP_MATRIX = [
    [1.0, 0.5, 1.0 / 3.0, 0.5, 1.0],
    [2.0, 1.0, 1.0, 1.0, 2.0],
    [3.0, 1.0, 1.0, 1.5, 2.0],
    [2.0, 1.0, 2.0 / 3.0, 1.0, 1.5],
    [1.0, 0.5, 0.5, 2.0 / 3.0, 1.0],
]


def _albers_crs() -> CRS:
    return CRS.from_proj4(CHINA_ALBERS_PROJ)


def _raster_albers_crs() -> rasterio.crs.CRS:
    return rasterio.crs.CRS.from_wkt(_albers_crs().to_wkt())


def _safe_copy_publish(src: Path, dst: Path) -> None:
    """Publish file via inherited-ACL copy instead of restricted-temp replace."""
    dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(src, dst)


def _gdal_remote_env() -> dict[str, str]:
    env = {
        "CPL_VSIL_CURL_USE_HEAD": "NO",
        "CPL_CURL_VERBOSE": "NO",
        "CPL_DEBUG": "OFF",
        "GDAL_DISABLE_READDIR_ON_OPEN": "EMPTY_DIR",
        "GDAL_PAM_ENABLED": "NO",
        "GDAL_HTTP_UNSAFESSL": "NO",
        "GDAL_HTTP_TIMEOUT": "30",
        "GDAL_HTTP_MAX_RETRY": "2",
        "GDAL_HTTP_RETRY_DELAY": "1",
        "VSI_CACHE": "TRUE",
    }
    raw_ca: str | None = None
    try:
        import certifi
        raw_ca = certifi.where()
    except ImportError:
        raw_ca = os.environ.get("CURL_CA_BUNDLE") or os.environ.get("REQUESTS_CA_BUNDLE")
    ascii_ca = ensure_ascii_ca_bundle(raw_ca)
    # 防止宿主/启动路径中的非 ASCII 环境变量触发 rasterio._env.pyx UTF-8 解码崩溃
    for key in ("CURL_CA_BUNDLE", "REQUESTS_CA_BUNDLE", "SSL_CERT_FILE"):
        current = os.environ.get(key)
        if current and not current.isascii():
            if ascii_ca:
                os.environ[key] = ascii_ca
            else:
                os.environ.pop(key, None)
    if ascii_ca:
        env["CURL_CA_BUNDLE"] = ascii_ca
    return env


def _strip_gpkg_header(blob: bytes) -> bytes:
    """Extract standard WKB payload from GeoPackage binary geometry."""
    if len(blob) < 8 or blob[:2] != b"GP":
        return blob
    flags = blob[3]
    envelope_indicator = (flags >> 1) & 0x07
    envelope_bytes = {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}.get(envelope_indicator, 0)
    return blob[8 + envelope_bytes:]


def load_china_aoi(config: dict) -> tuple[BaseGeometry, dict]:
    """Resolve admin cascade selection or WGS84 BBOX into EPSG:4326 geometry + meta."""
    aoi = config.get("aoi") or {}
    mode = str(aoi.get("mode") or ("admin" if aoi.get("pacs") or aoi.get("code") else "bbox")).lower()
    if mode == "bbox":
        bounds = tuple(float(x) for x in (aoi.get("bbox") or ()))
        if len(bounds) != 4 or not all(math.isfinite(x) for x in bounds) or not (bounds[0] < bounds[2] and bounds[1] < bounds[3]):
            raise ValueError("AOI bbox 必须为合法的 [minLon, minLat, maxLon, maxLat]")
        geom = box(*bounds)
        label = str(aoi.get("name") or f"BBOX({bounds[0]:.3f},{bounds[1]:.3f},{bounds[2]:.3f},{bounds[3]:.3f})")
        return geom, {"mode": "bbox", "level": "bbox", "name": label, "bounds_wgs84": list(bounds), "pacs": []}

    if mode != "admin":
        raise ValueError(f"不支持的 AOI 模式: {mode}")

    gpkg = job_path(config, config.get("admin_gpkg") or DEFAULT_ADMIN_GPKG)
    if not gpkg.is_file():
        raise FileNotFoundError(f"缺少全国行政区矢量底库: {gpkg}")

    level = str(aoi.get("level") or "county").lower()
    pacs = sorted({int(p) for p in (aoi.get("pacs") or [])})
    code = str(aoi.get("code") or "").strip()
    name = str(aoi.get("name") or "").strip()

    with closing(sqlite3.connect(gpkg)) as conn:
        if level == "country" and not pacs:
            rows = conn.execute("SELECT geom FROM china_counties WHERE geom IS NOT NULL").fetchall()
            label = name or "全国"
        elif pacs:
            placeholders = ",".join("?" for _ in pacs)
            rows = conn.execute(
                f"SELECT geom FROM china_counties WHERE pac IN ({placeholders}) AND geom IS NOT NULL",
                pacs,
            ).fetchall()
            label = name or f"PAC:{','.join(map(str, pacs[:3]))}"
        elif code:
            if ":" in code:
                pac_part, county_name = code.split(":", 1)
                rows = conn.execute(
                    "SELECT geom FROM china_counties WHERE pac = ? AND name = ? AND geom IS NOT NULL",
                    (int(pac_part), county_name),
                ).fetchall()
                pacs = [int(pac_part)]
                label = name or county_name
            else:
                num = int(code)
                col = {"province": "province_code", "city": "city_code"}.get(level, "pac")
                rows = conn.execute(
                    f"SELECT geom, pac FROM china_counties WHERE {col} = ? AND geom IS NOT NULL",
                    (num,),
                ).fetchall()
                pacs = sorted({int(r[1]) for r in rows})
                rows = [(r[0],) for r in rows]
                label = name or code
        else:
            raise ValueError("行政区模式需要提供 pacs、code 或 level=country")

    geoms = [wkb.loads(_strip_gpkg_header(r[0])) for r in rows if r and r[0]]
    if not geoms:
        raise ValueError(f"未在行政区底库中找到匹配边界: level={level}, code={code}, pacs={pacs[:5]}")
    merged = unary_union(geoms)
    if not merged.is_valid:
        merged = merged.buffer(0)
    if merged.is_empty:
        raise ValueError("合并后的行政区几何为空")
    return merged, {
        "mode": "admin",
        "level": level,
        "code": code,
        "name": label,
        "bounds_wgs84": [float(v) for v in merged.bounds],
        "pacs": pacs,
    }


def _geom_area_km2(geom_wgs84: BaseGeometry) -> tuple[BaseGeometry, float, float]:
    to_aea = Transformer.from_crs(4326, _albers_crs(), always_xy=True).transform
    geom_aea = transform_geometry(to_aea, geom_wgs84)
    bbox_aea = transform_geometry(to_aea, box(*geom_wgs84.bounds))
    return geom_aea, float(geom_aea.area) / 1_000_000.0, float(bbox_aea.area) / 1_000_000.0


def resolve_scale(aoi_meta: dict, bbox_area_km2: float, requested: str | None, available_scales: list[str]) -> tuple[str, float]:
    """Select 100m or 1km based on admin level, bbox area (>150k km2), and manifest."""
    if requested and requested != "auto" and requested in available_scales:
        scale = requested
    else:
        level = aoi_meta.get("level", "")
        prefer_1km = level in {"country", "province"} or bbox_area_km2 > SCALE_AREA_THRESHOLD_KM2
        if prefer_1km and "1km" in available_scales:
            scale = "1km"
        elif "100m" in available_scales:
            scale = "100m"
        elif available_scales:
            scale = available_scales[0]
        else:
            scale = "100m"
    res_m = 1000.0 if scale == "1km" else (30.0 if scale == "30m" else 100.0)
    return scale, res_m


class ManifestNotFound(RuntimeError):
    pass


def _fetch_json_url(url: str) -> dict:
    try:
        resp = requests.get(url, timeout=30, headers={"Accept-Encoding": "identity"})
        if resp.status_code == 404:
            raise ManifestNotFound("远程清单请求失败 (HTTP 404)，请检查 COS 对象前缀或清单路径。")
        resp.raise_for_status()
        return resp.json()
    except ManifestNotFound:
        raise
    except requests.exceptions.SSLError:
        raise RuntimeError("远程清单 SSL/TLS 证书校验失败，请检查系统时间、CA 证书或校园网/代理 HTTPS 拦截。") from None
    except requests.exceptions.ProxyError:
        raise RuntimeError("远程清单代理连接失败，请检查系统 HTTP/HTTPS 代理设置或防火墙。") from None
    except requests.exceptions.Timeout:
        raise RuntimeError("远程清单请求超时，请检查网络连接稳定性或代理配置。") from None
    except requests.exceptions.ConnectionError:
        raise RuntimeError("远程清单网络连接失败（DNS 解析或连接被中断），请检查网络或防火墙。") from None
    except requests.RequestException as exc:
        status = getattr(exc.response, "status_code", None)
        if status == 403:
            detail = "HTTP 403，请检查只读凭据或存储桶权限"
        elif status == 401:
            detail = "HTTP 401，请检查凭据配置"
        elif status:
            detail = f"HTTP {status}"
        else:
            detail = "网络请求异常"
        raise RuntimeError(f"远程清单请求失败 ({detail})") from None
    except ValueError:
        raise RuntimeError("远程清单 JSON 格式异常，请检查数据源配置。") from None


def _public_url(url: str) -> str:
    parts = urlsplit(url)
    loopback = parts.scheme == "http" and parts.hostname in {"127.0.0.1", "localhost"}
    if not parts.hostname or parts.username is not None or (parts.scheme != "https" and not loopback):
        raise ValueError("公开数据源需要 HTTPS 地址，仅本机回环允许 HTTP。")
    return url


def _resolve_manifest_and_sources(config: dict, aoi_meta: dict, bbox_area_km2: float, log) -> dict:
    """Resolve data source (local / public_url / remote_cog / cos / auto) into per-factor open specs."""
    mode = str(config.get("source_mode") or "auto").lower()
    fallback = bool(config.get("fallback_to_pilot", True))
    requested_scale = config.get("scale")

    def _from_local(bundle_dir: Path) -> dict:
        manifest_path = bundle_dir / "manifest.json"
        if not manifest_path.is_file():
            raise FileNotFoundError(f"本地数据包缺少 manifest.json: {manifest_path}")
        manifest = read_json(manifest_path)
        return _select_scale_entries(manifest, lambda rel: str((bundle_dir / rel).resolve()), "local",
                                     str(bundle_dir), aoi_meta, bbox_area_km2, requested_scale)

    def _from_cos() -> dict:
        from . import cos_client

        creds = cos_client.load_credentials(config.get("cos_cred_file"))
        prefix = str(config.get("cos_prefix") or "china/china-dual-scale-2021-v1").strip("/")
        ttl = int(config.get("cos_ttl_seconds") or 3600)
        manifest_url = cos_client.sign_get_urls(creds, prefix, ["manifest.json"], ttl)["manifest.json"]
        manifest = _fetch_json_url(manifest_url)
        scale_info = _select_scale_entries(manifest, lambda rel: rel, "cos", "cos://" + hashlib.sha256(manifest_url.split("?", 1)[0].encode()).hexdigest(),
                                           aoi_meta, bbox_area_km2, requested_scale)
        needed_keys = sorted({u for entry in scale_info["factors"].values() for u in entry["urls"]})
        signed = cos_client.sign_get_urls(creds, prefix, needed_keys, ttl)
        for entry in scale_info["factors"].values():
            entry["urls"] = [f"/vsicurl/{signed[rel]}" for rel in entry["urls"]]
        return scale_info

    def _from_remote_manifest(url: str, kind="remote_cog") -> dict:
        manifest = _fetch_json_url(url)

        def resolve(rel):
            target = urljoin(url, rel)
            if kind == "public_url":
                _public_url(target)
            return f"/vsicurl/{target}"

        return _select_scale_entries(manifest, resolve, kind, url.split("?", 1)[0],
                                     aoi_meta, bbox_area_km2, requested_scale)

    def _from_public() -> dict:
        base = str(config.get("cos_public_base_url") or "").strip().rstrip("/") + "/"
        if urlsplit(base).query or urlsplit(base).fragment:
            raise ValueError("请使用不包含查询参数或片段的公开基址。")
        prefix = str(config.get("cos_prefix") or "").strip().strip("/")
        try:
            return _from_remote_manifest(_public_url(base + "manifest.json"), "public_url")
        except ManifestNotFound:
            if not prefix:
                raise
            return _from_remote_manifest(_public_url(base + prefix + "/manifest.json"), "public_url")

    def _from_custom() -> dict:
        url = str(config.get("remote_manifest_url") or "").strip()
        if not url:
            raise ValueError("请设置自定义清单 URL。")
        return _from_remote_manifest(url)

    if mode == "local":
        return _from_local(job_path(config, config.get("local_bundle_dir") or DEFAULT_PILOT_BUNDLE))
    if mode == "cos":
        return _from_cos()
    if mode == "public_url":
        return _from_public()
    if mode == "remote_cog":
        return _from_custom()
    if mode != "auto":
        raise ValueError("未知数据源模式。")

    # An auto-detected local bundle must not hide an explicitly configured public URL.
    candidates = []
    if str(config.get("cos_public_base_url") or "").strip():
        candidates.append(_from_public)
    if config.get("remote_manifest_url"):
        candidates.append(_from_custom)
    candidates.append(_from_cos)
    for candidate in candidates:
        try:
            return candidate()
        except Exception as exc:
            if not fallback:
                raise
            log(f"远程数据源不可用（{type(exc).__name__}），尝试下一数据源")
    return _from_local(job_path(config, config.get("local_bundle_dir") or DEFAULT_PILOT_BUNDLE))


def _select_scale_entries(
    manifest: dict,
    resolve_url,
    source_kind: str,
    source_label: str,
    aoi_meta: dict,
    bbox_area_km2: float,
    requested_scale: str | None,
) -> dict:
    """Normalize schema 1.0 (single-scale) and schema 2.0 (dual-scale) manifests."""
    schema = str(manifest.get("schema_version") or "1.0")
    dataset_version = str(manifest.get("dataset_version") or "unknown")
    if "scales" in manifest and isinstance(manifest["scales"], dict):
        available = list(manifest["scales"].keys())
        scale, target_res_m = resolve_scale(aoi_meta, bbox_area_km2, requested_scale, available)
        scale_block = manifest["scales"][scale]
        raw_factors = scale_block["factors"]
    else:
        native_deg = float(manifest.get("native_resolution_deg") or (1 / 3600))
        native_scale = "1km" if native_deg >= 0.005 else ("100m" if native_deg >= 0.0007 else "30m")
        scale = native_scale
        target_res_m = 1000.0 if (aoi_meta.get("level") in {"country", "province"} or bbox_area_km2 > SCALE_AREA_THRESHOLD_KM2) else (100.0 if requested_scale != "30m" else 30.0)
        if native_scale == "1km":
            target_res_m = 1000.0
        raw_factors = manifest["factors"]

    factors = {}
    for name in FACTORS:
        if name not in raw_factors:
            raise KeyError(f"manifest 缺少因子: {name}")
        item = raw_factors[name]
        if "tiles" in item and item["tiles"]:
            urls = [resolve_url(t["url"]) for t in item["tiles"]]
            tile_bounds = [t["bounds"] for t in item["tiles"]]
        else:
            urls = [resolve_url(item["url"])]
            tile_bounds = [item.get("bounds")]
        factors[name] = {
            "kind": item.get("kind") or ("categorical" if name in CATEGORICAL_FACTORS else "continuous"),
            "dtype": item.get("dtype", "float32"),
            "nodata": item.get("nodata"),
            "scale_factor": float(item.get("scale_factor", 1.0)),
            "offset": float(item.get("offset", 0.0)),
            "unit": item.get("unit", ""),
            "bounds": item.get("bounds"),
            "urls": urls,
            "tile_bounds": tile_bounds,
        }
    return {
        "schema_version": schema,
        "dataset_version": dataset_version,
        "source_kind": source_kind,
        "source_label": source_label,
        "selected_scale": scale,
        "target_res_m": target_res_m,
        "factors": factors,
    }


def _bounds_intersect(a: list[float] | None, b: tuple[float, float, float, float]) -> bool:
    if not a or len(a) != 4:
        return True
    return not (a[2] <= b[0] or a[0] >= b[2] or a[3] <= b[1] or a[1] >= b[3])


def _read_window_and_reproject(
    factor_name: str,
    spec: dict,
    aoi_bounds_wgs84: tuple[float, float, float, float],
    dst_crs: rasterio.crs.CRS,
    dst_transform: Affine,
    dst_width: int,
    dst_height: int,
    outside_mask: np.ndarray,
    is_remote: bool,
) -> np.ndarray:
    """Window-read each intersecting COG tile (zero-HEAD) and warp into Albers grid."""
    categorical = factor_name in CATEGORICAL_FACTORS
    dst_dtype = np.uint8 if categorical else np.float32
    dst_nodata = CAT_NODATA if categorical else FLOAT_NODATA
    output = np.full((dst_height, dst_width), dst_nodata, dtype=dst_dtype)
    resampling = Resampling.nearest if categorical else Resampling.bilinear
    scale_factor = spec["scale_factor"]
    offset = spec["offset"]
    env_ctx = rasterio.Env(**_gdal_remote_env()) if is_remote else rasterio.Env(GDAL_PAM_ENABLED="NO")

    with env_ctx:
        for url, tile_bbox in zip(spec["urls"], spec["tile_bounds"]):
            if not _bounds_intersect(tile_bbox, aoi_bounds_wgs84):
                continue
            try:
                src_ctx = rasterio.open(url)
            except Exception as exc:
                raise RuntimeError(f"远程栅格打开失败 ({factor_name}): {_sanitize_error_text(str(exc))}") from None
            with src_ctx as src:
                b = src.bounds
                minx = max(b.left, aoi_bounds_wgs84[0])
                miny = max(b.bottom, aoi_bounds_wgs84[1])
                maxx = min(b.right, aoi_bounds_wgs84[2])
                maxy = min(b.top, aoi_bounds_wgs84[3])
                if not (minx < maxx and miny < maxy):
                    continue
                win = from_bounds(minx, miny, maxx, maxy, transform=src.transform)
                col_off = max(0, int(math.floor(win.col_off)) - 2)
                row_off = max(0, int(math.floor(win.row_off)) - 2)
                col_end = min(src.width, int(math.ceil(win.col_off + win.width)) + 2)
                row_end = min(src.height, int(math.ceil(win.row_off + win.height)) + 2)
                if col_end <= col_off or row_end <= row_off:
                    continue
                clamped = Window(col_off, row_off, col_end - col_off, row_end - row_off)
                raw = src.read(1, window=clamped)
                src_transform = src.window_transform(clamped)
                src_nodata = src.nodata if src.nodata is not None else spec["nodata"]

                if categorical:
                    src_arr = raw.astype(np.uint8, copy=False)
                    tile_dst = np.full((dst_height, dst_width), CAT_NODATA, dtype=np.uint8)
                    reproject(
                        source=src_arr,
                        destination=tile_dst,
                        src_transform=src_transform,
                        src_crs=src.crs,
                        src_nodata=int(src_nodata) if src_nodata is not None else CAT_NODATA,
                        dst_transform=dst_transform,
                        dst_crs=dst_crs,
                        dst_nodata=CAT_NODATA,
                        resampling=resampling,
                    )
                    fill = (output == CAT_NODATA) & (tile_dst != CAT_NODATA)
                    output[fill] = tile_dst[fill]
                else:
                    src_float = raw.astype(np.float32)
                    if src_nodata is not None:
                        nodata_mask = np.isnan(src_float) if (isinstance(src_nodata, float) and math.isnan(src_nodata)) else (raw == src_nodata)
                    else:
                        nodata_mask = np.isnan(src_float)
                    valid = ~nodata_mask
                    src_float[valid] = src_float[valid] * np.float32(scale_factor) + np.float32(offset)
                    src_float[nodata_mask] = np.float32(FLOAT_NODATA)

                    tile_dst = np.full((dst_height, dst_width), FLOAT_NODATA, dtype=np.float32)
                    reproject(
                        source=src_float,
                        destination=tile_dst,
                        src_transform=src_transform,
                        src_crs=src.crs,
                        src_nodata=FLOAT_NODATA,
                        dst_transform=dst_transform,
                        dst_crs=dst_crs,
                        dst_nodata=FLOAT_NODATA,
                        resampling=resampling,
                    )
                    fill = (output == FLOAT_NODATA) & (tile_dst != FLOAT_NODATA) & np.isfinite(tile_dst)
                    output[fill] = tile_dst[fill]

    output[outside_mask] = dst_nodata
    return output


def _write_boundary_shapefile(path: Path, geom_aea: BaseGeometry, aoi_meta: dict, area_km2: float) -> None:
    import fiona

    stage = path.parent / f".shp-{os.getpid()}"
    stage.mkdir(parents=True, exist_ok=True)
    staged_shp = stage / path.name
    schema = {
        "geometry": "MultiPolygon" if geom_aea.geom_type == "MultiPolygon" else "Polygon",
        "properties": {"name": "str:80", "level": "str:24", "area_km2": "float:16.4"},
    }
    try:
        with fiona.open(staged_shp, "w", driver="ESRI Shapefile", crs_wkt=_albers_crs().to_wkt(),
                        schema=schema, encoding="utf-8") as dst:
            dst.write({
                "geometry": mapping(geom_aea),
                "properties": {
                    "name": str(aoi_meta.get("name", "study_area"))[:80],
                    "level": str(aoi_meta.get("level", ""))[:24],
                    "area_km2": round(area_km2, 4),
                },
            })
        for part in stage.glob(f"{path.stem}.*"):
            _safe_copy_publish(part, path.parent / part.name)
    finally:
        shutil.rmtree(stage, ignore_errors=True)


def run_extract(config: dict, result: WorkflowResult, log) -> dict:
    """Stage 1: Window-read 5 factors, reproject to China Albers, mask, and export boundary."""
    geom_wgs84, aoi_meta = load_china_aoi(config)
    geom_aea, area_km2, bbox_area_km2 = _geom_area_km2(geom_wgs84)
    source_info = _resolve_manifest_and_sources(config, aoi_meta, bbox_area_km2, log)

    res_m = float(config.get("resolution_m") or source_info["target_res_m"])
    left, bottom, right, top = geom_aea.bounds
    xmin, ymin = math.floor(left / res_m), math.floor(bottom / res_m)
    xmax, ymax = math.ceil(right / res_m), math.ceil(top / res_m)
    width, height = max(1, xmax - xmin), max(1, ymax - ymin)
    dst_transform = from_origin(xmin * res_m, ymax * res_m, res_m, res_m)
    dst_crs = _raster_albers_crs()

    extract_dir = result.run_dir / "extracted"
    extract_dir.mkdir(parents=True, exist_ok=True)
    boundary_shp = extract_dir / "study_area_boundary.shp"
    _write_boundary_shapefile(boundary_shp, geom_aea, aoi_meta, area_km2)

    cache_enabled = bool(config.get("use_cache", True))
    cache_root = job_path(config, config["cache_dir"]) if config.get("cache_dir") else DEFAULT_CACHE_DIR
    cache_key_src = json.dumps({
        "source_kind": source_info["source_kind"],
        "source_label": source_info["source_label"].split("?", 1)[0],
        "dataset": source_info["dataset_version"],
        "scale": source_info["selected_scale"],
        "res_m": res_m,
        "bounds": [round(v, 5) for v in aoi_meta["bounds_wgs84"]],
        "pacs": aoi_meta["pacs"],
    }, sort_keys=True)
    cache_dir = cache_root / hashlib.sha256(cache_key_src.encode("utf-8")).hexdigest()[:16]
    cache_hit = False

    if cache_enabled and (cache_dir / "cache_meta.json").is_file() and all((cache_dir / f"{f}.tif").is_file() for f in FACTORS):
        log(f"命中本地切片缓存: {cache_dir.name}（零重复网络拉取）")
        for f in FACTORS:
            _safe_copy_publish(cache_dir / f"{f}.tif", extract_dir / f"{f}.tif")
        cache_hit = True
    else:
        outside_mask = geometry_mask([geom_aea], out_shape=(height, width), transform=dst_transform, invert=False)
        is_remote = source_info["source_kind"] in {"cos", "remote_cog", "public_url"}
        bounds_wgs84 = tuple(aoi_meta["bounds_wgs84"])
        for name in FACTORS:
            log(f"提取因子 {name}（{source_info['source_kind']} / {source_info['selected_scale']} -> Albers {res_m:g}m）")
            try:
                arr = _read_window_and_reproject(
                    name, source_info["factors"][name], bounds_wgs84,
                    dst_crs, dst_transform, width, height, outside_mask, is_remote,
                )
            except Exception as exc:
                if is_remote:
                    raise RuntimeError(_classify_remote_error(name, exc)) from None
                raise
            nodata = CAT_NODATA if name in CATEGORICAL_FACTORS else FLOAT_NODATA
            write_raster(extract_dir / f"{name}.tif", arr, dst_crs, dst_transform, nodata, (name,))
        if cache_enabled:
            cache_dir.mkdir(parents=True, exist_ok=True)
            for name in FACTORS:
                _safe_copy_publish(extract_dir / f"{name}.tif", cache_dir / f"{name}.tif")
            write_json(cache_dir / "cache_meta.json", {
                "dataset_version": source_info["dataset_version"],
                "scale": source_info["selected_scale"],
                "res_m": res_m,
                "aoi": aoi_meta["name"],
            })

    factor_stats = {}
    for name in FACTORS:
        tif = extract_dir / f"{name}.tif"
        with rasterio.open(tif) as src:
            arr = src.read(1)
            nodata = src.nodata
            valid = (arr != nodata) if nodata is not None else np.isfinite(arr)
            if name in CONTINUOUS_FACTORS:
                valid &= np.isfinite(arr)
            count = int(valid.sum())
            info: dict[str, Any] = {"path": str(tif), "valid_pixels": count, "nodata": nodata}
            if count > 0:
                vals = arr[valid]
                info["min"] = float(vals.min())
                info["max"] = float(vals.max())
                info["mean"] = float(vals.mean())
                if name in CATEGORICAL_FACTORS:
                    info["unique_classes"] = [int(v) for v in np.unique(vals)]
            else:
                result.warnings.append(f"因子 {name} 在当前研究区内无有效像元（请检查所选区域是否在当前数据源覆盖范围内）")
            factor_stats[name] = info

    manifest = {
        "schema_version": "2.0",
        "dataset_version": source_info["dataset_version"],
        "source_kind": source_info["source_kind"],
        "selected_scale": source_info["selected_scale"],
        "resolution_m": res_m,
        "cache_hit": cache_hit,
        "aoi": aoi_meta,
        "grid": {
            "crs_proj4": CHINA_ALBERS_PROJ,
            "width": width,
            "height": height,
            "pixel_area_km2": (res_m * res_m) / 1_000_000.0,
            "aoi_area_km2": round(area_km2, 4),
            "bbox_area_km2": round(bbox_area_km2, 4),
        },
        "boundary_shp": str(boundary_shp),
        "factors": factor_stats,
    }
    manifest_path = extract_dir / "extract_manifest.json"
    write_json(manifest_path, manifest)

    # Record layers (boundary + 5 extracted factors)
    result.layers.append(layer(boundary_shp, "study_area_boundary", "boundary_outline", None))
    for name in FACTORS:
        hint = "ndvi" if name == "ndvi" else ("categorical" if name in CATEGORICAL_FACTORS else "continuous")
        nodata = CAT_NODATA if name in CATEGORICAL_FACTORS else FLOAT_NODATA
        result.layers.append(layer(extract_dir / f"{name}.tif", f"extracted_{name}", hint, nodata))

    result.manifest_json = str(manifest_path)
    result.metrics.extend([
        metric("extract", "研究区", aoi_meta["name"]),
        metric("extract", "自动尺度", source_info["selected_scale"]),
        metric("extract", "目标像元", res_m, "m"),
        metric("extract", "研究区面积", round(area_km2, 2), "km²"),
        metric("extract", "网格尺寸", f"{width}×{height}", "px"),
        metric("extract", "缓存命中", "是" if cache_hit else "否"),
    ])
    return manifest


def _natural_break_edges(values: np.ndarray, classes: int = 5, max_samples: int = 200_000) -> list[float]:
    """1D k-means approximation of Jenks natural breaks (minimizing within-class variance)."""
    clean = values[np.isfinite(values)].astype(np.float64, copy=False)
    if clean.size == 0:
        return []
    uniq = np.unique(clean)
    if uniq.size <= 1:
        return []
    k = min(classes, int(uniq.size))
    if clean.size > max_samples:
        rng = np.random.default_rng(42)
        sample = clean[rng.choice(clean.size, size=max_samples, replace=False)]
    else:
        sample = clean
    centers = np.quantile(sample, np.linspace(0.5 / k, 1.0 - 0.5 / k, k))
    centers = np.unique(centers)
    if centers.size < k:
        centers = np.linspace(float(sample.min()), float(sample.max()), k)
    for _ in range(30):
        idx = np.argmin(np.abs(sample[:, None] - centers[None, :]), axis=1)
        new_centers = centers.copy()
        for c in range(k):
            members = sample[idx == c]
            if members.size:
                new_centers[c] = float(members.mean())
        new_centers.sort()
        if np.allclose(new_centers, centers, rtol=1e-6, atol=1e-9):
            centers = new_centers
            break
        centers = new_centers
    edges = [float((centers[i] + centers[i + 1]) * 0.5) for i in range(len(centers) - 1)]
    return edges


def reclassify_continuous(data: np.ndarray, nodata: float, direction: str = "positive",
                          manual_breaks: list[float] | None = None) -> tuple[np.ndarray, list[float]]:
    valid = np.isfinite(data) & (data != nodata)
    out = np.full(data.shape, CLASS_NODATA, dtype=np.uint8)
    if not valid.any():
        return out, []
    vals = data[valid]
    uniq = np.unique(vals)
    if manual_breaks is not None and len(manual_breaks) > 0:
        edges = sorted(float(x) for x in manual_breaks)
        classes = np.digitize(vals, edges, right=True) + 1
        max_cls = len(edges) + 1
    elif uniq.size < 5:
        # Safe degradation when fewer than 5 unique values exist
        edges = [float((uniq[i] + uniq[i + 1]) * 0.5) for i in range(len(uniq) - 1)]
        classes = np.digitize(vals, edges, right=True) + 1
        max_cls = int(uniq.size)
    else:
        edges = _natural_break_edges(vals, classes=5)
        classes = np.digitize(vals, edges, right=True) + 1
        max_cls = len(edges) + 1

    if str(direction).lower() in {"negative", "inverse"}:
        classes = (max_cls + 1) - classes
    out[valid] = np.clip(classes, 1, 5).astype(np.uint8)
    return out, [round(e, 6) for e in edges]


def reclassify_categorical(data: np.ndarray, nodata: int, mapping_dict: dict[str, int]) -> tuple[np.ndarray, list[int]]:
    valid = data != nodata
    out = np.full(data.shape, CLASS_NODATA, dtype=np.uint8)
    if not valid.any():
        return out, []
    int_map = {int(k): int(v) for k, v in mapping_dict.items()}
    present = [int(v) for v in np.unique(data[valid])]
    unmapped = []
    for code in present:
        if code in int_map:
            level = int_map[code]
            if not 1 <= level <= 5:
                raise ValueError(f"分类映射等级必须在 1–5 之间: {code} -> {level}")
            out[data == code] = np.uint8(level)
        else:
            unmapped.append(code)
    return out, unmapped


def _default_rules() -> dict:
    return read_json(DEFAULT_RULES_PATH)


def run_reclass(config: dict, result: WorkflowResult, log) -> dict:
    """Stage 2: Reclassify 5 extracted factors into 1-5 sensitivity grades."""
    extract_dir = job_path(config, config["extract_dir"]) if config.get("extract_dir") else (result.run_dir / "extracted")
    reclass_dir = result.run_dir / "reclass"
    reclass_dir.mkdir(parents=True, exist_ok=True)

    defaults = _default_rules()
    preset = str(config.get("preset") or "habitat_conservation").lower()
    preset_dirs = PRESET_DIRECTIONS.get(preset, PRESET_DIRECTIONS["habitat_conservation"])
    directions = {**preset_dirs, **(config.get("directions") or {})}
    manual_breaks_cfg = config.get("manual_breaks") or {}
    landcover_map = config.get("landcover_mapping") or defaults["factors"]["landcover"]["mapping"]
    climate_map = config.get("climate_mapping") or defaults["factors"]["climate"]["mapping"]

    factor_reports = {}
    for name in FACTORS:
        src_path = extract_dir / f"{name}.tif"
        if not src_path.is_file():
            raise FileNotFoundError(f"缺少板块一提取结果: {src_path}")
        with rasterio.open(src_path) as src:
            data = src.read(1)
            crs, transform, nodata = src.crs, src.transform, src.nodata
        if name in CONTINUOUS_FACTORS:
            direction = str(directions.get(name, "positive"))
            breaks_override = manual_breaks_cfg.get(name)
            reclassed, edges = reclassify_continuous(data, FLOAT_NODATA if nodata is None else float(nodata), direction, breaks_override)
            unique_valid = int(np.unique(data[np.isfinite(data) & (data != (FLOAT_NODATA if nodata is None else nodata))]).size)
            if 0 < unique_valid < 5:
                result.warnings.append(f"连续因子 {name} 有效唯一值仅 {unique_valid} 个，已自动降级分级")
            meta = {"method": "manual" if breaks_override else "natural_breaks", "direction": direction, "breaks": edges}
        else:
            table = landcover_map if name == "landcover" else climate_map
            reclassed, unmapped = reclassify_categorical(data, CAT_NODATA if nodata is None else int(nodata), table)
            present_classes = [int(v) for v in np.unique(data[data != (CAT_NODATA if nodata is None else int(nodata))])]
            if name == "climate" and len(present_classes) == 1:
                result.warnings.append(f"当前研究区仅含单一气候类型（编码 {present_classes[0]}），气候因子在区内无空间分异")
            if unmapped:
                result.warnings.append(f"分类因子 {name} 存在未映射编码 {unmapped}，已按 NoData 处理")
            meta = {"method": "table", "present_codes": present_classes, "unmapped_codes": unmapped}

        out_path = reclass_dir / f"{name}_class.tif"
        write_raster(out_path, reclassed, crs, transform, CLASS_NODATA, (f"{name}_class",))
        counts = {str(lv): int((reclassed == lv).sum()) for lv in range(1, 6)}
        factor_reports[name] = {**meta, "path": str(out_path), "class_counts": counts}
        result.layers.append(layer(out_path, f"{name}_class", "categorical", CLASS_NODATA))
        log(f"完成因子重分类: {name} -> {out_path.name}")

    boundary_shp = extract_dir / "study_area_boundary.shp"
    if boundary_shp.is_file() and not any(item["role"] == "study_area_boundary" for item in result.layers):
        result.layers.insert(0, layer(boundary_shp, "study_area_boundary", "boundary_outline", None))

    report = {
        "schema_version": "2.0",
        "preset": preset,
        "extract_dir": str(extract_dir),
        "reclass_dir": str(reclass_dir),
        "factors": factor_reports,
    }
    report_path = reclass_dir / "reclass_report.json"
    write_json(report_path, report)
    result.report_json = str(report_path)
    result.metrics.append(metric("reclass", "评价预设", "水土保持" if preset == "soil_water_conservation" else "生境保护"))
    return report


def compute_china_ahp(matrix: list[list[float]], factors: tuple[str, ...] = FACTORS) -> dict:
    """Self-contained 5x5 AHP principal eigenvector weight & CR calculation."""
    arr = np.asarray(matrix, dtype=np.float64)
    n = len(factors)
    if arr.shape != (n, n) or not np.isfinite(arr).all() or (arr <= 0).any():
        raise ValueError(f"AHP 矩阵必须为有限正数 {n}×{n} 矩阵")
    if not np.allclose(np.diag(arr), 1.0, atol=1e-6):
        raise ValueError("AHP 判断矩阵主对角线必须全为 1")
    for i in range(n):
        for j in range(i + 1, n):
            if abs(arr[i, j] * arr[j, i] - 1.0) > 0.05:
                raise ValueError(f"AHP 矩阵第 {i + 1} 行第 {j + 1} 列与互反项乘积偏离 1.0 过大")

    # Power iteration for principal eigenvector (robust and deterministic)
    vec = np.ones(n, dtype=np.float64) / n
    for _ in range(100):
        nxt = arr @ vec
        nxt = nxt / nxt.sum()
        if np.allclose(nxt, vec, atol=1e-12):
            vec = nxt
            break
        vec = nxt
    aw = arr @ vec
    lambda_max = float(np.mean(aw / vec))
    ci = max(0.0, (lambda_max - n) / (n - 1)) if n > 1 else 0.0
    ri = RI_TABLE.get(n, 1.12)
    cr = (ci / ri) if ri > 0 else 0.0
    weights = {name: round(float(w), 6) for name, w in zip(factors, vec)}
    return {
        "factors": list(factors),
        "weights": weights,
        "lambda_max": round(lambda_max, 6),
        "ci": round(ci, 6),
        "ri": ri,
        "cr": round(cr, 6),
        "consistent": bool(cr < 0.10),
    }


def _resolve_weights(config: dict) -> tuple[dict[str, float], dict | None]:
    weight_mode = str(config.get("weight_mode") or ("custom" if config.get("weights") else "ahp")).lower()
    if weight_mode == "custom":
        raw = config.get("weights") or {}
        vals = {}
        for name in FACTORS:
            if name not in raw:
                raise ValueError(f"自定义权重缺少因子: {name}")
            v = float(raw[name])
            if not math.isfinite(v) or v < 0:
                raise ValueError(f"因子 {name} 权重必须为非负有限数")
            vals[name] = v
        total = sum(vals.values())
        if total <= 0:
            raise ValueError("五个因子权重总和必须大于 0")
        if bool(config.get("normalize_weights", True)):
            vals = {k: v / total for k, v in vals.items()}
        elif abs(total - 1.0) > 1e-3:
            raise ValueError(f"自定义权重总和必须等于 1.0（当前 {total:.4f}）")
        return vals, None

    matrix = config.get("ahp_matrix") or DEFAULT_AHP_MATRIX
    ahp = compute_china_ahp(matrix, FACTORS)
    if not ahp["consistent"] and not bool(config.get("allow_inconsistent_ahp", False)):
        raise ValueError(f"AHP 判断矩阵一致性检验未通过（CR = {ahp['cr']:.4f} >= 0.10）")
    return ahp["weights"], ahp


def run_evaluate(config: dict, result: WorkflowResult, log) -> dict:
    """Stage 3: Joint NoData weighted overlay, final 5-class grading, and area stats CSV."""
    reclass_dir = job_path(config, config["reclass_dir"]) if config.get("reclass_dir") else (result.run_dir / "reclass")
    extract_dir = job_path(config, config["extract_dir"]) if config.get("extract_dir") else (result.run_dir / "extracted")
    eval_dir = result.run_dir / "evaluation"
    eval_dir.mkdir(parents=True, exist_ok=True)

    weights, ahp_info = _resolve_weights(config)
    arrays = {}
    ref_crs = ref_transform = ref_shape = None
    for name in FACTORS:
        tif = reclass_dir / f"{name}_class.tif"
        if not tif.is_file():
            raise FileNotFoundError(f"缺少板块二重分类结果: {tif}")
        with rasterio.open(tif) as src:
            arr = src.read(1)
            if ref_crs is None:
                ref_crs, ref_transform, ref_shape = src.crs, src.transform, arr.shape
            elif arr.shape != ref_shape or src.transform != ref_transform:
                raise ValueError(f"重分类栅格网格不一致: {name}")
            arrays[name] = arr

    joint_valid = np.ones(ref_shape, dtype=bool)
    for arr in arrays.values():
        joint_valid &= (arr != CLASS_NODATA) & (arr >= 1) & (arr <= 5)

    score = np.full(ref_shape, FLOAT_NODATA, dtype=np.float32)
    if joint_valid.any():
        acc = np.zeros(ref_shape, dtype=np.float64)
        for name in FACTORS:
            acc[joint_valid] += arrays[name][joint_valid].astype(np.float64) * float(weights[name])
        score[joint_valid] = acc[joint_valid].astype(np.float32)
    else:
        result.errors.append("五个因子在研究区内无共同有效像元")

    final_method = str(config.get("final_method") or "natural_breaks").lower()
    if final_method == "equal_interval":
        final_class, final_breaks = reclassify_continuous(score, FLOAT_NODATA, "positive", [1.8, 2.6, 3.4, 4.2])
    else:
        final_class, final_breaks = reclassify_continuous(score, FLOAT_NODATA, "positive")

    score_path = eval_dir / "sensitivity_score.tif"
    final_path = eval_dir / "final_class.tif"
    write_raster(score_path, score, ref_crs, ref_transform, FLOAT_NODATA, ("sensitivity_score",))
    write_raster(final_path, final_class, ref_crs, ref_transform, CLASS_NODATA, ("final_class",))

    pixel_area_km2 = abs(float(ref_transform.a) * float(ref_transform.e)) / 1_000_000.0
    valid_count = int(joint_valid.sum())
    valid_area_km2 = valid_count * pixel_area_km2
    counts = {lv: int((final_class == lv).sum()) for lv in range(1, 6)}

    rows = []
    for lv in range(1, 6):
        px = counts[lv]
        share = (px / valid_count * 100.0) if valid_count > 0 else 0.0
        rows.append({
            "factor": "final",
            "class_id": lv,
            "class_name": LEVEL_LABELS[lv],
            "pixel_count": px,
            "area_km2": round(px * pixel_area_km2, 4),
            "share_pct": round(share, 2),
        })
    for name in FACTORS:
        arr = arrays[name]
        f_valid = int(((arr >= 1) & (arr <= 5)).sum())
        for lv in range(1, 6):
            px = int((arr == lv).sum())
            share = (px / f_valid * 100.0) if f_valid > 0 else 0.0
            rows.append({
                "factor": name,
                "class_id": lv,
                "class_name": LEVEL_LABELS[lv],
                "pixel_count": px,
                "area_km2": round(px * pixel_area_km2, 4),
                "share_pct": round(share, 2),
            })

    stats_csv = result.run_dir / "china_eco_stats.csv"
    write_csv(stats_csv, rows, ("factor", "class_id", "class_name", "pixel_count", "area_km2", "share_pct"))

    report = {
        "schema_version": "2.0",
        "weight_mode": "ahp" if ahp_info else "custom",
        "weights": {k: round(float(v), 6) for k, v in weights.items()},
        "ahp": ahp_info,
        "final_method": final_method,
        "final_breaks": final_breaks,
        "grid": {
            "width": ref_shape[1],
            "height": ref_shape[0],
            "pixel_area_km2": round(pixel_area_km2, 6),
            "valid_pixel_count": valid_count,
            "valid_area_km2": round(valid_area_km2, 4),
        },
        "final_class_counts": {str(k): v for k, v in counts.items()},
        "outputs": {
            "final_class": str(final_path),
            "score": str(score_path),
            "stats_csv": str(stats_csv),
        },
    }
    report_path = eval_dir / "evaluation_report.json"
    write_json(report_path, report)

    # Put core deliverables first so desktop map shows boundary + final sensitivity on top
    top_layers = []
    boundary_shp = extract_dir / "study_area_boundary.shp"
    if boundary_shp.is_file():
        top_layers.append(layer(boundary_shp, "study_area_boundary", "boundary_outline", None))
    top_layers.extend([
        layer(final_path, "sensitivity_class", "categorical", CLASS_NODATA),
        layer(score_path, "sensitivity_score", "continuous", FLOAT_NODATA),
    ])
    existing_paths = {item["path"] for item in top_layers}
    result.layers = top_layers + [item for item in result.layers if item["path"] not in existing_paths]
    result.stats_csv = str(stats_csv)
    result.report_json = str(report_path)

    result.metrics.append(metric("evaluation", "有效评价面积", round(valid_area_km2, 2), "km²"))
    for lv in range(1, 6):
        share = (counts[lv] / valid_count * 100.0) if valid_count > 0 else 0.0
        result.metrics.append(metric("sensitivity_level", f"{lv}级({LEVEL_LABELS[lv]})",
                                     f"{counts[lv] * pixel_area_km2:.2f} km² ({share:.1f}%)"))
    for name in FACTORS:
        result.metrics.append(metric("weights", FACTOR_LABELS[name], round(float(weights[name]), 4)))
    if ahp_info:
        result.metrics.append(metric("ahp", "CR", round(float(ahp_info["cr"]), 4)))
    if valid_count > 0 and not all(counts.values()):
        result.warnings.append("最终五级生态敏感性存在空等级（研究区局部差异较小）")
    log(f"完成综合评价与面积统计: 有效面积 {valid_area_km2:.2f} km² -> {final_path.name}")
    return report


def manage_cache(action: str, cache_dir: Path | None = None) -> dict:
    """查看或安全清理带 cache_meta.json 标记的本地切片缓存目录（绝不误删无关文件）。"""
    root = cache_dir or DEFAULT_CACHE_DIR
    if action == "clear":
        removed = 0
        if root.exists():
            # Only delete cache subdirectories stamped with cache_meta.json; never touch unrelated files.
            for child in list(root.iterdir()):
                if child.is_dir() and (child / "cache_meta.json").is_file():
                    shutil.rmtree(child, ignore_errors=True)
                    removed += 1
        return {"action": "clear", "cache_dir": str(root), "removed_entries": removed, "total_bytes": 0}
    entries = []
    total_bytes = 0
    if root.exists():
        for child in sorted(root.iterdir()):
            if child.is_dir() and (child / "cache_meta.json").is_file():
                size = sum(p.stat().st_size for p in child.rglob("*") if p.is_file())
                total_bytes += size
                meta = read_json(child / "cache_meta.json")
                entries.append({"id": child.name, "size_bytes": size, **meta})
    return {
        "action": "inspect",
        "cache_dir": str(root),
        "entry_count": len(entries),
        "total_bytes": total_bytes,
        "total_mb": round(total_bytes / (1024 * 1024), 2),
        "entries": entries,
    }


def run(pipeline: str, config: dict, result: WorkflowResult, log) -> None:
    """中国五因子工作流总入口：支持单步执行（extract/reclass/evaluate）或三步联跑（china-all）。"""
    if pipeline == "china-extract":
        run_extract(config, result, log)
        result.finish(2 if result.warnings and not result.layers else 0, "中国五因子提取与对齐完成")
    elif pipeline == "china-reclass":
        run_reclass(config, result, log)
        result.finish(0, "中国五因子重分类完成")
    elif pipeline == "china-evaluate":
        run_evaluate(config, result, log)
        code = 2 if result.errors else 0
        result.finish(code, "中国五因子生态敏感性综合评价完成" if code == 0 else "; ".join(result.errors))
    elif pipeline == "china-all":
        run_extract(config, result, log)
        run_reclass(config, result, log)
        run_evaluate(config, result, log)
        code = 2 if result.errors else 0
        result.finish(code, "中国五因子三步全流程完成" if code == 0 else "; ".join(result.errors))
    else:
        raise ValueError(f"Unsupported China eco pipeline: {pipeline}")
