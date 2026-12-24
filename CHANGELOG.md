# Changelog

All notable changes to **GeoAutoWorkflowGIS** are documented in this file.

## [1.0.1] - 2026-12-24

### Fixed
- **Portable Engine Chinese-Path & COS HTTPS Fix**:
  - Fixed `UnicodeDecodeError` in `rasterio` when `CURL_CA_BUNDLE`, `PROJ_DATA`, or `GDAL_DATA` resided under non-ASCII (e.g., Chinese) directories on Windows GBK code pages by adding `ensure_ascii_ca_bundle()` and `ensure_ascii_runtime_dir()` in `engine/geo_workflow/common.py` and wiring them in `engine/workflow_cli.py` and `engine/geo_workflow/china_eco.py`.
  - Added `EnsureAsciiPortableExe()` in `PythonWorkflowRunner.cs` so the C# host stages `engine_bin/` into a writable ASCII directory when launched from a non-ASCII path, avoiding Windows SChannel / `libcurl` certificate-path failures and PyInstaller nested-subprocess inheritance.
  - Sanitized host GIS/TLS environment variables (`PROJ_LIB`, `PROJ_DATA`, `GDAL_DATA`, `GDAL_DRIVER_PATH`, `GDAL_CONFIG_FILE`, `PROJ_NETWORK`, `CURL_CA_BUNDLE`, `REQUESTS_CA_BUNDLE`, `SSL_CERT_FILE`, `PYTHONHOME`, `PYTHONPATH`, `PYTHONUSERBASE`) in portable mode while preserving system `HTTP_PROXY`/`HTTPS_PROXY`/`NO_PROXY`.
  - Added `sanitize_remote_error()` and `_classify_remote_error()` to surface clear, redacted failure causes (HTTP 401/403/404, SSL/TLS, proxy, timeout, network, or encoding) instead of swallowing remote raster exceptions.
  - Updated `engine/geo_workflow/cos_client.py:load_credentials()` to accept both new JSON key names (`Bucket`/`Region`/`SecretId`/`SecretKey`/`Token`) and legacy environment-style key names (`COS_BUCKET`/`COS_REGION`/`TENCENT_SECRET_ID`/`TENCENT_SECRET_KEY`/`TENCENT_TOKEN`).
- **Installer Script Line Endings**:
  - Normalized hybrid `install.cmd` / `uninstall.cmd` generation to strict CRLF line endings.

### Changed
- **VS2010 Designer Menu Alignment**:
  - Moved all 7 top-level menu groups and dropdown items into `Form1.Designer.cs` with direct event binding in `Form1.cs`, eliminating duplicate dynamic menu construction while preserving `Form1.resx` and the `GeoAutoWorkflowGIS` brand.
- **Documentation & Version Bump**:
  - Added structured 4-part call-chain header comments across core C# and Python source files for maintainability.
  - Bumped assembly version to `1.0.1.0` and updated release filenames in `README.md` and `docs/LAB_DEMO_CHECKLIST.md`.

## [1.0.0] - 2026-12-17

### Added
- **Portable Python Engine Support (`engine_bin/geo_workflow_engine.exe`)**:
  - Added PyInstaller `--onedir` standalone geospatial engine bundling `rasterio`, `fiona`, `pyproj`, `shapely`, `numpy`, `requests`, `cos-python-sdk-v5`, `GDAL_DATA`, `PROJ_LIB` (`proj.db`), CA certificates, and China administrative boundary/rule assets.
  - Implemented automatic runtime engine priority detection in `WorkflowRuntimeSettings` and `PythonWorkflowRunner`: bundled portable engine → user-configured `PythonExePath` / `GEOAUTO_PYTHON` → system `PATH` / Conda `python.exe`, with clear source feedback in both the workbench UI and logs.
  - Added unified `check-env` CLI subcommand verifying `proj.db`, `GDAL_DATA`, and live `EPSG:4326` → China Albers projection transforms in both portable and source modes.
- **Keyless Public Read-Only COG Mode (`public_url` / `CosPublicBaseUrl`)**:
  - Added `CosPublicBaseUrl` configuration field and UI entry in `DataSourceSettingsDialog` for zero-key HTTP Range (`206 Partial Content`) COG reading against public read-only HTTPS/HTTP mirrors.
  - Added automatic `manifest.json` resolution (`{base}/manifest.json` with `404` fallback to `{base}/{cos_prefix}/manifest.json`) and source-isolated local tile caching to prevent cross-source cache collisions.
- **Friendly ArcGIS 10.2 Pre-Flight Check**:
  - Isolated ArcObjects runtime initialization behind a non-inlined desktop entry point in `Program.cs`, displaying clear Chinese troubleshooting guidance when ArcGIS 10.2 (x86) or license bindings are unavailable instead of crashing with raw COM/JIT exceptions.
- **Self-Contained COS Client (`engine/geo_workflow/cos_client.py`)**:
  - Replaced external deployment script dependency with a clean, region-agnostic, in-memory presigned GET helper supporting both external JSON credential files and environment variables, with friendly guidance when credentials are absent.
- **Open-Source Documentation, Media & Dual Distribution**:
  - Added `README.md` (with 4 sanitized desktop screenshots under `docs/images/`), `docs/USER_GUIDE.md`, `docs/COS_SETUP.md`, `docs/BUILD_GUIDE.md`, `docs/LAB_DEMO_CHECKLIST.md`, `LICENSE` (MIT), `SECURITY.md`, `.gitignore`, `engine/requirements.txt`, and `engine/cos_credentials.example.json`.
  - Added 2.5–3 minute neutral quick-start demo video (`GeoAutoWorkflowGIS_QuickStart_Demo.mp4`, 1080p30 H.264/AAC) and dual release packages (`GeoAutoWorkflowGIS_v1.0.0_Portable.zip` + `GeoAutoWorkflowGIS_v1.0.0_Setup.exe` with Chinese path support, desktop shortcut, and SHA-256 safe uninstaller).

### Changed
- Standardized repository and bundled sample dataset layout into `sample_data/basic_gis/` and `sample_data/eco_luding/` with zero hardcoded local paths.
- Updated `GeoAutoWorkflowGIS.csproj` (`Release|x86`) to disable debug symbols (`<DebugSymbols>false</DebugSymbols>`, `<DebugType>none</DebugType>`) for clean, zero-`.pdb` release binaries.

### Fixed
- Fixed `LayerRendererDialog.ApplyVectorUnique` to assign `renderer.DefaultSymbol` before enabling `renderer.UseDefaultSymbol = true`.
- Fixed `china_eco.py` cache keys to include data source kind and sanitized manifest URL so local and remote tile caches stay properly isolated.
