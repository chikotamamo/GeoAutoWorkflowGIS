# 源码编译与便携引擎构建指南

本指南介绍如何从零编译 **GeoAutoWorkflowGIS** 的 C# WinForms 桌面程序（`.NET Framework 4.0 / x86 / C# 4.0`），以及如何构建免安装 Python 的 PyInstaller `--onedir` 独立地理计算引擎。

---

## 一、 编译桌面主程序（C# / ArcObjects 10.2）

### 1. 环境前提
- **操作系统**：Windows（推荐 64 位）
- **编译器**：Microsoft .NET Framework 4.0 MSBuild（`C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe`）或 Visual Studio 2010+
- **SDK**：ArcGIS Engine 10.2 Developer Kit for .NET（默认引用路径 `C:\Program Files (x86)\ArcGIS\DeveloperKit10.2\DotNet`，如安装在不同目录可通过 `/p:ArcObjectsSdkDir=...` 覆盖）

### 2. 命令行一键编译（Release | x86 · 零 `.pdb`）
在仓库根目录执行：

```powershell
C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe src\GeoAutoWorkflowGIS.sln `
    /t:Rebuild `
    /p:Configuration=Release `
    /p:Platform=x86
```

如 ArcObjects SDK 安装在自定义目录：

```powershell
C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe src\GeoAutoWorkflowGIS.sln `
    /t:Rebuild `
    /p:Configuration=Release `
    /p:Platform=x86 `
    /p:ArcObjectsSdkDir="D:\ArcGIS\DeveloperKit10.2\DotNet"
```

### 3. 工程关键规范与零 `.pdb` 验证
- **语言与目标平台**：`.csproj` 固定 `<TargetFrameworkVersion>v4.0</TargetFrameworkVersion>`、`<PlatformTarget>x86</PlatformTarget>`、`<LangVersion>4</LangVersion>`，保证原生兼容 Visual Studio 2010 与 ArcGIS Engine 10.2 32 位 COM 组件。
- **禁用 Release 调试符号**：`Release|x86` 配置已显式设置：
  ```xml
  <DebugSymbols>false</DebugSymbols>
  <DebugType>none</DebugType>
  ```
  编译完成后，确认 `src\GeoAutoWorkflowGIS\bin\Release\` 中仅有 `GeoAutoWorkflowGIS.exe`（`0` 个 `.pdb` 文件），且可执行文件二进制内容不包含本机源码路径。
- **高 DPI 布局**：全部 WinForms 窗体保持 `AutoScaleMode = AutoScaleMode.None` 与固定 `ClientSize`，避免高分屏缩放错位。

### 4. 无界面命令行自检
编译后可在后台直接运行 CLI 自检，无需弹出桌面窗口：

```powershell
# 检验 V2 中国行政区划树加载与任务 JSON 载荷构造
.\src\GeoAutoWorkflowGIS\bin\Release\GeoAutoWorkflowGIS.exe --self-test-china

# 检验 C# Runner 探测计算引擎并完整跑通泸定县提取契约
.\src\GeoAutoWorkflowGIS\bin\Release\GeoAutoWorkflowGIS.exe `
    --self-test-runner .\engine\configs\sample_china_extract.json `
    --out .\output\runner_selftest.json
```

---

## 二、 Python 源码开发环境搭建

若仅在开发机直接以脚本模式运行 `engine/workflow_cli.py`，推荐使用 Conda 创建隔离环境（避免 Windows 上 GDAL/PROJ 轮子二进制冲突）：

```powershell
conda create -n geoauto -c conda-forge python=3.11 rasterio fiona pyproj shapely numpy requests certifi affine -y
conda activate geoauto
pip install cos-python-sdk-v5
```

验证环境与 China Albers 投影变换（自动屏蔽 PostGIS/PostgreSQL 环境变量冲突）：

```powershell
python -B engine\workflow_cli.py check-env
```

预期返回单行 UTF-8 JSON，包含 `"status": "success"`、`"exit_code": 0`、`"albers_probe_ok": true`。

---

## 三、 构建免安装便携引擎（PyInstaller `--onedir`）

为了让未安装 Python 的陌生电脑（例如高校机房）开箱运行 V2/COS 工作台，可将 `engine/workflow_cli.py` 打包为独立的 `engine_bin\geo_workflow_engine.exe`：

### 1. 为什么选择 `--onedir` 而非 `--onefile`
- **冷启动快**：地理计算栈包含 GDAL / PROJ / GEOS 等原生 C/C++ DLL 与 `proj.db`、`china_admin_boundaries.gpkg`（总计百余 MB）；`--onefile` 每次运行都会解压至 `%TEMP%`，冷启动慢且易触发机房临时目录权限限制或杀软拦截。
- **路径透明可控**：`--onedir` 将原生 DLL 与数据资源清晰放置在 `_internal\` 目录，配合 `workflow_cli.py` 启动时的 `os.add_dll_directory` 与环境变量覆盖，运行稳定且易于校验。

### 2. 打包关键清单（必须随包放入 `_internal\`）
在隔离的构建环境中安装 `pyinstaller>=6.0` 后，按以下清单收集资源（**切勿整目录拷贝全部 Conda `Library\bin` 以免体积膨胀**——实测按 PE 依赖追踪裁剪可将 313 个 DLL / ~610 MB 精简至 112 个 DLL / ~148 MB，便携引擎总计 414 文件 / ~223.5 MB，连同主程序与样例数据打包为标准便携 ZIP 仅 **~127.8 MB**）：

| 目标包内路径（相对 `_internal\`） | 来源与用途 |
| :--- | :--- |
| `share\proj\`（含 `proj.db`） | Conda `Library\share\proj`，解决陌生机无 PROJ 数据库或与 PostGIS 冲突问题 |
| `share\gdal\` | Conda `Library\share\gdal`，支持完整坐标系与 GeoTIFF/Shapefile 驱动 |
| `certifi\cacert.pem` | HTTPS 根证书包，保证 `public_url` 与 `cos` 模式 TLS 校验正常 |
| `engine\assets\china_admin_boundaries.gpkg` | 中国四级行政区矢量底库 |
| `engine\assets\china_admin_tree.json` | 行政区划四级级联菜单树 |
| `engine\configs\china_eco_default_rules.json` | 默认五因子重分类映射规则 |

### 3. 便携引擎装配与纯净环境验证
将编译产物与打包产物按如下平铺结构装配到一个独立目录（如 `C:\GeoAutoWorkflowGIS_CleanTest\`）：

```text
GeoAutoWorkflowGIS_Portable/
├── GeoAutoWorkflowGIS.exe
├── workflow_settings.json
├── engine_bin/
│   ├── geo_workflow_engine.exe
│   └── _internal/
└── sample_data/
    ├── basic_gis/
    └── eco_luding/
```

在**剥离全部 Conda/Python `PATH` 与 `PROJ_LIB`/`GDAL_DATA`/`GEOAUTO_COS_CRED_FILE` 环境变量**的纯净终端中执行：

```powershell
.\engine_bin\geo_workflow_engine.exe check-env
.\GeoAutoWorkflowGIS.exe --self-test-china
```

当 `check-env` 返回 `"engine_mode": "portable"` 且 `"albers_probe_ok": true`，且桌面端自动识别为 `内置便携引擎` 时，即证明发行包在陌生 Windows 主机上具备完整免装运行能力。
