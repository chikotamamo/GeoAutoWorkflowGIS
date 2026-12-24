# 机房通用部署与现场演示核查清单

本清单专为高校机房、会议室公用电脑或任意陌生 Windows 主机准备，帮助你在 **3 分钟内完成无 Python 环境下的稳定部署与现场演示**。

---

## 一、 出发前 U 盘携带清单（v1.0.1 最终发行件）

建议在 U 盘根目录建立一个干净的目录（例如 `U:\GeoAutoDemo\`），拷入以下发行文件（详见同目录 `SHA256SUMS.txt` 校验表）：

1. **双形态发行包（二选一，机房首选便携 ZIP）**：
   - **`GeoAutoWorkflowGIS_v1.0.1_Portable.zip`**（约 **`162 MB`**，精确字节与哈希见 `SHA256SUMS.txt`；免安装绿色便携包，含主程序、`engine_bin\` 独立便携引擎、脱敏 `sample_data\`、完整文档、`docs\GeoAutoWorkflowGIS_QuickStart_Demo.mp4` 入门视频与 `启动GeoAutoWorkflowGIS.bat`，零注册表、解压即跑）；
   - **`GeoAutoWorkflowGIS_v1.0.1_Setup.exe`**（约 **`162 MB`**，精确字节与哈希见 `SHA256SUMS.txt`；一键安装程序，支持中文安装路径、自动创建桌面快捷方式，并随附基于 SHA-256 清单的安全卸载脚本 `卸载GeoAutoWorkflowGIS.bat`，卸载时自动保留用户自建输出成果）；
   - 建议提前在 U 盘同时保留一份已解压目录，遇机房解压软件受限时直接整体复制到本地可写盘（如 `D:\GeoAutoDemo\`）。
2. **独立入门演示视频（可选直放）**：
   - **`GeoAutoWorkflowGIS_QuickStart_Demo.mp4`**（`1920×1080 @ 30fps`，约 `2 分 45 秒` / `29.82 MB`，与发行包内视频 SHA-256 一致，便于断网或无 ArcGIS 机位直接播放功能全貌）。
3. **完整性校验文件**：
   - **`SHA256SUMS.txt`**（PowerShell 可用 `Get-FileHash <文件名> -Algorithm SHA256` 逐项核对）。
4. **可选云端演示素材（按需）**：
   - 若现场有外网且拟演示 **公开只读 URL（`public_url`）**：记好只读 HTTPS 基址即可，**无需携带任何密钥**；
   - 若拟演示 **私有腾讯云 COS（`cos`）**：将临时只读子账号 `cos_credentials.json` 单独存放在 U 盘隔离文件夹（切勿拷入软件目录），演示结束后拔出 U 盘即物理断开凭据。

---

## 二、 上机后 60 秒环境快速预检

1. **部署到本地可写目录**：
   - 便携版：将 `GeoAutoWorkflowGIS_v1.0.1_Portable.zip` 解压至本地非系统保护目录（推荐 `D:\GeoAutoDemo\` 或 `%LOCALAPPDATA%\GeoAutoWorkflowGIS\`，避免在只读目录或 `C:\Program Files\` 下运行导致无法写入 `output\`）；
   - 安装版：双击 `GeoAutoWorkflowGIS_v1.0.1_Setup.exe` 按提示选择可写目录（支持中文路径）完成安装。
2. **确认 ArcGIS 10.2 许可**：
   - 双击 `启动GeoAutoWorkflowGIS.bat` 或桌面快捷方式 `GeoAutoWorkflowGIS`；
   - 正常情况 3–5 秒内打开主界面并自动加载 `World.mxd`；
   - 若弹出「GeoAutoWorkflowGIS 启动检查」中文提示框，说明当前机房未安装 ArcGIS 10.2（x86）或 ArcGIS Administrator 许可未激活，请打开 **开始菜单 → ArcGIS → ArcGIS Administrator** 检查 Desktop/Engine 许可状态。
3. **验证免装便携引擎**：
   - 打开顶部菜单 **生态敏感性评价 → 中国五因子生态敏感性自动化工作台（V2）**，确认顶部状态栏显示 **`内置便携引擎`** 与 **`local`**；
   - 即使该电脑未安装 Conda/Python，内置便携引擎也会自动接管全部计算任务。

---

## 三、 现场演示推荐顺序（3 轨容灾兜底）

| 机房环境场景 | 推荐演示路线 | 预期表现 |
| :--- | :--- | :--- |
| **场景 A：机房无网 + 无 Python + 有 ArcGIS 10.2**（最常见） | ① 基础浏览/鹰眼/唯一值渲染/质检 → ② 原生生态敏感性双轨模块（无 Spatial Analyst 许可自动回退 `IPixelBlock3`）→ ③ V2 工作台 `local` 模式跑通泸定县 100 m 一键五因子成图 | 全程离线、零密钥、自动加载五级专题图（`1,920.03 km²`）与面积统计 CSV |
| **场景 B：机房有网 + 无密钥展示云端按需切片** | 在 V2 工作台打开「数据源与缓存设置」→ 切换 `public_url` 并填入公开只读 HTTPS 基址 → 首次跑通 HTTP 206 按需切片 → 同区复跑展示「命中本地缓存、零重复网络拉取」 | 无需暴露任何云端密钥，流畅展示云端切片与缓存加速 |
| **场景 C：机房有网 + 外挂临时只读 COS 凭据演示任意省/县** | 插入存有只读子账号凭据的 U 盘 → 通过「数据源与缓存设置」指向 U 盘内 `cos_credentials.json`（或通过环境变量 `GEOAUTO_COS_CRED_FILE` 启动）→ 行政区级联选择任意省/市/县一键出图 | 实时按需拉取全国双尺度（100 m / 1 km）COG，演示完拔盘零残留 |

---

## 四、 常见问题速查

| 现象 | 原因与解决办法 |
| :--- | :--- |
| 双击主程序弹出「无法初始化 ArcGIS 桌面组件」 | 机房未装 ArcGIS 10.2（x86）或未授权许可；检查 ArcGIS Administrator 许可，或更换已装 ArcGIS 10.2 的机位。 |
| 杀毒软件或 Windows SmartScreen 拦截 `.exe` | 机房优先使用 **`GeoAutoWorkflowGIS_v1.0.1_Portable.zip`** 解压运行；若 SmartScreen 对安装程序提示未知发布者，点击「更多信息 → 仍要运行」。 |
| 中文路径或机房校园网下远程 COS / HTTPS 报错 | v1.0.1 已自动将便携引擎与 `proj/gdal/cacert.pem` 映射至纯 ASCII 目录运行并保留系统代理。若报 `401/403` 请检查只读凭据或有效期；若报 SSL/代理/连接失败，请确认已完成校园网网页认证、关闭异常代理拦截，或切换至 `local` 离线模式保底。 |
| 导出地图或运行工作台提示无写入权限 | 勿在只读 U 盘或 `C:\Program Files\` 内运行；整体移至 `D:\` 或桌面/文档等可写目录即可。 |
| 更改权重后想重新出图但不想重新拉取远程数据 | 保持 V2 工作台当前运行目录不变，直接切换到「板块三」修改 AHP 矩阵或自定义权重，点击「执行当前板块」即可秒级重算。 |
| 演示结束后清理公用电脑痕迹 | 便携版关闭程序后直接删除解压目录即 100% 绿色卸载；安装版运行 `卸载GeoAutoWorkflowGIS.bat` 精确卸载程序与快捷方式（自动保护你的自建输出文件），不写注册表、不留云端凭据。 |
