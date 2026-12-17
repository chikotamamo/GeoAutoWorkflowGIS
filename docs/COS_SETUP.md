# 数据源、公开只读 COG 与腾讯云 COS 配置指南

GeoAutoWorkflowGIS 的 V2 五因子自动化工作台采用 **Cloud Optimized GeoTIFF（COG）+ 本地切片缓存**架构，支持本地离线、无密钥公开只读 HTTPS URL、以及私有腾讯云 COS 三种安全数据源模式。

---

## 一、 三种核心模式对比

| 模式 | `DataSourceMode` | 需要密钥 | 网络要求 | 核心原理与适用场景 |
| :--- | :---: | :---: | :---: | :--- |
| **本地离线模式（默认）** | `local` | 否 | 离线可用 | 读取本地 `manifest.json` 与五因子 COG，默认自动发现内置 `sample_data/eco_luding/china_pilot_bundle` |
| **公开只读 URL 模式** | `public_url` | **否** | 仅需 HTTPS/HTTP | 配置公开只读基址 `CosPublicBaseUrl`，经 HTTP Range（`206 Partial Content`）按研究区外接框窗口拉取 COG 切片，免共享任何密钥 |
| **腾讯云私有 COS 模式** | `cos` | 是（仓库外） | 需访问 COS | 从仓库外 JSON 凭据文件或环境变量读取密钥，在内存中生成短时效只读 GET 预签名 URL，经 `/vsicurl/` 按需窗口读取 |
| **自定义清单 URL** | `remote_cog` | 否 | 需访问清单 URL | 直接指向完整的 `manifest.json` 公网 URL |
| **智能自动模式** | `auto` | 按配置 | 弹性回退 | 依次尝试有效本地包 → `CosPublicBaseUrl` → `RemoteManifestUrl` → 私有 COS；若远程不可用且开启回退，自动切回内置本地样例 |

---

## 二、 模式 1：本地离线模式（`local`，开箱默认）

无需任何额外配置。默认 `workflow_settings.json` 如下：

```json
{
  "DataSourceMode": "local",
  "LocalBundleDir": "",
  "CosPublicBaseUrl": "",
  "CosCredFile": "",
  "CosPrefix": "china/china-dual-scale-2021-v1",
  "RemoteManifestUrl": "",
  "OutputRootDir": "output\\runs",
  "CacheDir": "output\\cache"
}
```

当 `LocalBundleDir` 留空时，程序会自动向上探测 `sample_data\eco_luding\china_pilot_bundle\manifest.json`。如需切换到自建的更大范围离线数据包，在「数据源与缓存设置」对话框中选择包含 `manifest.json` 的文件夹即可。

---

## 三、 模式 2：无密钥公开只读 HTTPS URL（`public_url`）

适合开源数据镜像、校内静态文件服务器、或已配置公开只读访问策略的对象存储前缀，**无需分发任何 SecretId / SecretKey**。

### 1. 服务端要求
- 支持标准的 HTTP `Range` 请求并返回 **`206 Partial Content`**（含 `Accept-Ranges: bytes` 与 `Content-Range` 响应头）；
- 托管一个包含 `manifest.json` 与相对路径 COG 栅格（`cog/*.tif` 或 `100m/*.tif`、`1km/*.tif`）的目录。
- 引擎默认启用零 `HEAD` 优化（`CPL_VSIL_CURL_USE_HEAD=NO`、`GDAL_DISABLE_READDIR_ON_OPEN=EMPTY_DIR`），仅拉取目标研究区窗口字节块，极大节省流量。

### 2. 配置方式
在工作台点击 **数据源与缓存设置...**：
1. **数据源模式**：选择 `public_url（公开只读 HTTPS URL · 零密钥）`；
2. **公开只读基址 URL**：填写基址，例如：
   - 直接指向数据包根目录：`https://example.com/geo-data/china-dual-scale-2021-v1`
   - 或指向存储桶根域名并配合「COS 对象前缀」：`https://example.com` + `CosPrefix = "china/china-dual-scale-2021-v1"`
3. 点击 **保存设置**。

> **清单解析顺序**：引擎先请求 `{CosPublicBaseUrl}/manifest.json`；仅当返回 `HTTP 404` 且 `CosPrefix` 非空时，自动尝试 `{CosPublicBaseUrl}/{CosPrefix}/manifest.json`。命中后按清单所在目录拼接全部相对 COG 路径。

---

## 四、 模式 3：私有腾讯云 COS 模式（`cos`）

适合个人或团队在私有对象存储桶中部署全国双尺度（`100 m` / `1 km`）五因子底库。

### 1. 准备外部凭据文件（严禁放入项目目录或提交 Git）
参考模板 `engine/cos_credentials.example.json`，在**仓库目录之外**（例如 `D:\cos_secrets\cos_credentials.json` 或演示用 U 盘独立目录）创建 JSON 文件：

```json
{
  "SecretId": "YOUR_CAM_SUBACCOUNT_SECRET_ID",
  "SecretKey": "YOUR_CAM_SUBACCOUNT_SECRET_KEY",
  "Token": "",
  "Bucket": "your-bucket-name-1234567890",
  "Region": "ap-beijing"
}
```

- `Token` 仅在使用临时 STS 凭据时填写，长期只读子账号留空即可；
- `Region` 支持任意合规腾讯云 COS 地域标识（如 `ap-beijing`、`ap-shanghai`、`ap-chengdu` 等）。

### 2. 两种注入方式（二选一）
- **方式 A（界面指定文件）**：在「数据源与缓存设置」中将模式切为 `cos`，浏览选择外部 `cos_credentials.json`，确认 `COS 对象前缀`（默认 `china/china-dual-scale-2021-v1`）后保存。
- **方式 B（环境变量注入，推荐机房临演）**：在启动前设置环境变量，不改动任何配置文件：
  ```powershell
  # 指定外部凭据文件路径
  $env:GEOAUTO_COS_CRED_FILE = "E:\usb_secrets\cos_credentials.json"
  .\GeoAutoWorkflowGIS.exe
  ```
  或者直接提供五项环境变量（无需落盘 JSON 文件）：
  `TENCENT_SECRET_ID`、`TENCENT_SECRET_KEY`、`COS_BUCKET`、`COS_REGION`（可选 `TENCENT_TOKEN`）。

### 3. 无凭据时的安全行为
若切换为 `cos` 模式但未提供凭据文件或环境变量，引擎不会崩溃或泄露本机路径，而是返回清晰的中文配置引导提示，指示检查外部凭据文件或切回 `local` / `public_url` 模式。

---

## 五、 本地切片缓存机制与管理

为避免同一研究区反复下载远程 COG，引擎默认开启本地切片缓存（`output\cache\`）：

1. **缓存键隔离**：缓存哈希同时包含 `dataset_version`、`selected_scale`、`resolution_m`、`bounds`、`pacs`、以及 **`source_kind` 与去查询串的来源标识**，确保 `local`、`public_url` 与 `cos` 三类数据源的缓存严格隔离，互不串扰。
2. **二次命中零下载**：同一研究区与同一数据源二次运行时直接命中本地缓存（`cache_hit = true`），不再向远程发起任何 COG 切片读取请求。
3. **安全查看与清理**：
   - 桌面端：打开 **数据源与缓存设置 → 查看缓存占用 / 一键清理缓存**；
   - 命令行：`.\engine_bin\geo_workflow_engine.exe china-cache --action inspect --cache-dir .\output\cache`（清理命令仅删除含 `cache_meta.json` 标记的缓存子目录，绝不误删用户其他文件）。
