"""腾讯云私有 COS 只读凭据加载与预签名 URL 生成器（cos_client.py）。

【所属模块与职责】在 V2 中国五因子引擎切换为私有 COS（source_mode=cos）时，安全加载外部凭据
  并在内存中生成短时效 HTTPS 只读 GET 预签名地址（严禁将密钥或签名写入日志或磁盘）。
【上游谁调用本文件】由同目录 china_eco.py 的 _resolve_manifest_and_sources()（仅在私有 COS 模式下）按需导入调用。
【本文件向下调用谁】调用腾讯云官方 SDK（qcloud_cos.CosS3Client）生成带可选临时 Token 的预签名 HTTPS 地址。
【核心运行流程】1.load_credentials 从外部 JSON 或环境变量读取密钥/桶名/地域 → 2.sign_get_urls 逐对象校验相对键名
  → 3.调用 COS SDK 生成 ≤7200 秒的只读签名 URL（拒绝签名 Range 头以支持 GDAL 窗口读取）→ 4.返回给 china_eco.py。
"""

import json
import os
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

_HINT = ("请在「数据源与缓存设置」中指定外部 COS 凭据文件（参考 engine/cos_credentials.example.json），"
         "或设置 GEOAUTO_COS_CRED_FILE，或配置腾讯云凭据及存储桶环境变量。")
_FIELDS = (("SecretId", "TENCENT_SECRET_ID"), ("SecretKey", "TENCENT_SECRET_KEY"),
           ("Token", "TENCENT_TOKEN"), ("Bucket", "COS_BUCKET"), ("Region", "COS_REGION"))


def load_credentials(cred_file=None):
    """按“传入文件 -> 环境变量路径 -> 腾讯云环境变量”顺序加载并校验只读 COS 凭据。

    JSON 文件同时兼容新字段名（SecretId/SecretKey/Token/Bucket/Region）
    与旧环境变量风格字段名（TENCENT_SECRET_ID/TENCENT_SECRET_KEY/TENCENT_TOKEN/COS_BUCKET/COS_REGION）。
    """
    path = cred_file or os.getenv("GEOAUTO_COS_CRED_FILE") or os.getenv("COS_CRED_FILE")
    try:
        if path:
            values = json.loads(Path(path).read_text(encoding="utf-8-sig"))
            if not isinstance(values, dict):
                raise ValueError
            creds = {}
            for key, legacy in _FIELDS:
                raw = values.get(key)
                if raw is None or not str(raw).strip():
                    raw = values.get(legacy)
                if raw is not None and not isinstance(raw, str):
                    raise ValueError
                creds[key] = (raw or "").strip()
        else:
            creds = {key: (os.getenv(env) or "").strip() for key, env in _FIELDS}
        if any(not value for key, value in creds.items() if key != "Token"):
            raise ValueError
        return creds
    except (OSError, ValueError, TypeError, AttributeError):
        raise ValueError(_HINT) from None


def sign_get_urls(creds, prefix, keys, ttl):
    """在内存中为清单与 COG 切片键名批量生成短时效 HTTPS 只读预签名 GET URL。"""
    if not 0 < ttl <= 7200:
        raise ValueError("COS 签名有效期应为 1 至 7200 秒。")
    try:
        from qcloud_cos import CosConfig, CosS3Client

        client = CosS3Client(CosConfig(Region=creds["Region"], SecretId=creds["SecretId"],
                                       SecretKey=creds["SecretKey"], Token=creds["Token"] or None,
                                       Scheme="https"))
        urls = {}
        for key in keys:
            if not key or key.startswith("/") or "\\" in key or ".." in key.split("/") or urlsplit(key).scheme:
                raise ValueError
            params = {"x-cos-security-token": creds["Token"]} if creds["Token"] else {}
            url = client.get_presigned_url(Bucket=creds["Bucket"], Key=f"{prefix}/{key}",
                                           Method="GET", Expired=ttl, Params=params)
            parts = urlsplit(url)
            query = parse_qs(parts.query)
            if (parts.scheme != "https" or not parts.hostname or parts.username is not None
                    or not query.get("q-signature") or "range" in query["q-header-list"][0].lower().split(";")):
                raise ValueError
            urls[key] = url
        return urls
    except Exception:
        raise RuntimeError("COS 只读签名失败，请检查 SDK、凭据和存储桶配置。") from None
