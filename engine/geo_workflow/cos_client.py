"""Read-only COS access. Credentials and signed URLs stay in memory."""
import json
import os
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

_HINT = ("请在「数据源与缓存设置」中指定外部 COS 凭据文件（参考 engine/cos_credentials.example.json），"
         "或设置 GEOAUTO_COS_CRED_FILE，或配置腾讯云凭据及存储桶环境变量。")
_FIELDS = (("SecretId", "TENCENT_SECRET_ID"), ("SecretKey", "TENCENT_SECRET_KEY"),
           ("Token", "TENCENT_TOKEN"), ("Bucket", "COS_BUCKET"), ("Region", "COS_REGION"))


def load_credentials(cred_file=None):
    path = cred_file or os.getenv("GEOAUTO_COS_CRED_FILE") or os.getenv("COS_CRED_FILE")
    try:
        values = (json.loads(Path(path).read_text(encoding="utf-8-sig")) if path
                  else {key: os.getenv(env) for key, env in _FIELDS})
        creds = {key: (values.get(key) or "").strip() for key, _ in _FIELDS}
        if any(not value for key, value in creds.items() if key != "Token"):
            raise ValueError
        return creds
    except (OSError, ValueError, TypeError, AttributeError):
        raise ValueError(_HINT) from None


def sign_get_urls(creds, prefix, keys, ttl):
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
