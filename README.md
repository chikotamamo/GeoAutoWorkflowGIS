# GeoAutoWorkflowGIS

> **中文开源桌面 GIS 与多因子生态敏感性自动化处理工作台**
>
> 基于 **C# WinForms + ArcGIS Engine 10.2 (.NET 4.0 / x86)** 与 **Python GDAL/Rasterio 便携计算引擎**构建，集基础地图浏览、图层符号化、矢量编辑撤销栈、空间质检统计、原生双轨生态敏感性评价以及全国/区域五因子自动化工作流于一体。

[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%20x86%20%2F%20x64-blue.svg)](#运行环境要求)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.0%20(C%23%204.0)-purple.svg)](#从源码编译)
[![Python Engine](https://img.shields.io/badge/Engine-Portable%20PyInstaller%20%7C%20Python%203.11-teal.svg)](#免装-python-便携引擎架构)

---

## 核心特性

- **开箱即用 · 默认离线零密钥**：内置去敏样例数据（世界基础地图、矢量编辑样例与四川泸定县 5 因子 COG 样例包），首次启动即自动载入示例地图，默认 `DataSourceMode = "local"`，无需任何云端账号即可离线跑通全套功能。
- **免装 Python 的独立便携引擎**：发行包随附 PyInstaller `--onedir` 独立地理计算引擎（`engine_bin/geo_workflow_engine.exe`），完整内置 `GDAL`、`PROJ (proj.db)`、`rasterio`、`fiona`、`pyproj`、`shapely`、`numpy`、`cos-python-sdk-v5` 及中国四级行政区矢量底库。陌生电脑无需安装 Conda 或配置环境变量，即可直接运行 V2 自动化工作台。
- **原生 ArcObjects 零 Python 双轨生态评价**：桌面端原生模块（边界裁剪、重分类、归一化加权叠加）不依赖 Python，且内置 Spatial Analyst 扩展许可探测——有扩展许可时调用 GP 工具，无许可时自动无缝回退至核心引擎 `IPixelBlock3` 分块计算并严格保留 NoData。
- **三轨安全数据源与本地切片缓存**：
  - `local`（默认）：本地离线数据包，零网络、零密钥；
  - `public_url`：无密钥公开只读 HTTPS/HTTP 基址，经 HTTP Range（`206 Partial Content`）按需窗口拉取 COG 切片并写入本地缓存；
  - `cos`：腾讯云私有 COS 对象存储，仅从仓库外部凭据文件或环境变量读取密钥，内存生成短时效只读预签名 URL，绝不落盘或入库。
- **机房与高 DPI 友好**：全套自定义窗体统一设置 `AutoScaleMode.None` 防止 125%–200% 缩放错位；启动时若未检测到 ArcGIS 10.2 运行时或有效许可，弹出清晰中文排查提示而非裸抛 COM 异常闪退。

---

## 界面预览

以下均为脱敏实机运行截图（默认离线 `local` 模式，自动命中内置便携引擎）：

### 1. 主界面（地图浏览、图层目录、鹰眼联动与唯一值渲染）
![主界面（地图浏览、图层目录、鹰眼联动与唯一值渲染）](docs/images/01_main_window.png)

### 2. 原生双轨生态敏感性评价（边界裁剪 / 重分类 / 加权叠加）
![原生双轨生态敏感性评价（边界裁剪、重分类与归一化加权叠加）](docs/images/02_native_eco_workflow.png)

### 3. V2 五因子生态敏感性自动化工作台（行政区联动 + AHP 检验 + 五级成图）
![V2 五因子生态敏感性自动化工作台](docs/images/03_v2_workbench.png)

### 4. 三轨数据源与切片缓存设置对话框
![三轨数据源与切片缓存设置对话框](docs/images/04_datasource_settings.png)

> 2.5–3 分钟实机操作入门视频（`GeoAutoWorkflowGIS_QuickStart_Demo.mp4`）随 Releases 双发行包一同提供。

---

## 系统架构

```text
GeoAutoWorkflowGIS.exe (.NET 4.0 / x86 / WinForms + ArcObjects 10.2)
├── 基础 GIS 模块         ── 地图浏览 / 鹰眼联动 / 图层渲染（唯一值、分级、点密度、灰度拉伸）
│                           矢量编辑撤销栈 / 要素查询统计 / 五项数据质量检查 / 300 dpi 出图
├── 原生生态评价模块       ── 边界裁剪 / GP 与 IPixelBlock3 双轨重分类 / 归一化加权叠加（零 Python）
└── 自动化工作台（V2 / V1）── PythonWorkflowRunner 自动探测链：
                              [1] 同级内置便携引擎 engine_bin\geo_workflow_engine.exe（优先）
                              [2] 用户配置 PythonExePath / 环境变量 GEOAUTO_PYTHON
                              [3] 系统 PATH / Conda gis 环境 python.exe
                                   │
                                   ▼
                              地理计算引擎（Albers 等面积重投影 / Jenks 自然断点 / AHP CR<0.10）
                                   ├── local      ── 本地 sample_data\eco_luding\china_pilot_bundle
                                   ├── public_url ── 无密钥公开只读 HTTPS COG（HTTP 206 + 本地缓存）
                                   └── cos        ── 私有腾讯云 COS（外部凭据 + 内存预签名）
```

---

## 运行环境要求

| 组件 | 要求 | 说明 |
| :--- | :--- | :--- |
| 操作系统 | Windows 7 / 10 / 11（推荐 64 位 Windows） | 主程序为 x86（32 位），便携计算引擎为 x64（跨进程调用） |
| .NET 运行库 | Microsoft .NET Framework 4.0（完整版） | Windows 10/11 通常已内置 |
| ArcGIS 运行时 | ArcGIS Desktop 10.2 或 ArcGIS Engine 10.2 Runtime（x86） | 需具备有效许可；缺失时启动自动弹出中文排查提示，便携引擎 CLI 仍可独立运行 |
| Python 环境 | **发行版免安装**；源码开发需 Python 3.10+ | 发行包已内置独立便携引擎 `engine_bin\` |

---

## 快速上手

### 方式一：直接使用双发行版（推荐机房与快速上手）

GitHub Releases 同步提供两种免配 Python 发行包（均内置 `engine_bin\` 便携引擎、脱敏样例数据与 `GeoAutoWorkflowGIS_QuickStart_Demo.mp4` 入门演示视频）：

- **免安装便携包（机房首选）**：下载 `GeoAutoWorkflowGIS_v1.0.0_Portable.zip`，解压至任意可写目录（例如 `D:\GeoAutoWorkflowGIS\`），双击 `启动GeoAutoWorkflowGIS.bat` 或 `GeoAutoWorkflowGIS.exe` 即可运行，零注册表残留。
- **一键安装程序（个人电脑首选）**：下载 `GeoAutoWorkflowGIS_v1.0.0_Setup.exe`，支持中文安装路径、自动创建桌面快捷方式，并随附基于 SHA-256 精确清单的安全卸载脚本 `卸载GeoAutoWorkflowGIS.bat`（卸载时自动保留用户自建输出成果）。

启动后操作路径：

1. 程序自动加载内置 `sample_data\basic_gis\World\World.mxd`；
2. 点击顶部菜单 **生态敏感性评价 → 中国五因子生态敏感性自动化工作台（V2）**：
   - 顶部状态栏自动显示 `内置便携引擎` 与 `local`；
   - 板块一快捷选中 **四川 · 甘孜 · 泸定县**（100 m 尺度）；
   - 点击 **一键全流程（三步联跑）**，完成后自动将研究区边界与五级生态敏感性专题图加载至主地图，并在底部表格显示五级面积占比与 AHP `CR` 检验值。

> 机房 U 盘携带与现场演示速查清单请见 [docs/LAB_DEMO_CHECKLIST.md](docs/LAB_DEMO_CHECKLIST.md)。

### 方式二：无 ArcGIS 环境单独验证便携引擎 CLI

即使在未安装 ArcGIS 10.2 的普通电脑上，也可以直接调用便携引擎完成数据自检与生态敏感性计算：

```powershell
# 1. 环境与 China Albers 投影自检
.\engine_bin\geo_workflow_engine.exe check-env

# 2. 查看本地缓存占用
.\engine_bin\geo_workflow_engine.exe china-cache --action inspect --cache-dir .\output\cache
```

### 方式三：从源码编译与开发

```powershell
# 使用 .NET 4.0 MSBuild 编译 Release|x86（零警告、零 .pdb）
C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe src\GeoAutoWorkflowGIS.sln /t:Rebuild /p:Configuration=Release /p:Platform=x86
```

完整的 VS2010 / MSBuild 编译步骤与 PyInstaller 独立便携引擎构建指南请查阅 [docs/BUILD_GUIDE.md](docs/BUILD_GUIDE.md)。

---

## 数据源五模式与三轨安全接入速览

| 模式 (`DataSourceMode`) | 是否需要密钥 | 适用场景 | 缓存支持 |
| :--- | :---: | :--- | :---: |
| `local`（默认） | 否 | 离线演示、机房断网兜底、本地样例验证 | 支持 |
| `public_url` | **否** | 公开只读 HTTPS/HTTP 静态桶或镜像站，经 HTTP 206 按需切片 | 支持（二次零 COG 请求） |
| `cos` | 是（外部文件/环境变量） | 私有腾讯云 COS 全国双尺度（100 m / 1 km）COG 底库 | 支持 |
| `remote_cog` | 否 | 直接指定公网 `manifest.json` 清单 URL 拉取远端 COG | 支持 |
| `auto` | 按配置自动回退 | 优先本地/公开源/COS，远程不可用时平滑回退本地样例 | 支持 |

详细配置方法与最小权限安全策略见 [docs/COS_SETUP.md](docs/COS_SETUP.md)。

---

## 目录结构

```text
GeoAutoWorkflowGIS/
├── README.md                              # 项目总览
├── LICENSE                                # MIT 开源协议
├── SECURITY.md                            # 安全策略与零密钥规范
├── CHANGELOG.md                           # 版本变更记录
├── workflow_settings.json                 # 默认相对路径配置（local 离线零密钥）
├── docs/
│   ├── USER_GUIDE.md                      # 桌面全功能使用指南
│   ├── COS_SETUP.md                       # 离线 / 公开只读 URL / 私有 COS 配置指南
│   ├── BUILD_GUIDE.md                     # 源码编译与 PyInstaller 便携引擎构建指南
│   └── LAB_DEMO_CHECKLIST.md              # 机房通用部署与现场演示核查清单
├── src/
│   ├── GeoAutoWorkflowGIS.sln             # Visual Studio 2010 解决方案
│   └── GeoAutoWorkflowGIS/                # C# WinForms + ArcObjects 10.2 源码
├── engine/
│   ├── workflow_cli.py                    # CLI 统一入口（check-env / run / ahp / validate-grid / china-cache）
│   ├── requirements.txt                   # Python 源码开发依赖列表
│   ├── cos_credentials.example.json       # COS 凭据空模板（严禁填写真实密钥入库）
│   ├── assets/                            # 中国四级行政区矢量底库与级联树
│   ├── configs/                           # 默认生态分级规则与示例配置
│   └── geo_workflow/                      # 生态敏感性核心引擎与内存 COS 签名客户端
└── sample_data/
    ├── basic_gis/                         # 基础浏览、渲染、统计与矢量编辑示例数据
    └── eco_luding/                        # 泸定县生态敏感性原生样例与本地 COG 数据包
```

---

## 文档导航

- [用户使用手册（USER_GUIDE.md）](docs/USER_GUIDE.md) — 基础浏览、图层符号化、矢量编辑、质检统计、原生双轨与 V2 工作台全流程说明
- [数据源与云端 COG 配置（COS_SETUP.md）](docs/COS_SETUP.md) — `local` / `public_url` / `cos` 配置、HTTP 206 缓存机制与最小权限策略
- [源码编译与便携引擎打包（BUILD_GUIDE.md）](docs/BUILD_GUIDE.md) — VS2010 / MSBuild 编译、零 `.pdb` 校验与 PyInstaller 打包流程
- [机房部署与现场演示核查单（LAB_DEMO_CHECKLIST.md）](docs/LAB_DEMO_CHECKLIST.md) — 陌生机房电脑零折腾上机与应急兜底清单
- [安全政策（SECURITY.md）](SECURITY.md) — 凭据隔离、日志脱敏与漏洞反馈

## 开源许可

本项目基于 [MIT License](LICENSE) 开源。
- 商业地理信息运行时 **ArcGIS Engine / Desktop 10.2** 归 Esri 所有，不包含在本仓库中，需由用户在本地合法安装与授权。
- 内置示例遥感与地理底图数据仅用于功能验证与技术演示。
