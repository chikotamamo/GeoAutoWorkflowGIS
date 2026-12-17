# Security Policy

## Credential & Data Privacy Principles

GeoAutoWorkflowGIS is designed to be **zero-credential by default**:

1. **Offline-First Default**: Out of the box, `workflow_settings.json` defaults to `"DataSourceMode": "local"`, pointing only to bundled relative sample data (`sample_data/eco_luding/china_pilot_bundle`). No cloud account or API key is required.
2. **No Secrets in Source Control**:
   - Never commit `cos_credentials.json`, `.env`, `.pem`, `.key`, or any cloud access keys to Git (all are excluded via `.gitignore`).
   - Only the empty placeholder template `engine/cos_credentials.example.json` is tracked in source control.
3. **In-Memory Short-Lived Presigned URLs**:
   - When using private Tencent Cloud COS (`source_mode = "cos"`), credentials are read strictly from an external file outside the repository (`CosCredFile` or `GEOAUTO_COS_CRED_FILE`) or process environment variables (`TENCENT_SECRET_ID`, `TENCENT_SECRET_KEY`, `COS_BUCKET`, `COS_REGION`).
   - Presigned GET URLs are generated in memory only, capped at `1–7200` seconds TTL, and never written to logs, job JSONs, or error messages.
   - Error handlers sanitize query strings, signatures (`q-signature`), temporary tokens (`x-cos-security-token`), and bucket AppID suffixes before returning text to the UI or CLI.
4. **Keyless Public Read-Only Mode**:
   - For public or classroom demonstrations without sharing private keys, use `"DataSourceMode": "public_url"` with a read-only HTTPS base URL (`CosPublicBaseUrl`) serving Cloud Optimized GeoTIFF (COG) files over HTTP Range (`206 Partial Content`) requests.
5. **Clean Release Binaries**:
   - Release builds disable `.pdb` debug symbol generation (`<DebugSymbols>false</DebugSymbols>`, `<DebugType>none</DebugType>`) to avoid embedding local developer filesystem paths in distributed executables.

## Recommended Least-Privilege Policy for Private COS

If you connect your own private Tencent Cloud COS bucket:

- Create a dedicated **read-only CAM sub-account** or temporary STS credential rather than using a root account key.
- Restrict permissions strictly to `name/cos:GetObject` on the specific bucket and prefix (for example, `china/china-dual-scale-2021-v1/*`).
- Keep the bucket ACL set to **Private** unless you intentionally publish an open read-only dataset for `public_url` mode.
- Rotate or revoke temporary credentials immediately after shared-computer demonstrations.

## Reporting a Vulnerability

If you discover a security issue (such as credential leakage in logs, path traversal, or unsafe deserialization):

- Please avoid posting real keys or sensitive environment details in public issues.
- Open a private security advisory on GitHub (`chikotamamo/GeoAutoWorkflowGIS` → **Security** → **Advisories**) or describe the minimal reproduction steps without sensitive payloads so a fix can be issued promptly.
