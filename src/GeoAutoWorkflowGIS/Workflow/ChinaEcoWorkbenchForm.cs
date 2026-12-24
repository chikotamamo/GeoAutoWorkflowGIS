/* ============================================================================
 * 文件名：Workflow\ChinaEcoWorkbenchForm.cs
 * 【所属模块与职责】V2 中国地区五因子生态敏感性自动化评价工作台窗体，按“研究范围提取 →
 *   五因子 1–5 级重分类 → AHP/自定义加权综合评价与成图”三板块组织全国双尺度（100m / 1km）分析。
 * 【上游谁调用本文件】由 Form1.OpenChinaEcoWorkbench()（菜单“中国五因子自动化工作台”）创建并激活；
 *   Program.SelfTestChina() 也会调用 RunHeadlessSelfTest() 做无头契约自检。
 * 【本文件向下调用谁】
 *   - 资源与配置：WorkflowRuntimeSettings 读取 engine\assets\china_admin_tree.json 与默认规则 JSON，
 *     可弹出 DataSourceSettingsDialog 切换离线包/公开 HTTPS/私有 COS；
 *   - 进程调度：序列化 job_*.json → PythonWorkflowRunner.RunWorkflow()/ComputeAhp()
 *     → engine\workflow_cli.py（或 engine_bin\geo_workflow_engine.exe）→ geo_workflow\china_eco.py；
 *   - 地图回载：回调 Form1 传入的 RasterAutoLoader.LoadWorkflowLayers() 把结果边界与栅格自动加载回主图。
 * 【核心运行流程】1.选择全国四级行政区或 BBOX 并构造任务 JSON → 2.后台线程调用 PythonWorkflowRunner 分步或三步联跑
 *   → 3.解析 workflow_result.json 展示统计指标表与实时日志 → 4.加载核心成果图层并支持导出统计 CSV 与 300dpi 出图。
 * ============================================================================ */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GeoAutoWorkflowGIS.Workflow
{
    /// <summary>
    /// V2 中国地区五因子生态敏感性自动化工作台（三板块：范围提取 -> 重分类 -> AHP/自定义权重评价）。
    /// 严格遵守 .NET 4.0 / x86 / C# 4.0 与 AutoScaleMode.None 高 DPI 规范。
    /// </summary>
    public sealed class ChinaEcoWorkbenchForm : Form
    {
        private sealed class AdminNode
        {
            public string Code;
            public string Name;
            public string Level;
            public double[] Bounds;
            public int[] Pacs;
            public List<AdminNode> Children = new List<AdminNode>();
            public override string ToString() { return Name; }
        }

        private static readonly string[] FactorKeys = { "dem", "slope", "ndvi", "landcover", "climate" };
        private static readonly string[] FactorTitles = { "DEM(高程)", "坡度", "NDVI", "土地利用", "气候类型" };
        private static readonly double[,] DefaultAhp = {
            { 1.0, 0.5, 0.3333, 0.5, 1.0 },
            { 2.0, 1.0, 1.0, 1.0, 2.0 },
            { 3.0, 1.0, 1.0, 1.5, 2.0 },
            { 2.0, 1.0, 0.6667, 1.0, 1.5 },
            { 1.0, 0.5, 0.5, 0.6667, 1.0 }
        };

        private readonly WorkflowRuntimeSettings settings;
        private readonly string settingsPath;
        private readonly Func<IList<WorkflowLayerOutput>, bool, RasterLoadResult> loadLayersCallback;
        private readonly Action exportMapCallback;

        private PythonWorkflowRunner activeRunner;
        private bool isRunning;
        private string currentRunDir;
        private string lastStatsCsv;
        private AdminNode countryRoot;
        private Dictionary<string, int> defaultLandcoverMap = new Dictionary<string, int>();
        private Dictionary<string, int> defaultClimateMap = new Dictionary<string, int>();

        // Top summary
        private Label sourceSummaryLabel;
        private Label runDirLabel;

        // TabControl
        private TabControl tabs;

        // Stage 1: AOI & extract
        private RadioButton radioAdmin;
        private RadioButton radioBbox;
        private ComboBox provinceCombo;
        private ComboBox cityCombo;
        private ComboBox countyCombo;
        private TextBox minLonBox;
        private TextBox minLatBox;
        private TextBox maxLonBox;
        private TextBox maxLatBox;
        private CheckBox useCacheCheck;
        private Label scaleHintLabel;

        // Stage 2: Reclass
        private ComboBox presetCombo;
        private ComboBox demDirCombo;
        private ComboBox slopeDirCombo;
        private ComboBox ndviDirCombo;
        private DataGridView landcoverGrid;
        private DataGridView climateGrid;

        // Stage 3: Evaluate
        private RadioButton radioAhp;
        private RadioButton radioCustomWeight;
        private DataGridView ahpGrid;
        private bool updatingAhp;
        private Label ahpSummaryLabel;
        private NumericUpDown[] customWeightInputs = new NumericUpDown[5];
        private Label weightSumLabel;
        private ComboBox finalMethodCombo;
        private DataGridView statsGrid;

        // Footer & logs
        private Button runStageBtn;
        private Button runAllBtn;
        private Button cancelBtn;
        private Button exportCsvBtn;
        private Button exportMapBtn;
        private TextBox logBox;

        public ChinaEcoWorkbenchForm(
            WorkflowRuntimeSettings runtimeSettings,
            string runtimeSettingsPath,
            Func<IList<WorkflowLayerOutput>, bool, RasterLoadResult> loadLayers,
            Action exportMap)
        {
            settings = runtimeSettings ?? new WorkflowRuntimeSettings();
            settingsPath = runtimeSettingsPath;
            loadLayersCallback = loadLayers;
            exportMapCallback = exportMap;

            InitializeUi();
            LoadAdminTree();
            LoadDefaultRuleTables();
            RefreshSourceSummary();
        }

        private void InitializeUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(880, 680);
            Font = new Font("Microsoft YaHei UI", 9F);
            Text = "中国地区五因子生态敏感性自动化评价工作台（V2）";

            // Top bar
            sourceSummaryLabel = new Label { Left = 16, Top = 12, Width = 540, Height = 22, AutoEllipsis = true, ForeColor = Color.DarkSlateBlue };
            Button settingsBtn = new Button { Text = "数据源与缓存设置...", Left = 568, Top = 8, Width = 145, Height = 26 };
            settingsBtn.Click += delegate { OpenDataSourceSettings(); };
            Button resetRunBtn = new Button { Text = "新建运行目录", Left = 722, Top = 8, Width = 140, Height = 26 };
            resetRunBtn.Click += delegate { ResetRunDir(); };
            runDirLabel = new Label { Left = 16, Top = 36, Width = 846, Height = 20, ForeColor = Color.DimGray, Text = "当前运行目录：（执行板块一或全流程时自动创建；板块三可原地复用实现改权重秒级重算）" };

            tabs = new TabControl { Left = 16, Top = 62, Width = 848, Height = 398 };
            tabs.TabPages.Add(BuildStage1Tab());
            tabs.TabPages.Add(BuildStage2Tab());
            tabs.TabPages.Add(BuildStage3Tab());

            // Action strip
            int btnY = 468;
            runStageBtn = new Button { Text = "执行当前板块", Left = 16, Top = btnY, Width = 125, Height = 32 };
            runStageBtn.Click += delegate { ExecuteSelectedStage(false); };
            runAllBtn = new Button { Text = "一键全流程（三步联跑）", Left = 150, Top = btnY, Width = 175, Height = 32, BackColor = Color.FromArgb(33, 128, 73), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            runAllBtn.Click += delegate { ExecuteSelectedStage(true); };
            cancelBtn = new Button { Text = "取消运行", Left = 335, Top = btnY, Width = 90, Height = 32, Enabled = false };
            cancelBtn.Click += delegate { if (activeRunner != null) activeRunner.Cancel(); };
            exportCsvBtn = new Button { Text = "导出统计 CSV", Left = 610, Top = btnY, Width = 115, Height = 32, Enabled = false };
            exportCsvBtn.Click += delegate { ExportStatsCsv(); };
            exportMapBtn = new Button { Text = "300dpi 出图", Left = 735, Top = btnY, Width = 128, Height = 32 };
            exportMapBtn.Click += delegate { if (exportMapCallback != null) exportMapCallback(); };

            logBox = new TextBox
            {
                Left = 16, Top = 508, Width = 848, Height = 156,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.5F), BackColor = Color.FromArgb(248, 249, 251)
            };

            Controls.AddRange(new Control[] {
                sourceSummaryLabel, settingsBtn, resetRunBtn, runDirLabel,
                tabs, runStageBtn, runAllBtn, cancelBtn, exportCsvBtn, exportMapBtn, logBox
            });
        }

        private TabPage BuildStage1Tab()
        {
            TabPage page = new TabPage("板块一：研究范围与掩膜提取");
            page.BackColor = Color.White;

            radioAdmin = new RadioButton { Text = "按中国行政区划四级联动选择", Left = 20, Top = 18, Width = 240, Checked = true };
            radioBbox = new RadioButton { Text = "按 WGS84 经纬度范围 (BBOX)", Left = 280, Top = 18, Width = 240 };
            EventHandler toggleMode = delegate { UpdateAoiModeState(); };
            radioAdmin.CheckedChanged += toggleMode;
            radioBbox.CheckedChanged += toggleMode;

            GroupBox adminGroup = new GroupBox { Text = "行政区划级联（全国 -> 省/直辖市 -> 地级市/州 -> 区/县）", Left = 20, Top = 48, Width = 800, Height = 110 };
            adminGroup.Controls.Add(new Label { Text = "省 / 直辖市：", Left = 16, Top = 30, Width = 85 });
            provinceCombo = new ComboBox { Left = 102, Top = 26, Width = 165, DropDownStyle = ComboBoxStyle.DropDownList };
            adminGroup.Controls.Add(new Label { Text = "地级市 / 州：", Left = 282, Top = 30, Width = 85 });
            cityCombo = new ComboBox { Left = 368, Top = 26, Width = 165, DropDownStyle = ComboBoxStyle.DropDownList };
            adminGroup.Controls.Add(new Label { Text = "区 / 县：", Left = 548, Top = 30, Width = 62 });
            countyCombo = new ComboBox { Left = 612, Top = 26, Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };

            Button ludingBtn = new Button { Text = "快捷选中：四川·甘孜·泸定县（试点演示）", Left = 16, Top = 66, Width = 270, Height = 28 };
            ludingBtn.Click += delegate { SelectLudingPreset(); };
            provinceCombo.SelectedIndexChanged += delegate { OnProvinceChanged(); };
            cityCombo.SelectedIndexChanged += delegate { OnCityChanged(); };
            countyCombo.SelectedIndexChanged += delegate { UpdateScaleHint(); };
            adminGroup.Controls.AddRange(new Control[] { provinceCombo, cityCombo, countyCombo, ludingBtn });

            GroupBox bboxGroup = new GroupBox { Text = "经纬度范围（WGS84 十进制度）", Left = 20, Top = 168, Width = 800, Height = 85 };
            bboxGroup.Controls.Add(new Label { Text = "最小经度：", Left = 16, Top = 34, Width = 72 });
            minLonBox = new TextBox { Left = 88, Top = 30, Width = 105, Text = "102.05" };
            bboxGroup.Controls.Add(new Label { Text = "最小纬度：", Left = 208, Top = 34, Width = 72 });
            minLatBox = new TextBox { Left = 280, Top = 30, Width = 105, Text = "29.70" };
            bboxGroup.Controls.Add(new Label { Text = "最大经度：", Left = 400, Top = 34, Width = 72 });
            maxLonBox = new TextBox { Left = 472, Top = 30, Width = 105, Text = "102.18" };
            bboxGroup.Controls.Add(new Label { Text = "最大纬度：", Left = 592, Top = 34, Width = 72 });
            maxLatBox = new TextBox { Left = 664, Top = 30, Width = 115, Text = "29.83" };
            EventHandler bboxChange = delegate { UpdateScaleHint(); };
            minLonBox.TextChanged += bboxChange;
            minLatBox.TextChanged += bboxChange;
            maxLonBox.TextChanged += bboxChange;
            maxLatBox.TextChanged += bboxChange;
            bboxGroup.Controls.AddRange(new Control[] { minLonBox, minLatBox, maxLonBox, maxLatBox });

            useCacheCheck = new CheckBox { Text = "启用本地切片缓存（同区域重复分析免重复下载，节省 COS 下行流量）", Left = 20, Top = 266, Width = 540, Checked = true };
            scaleHintLabel = new Label
            {
                Left = 20, Top = 298, Width = 800, Height = 58,
                ForeColor = Color.DarkGreen,
                Text = "自动尺度路由：区县与普通市默认 100 m，全国/省或外接面积 > 15 万 km² 自动切 1 km；输出中国 Albers 等面积投影 float32 物理值与空心边框 .shp。"
            };

            page.Controls.AddRange(new Control[] { radioAdmin, radioBbox, adminGroup, bboxGroup, useCacheCheck, scaleHintLabel });
            UpdateAoiModeState();
            return page;
        }

        private TabPage BuildStage2Tab()
        {
            TabPage page = new TabPage("板块二：五因子重分类（1–5级）");
            page.BackColor = Color.White;

            page.Controls.Add(new Label { Text = "评价预设：", Left = 20, Top = 18, Width = 72 });
            presetCombo = new ComboBox { Left = 96, Top = 14, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            presetCombo.Items.AddRange(new object[] { "生境保护预设（连续因子全正向）", "水土保持预设（NDVI 负向）" });
            presetCombo.SelectedIndex = 0;
            presetCombo.SelectedIndexChanged += delegate
            {
                if (ndviDirCombo != null)
                {
                    ndviDirCombo.SelectedIndex = presetCombo.SelectedIndex == 1 ? 1 : 0;
                }
            };

            page.Controls.Add(new Label { Text = "DEM 方向：", Left = 345, Top = 18, Width = 72 });
            demDirCombo = CreateDirCombo(418, 14);
            page.Controls.Add(new Label { Text = "坡度方向：", Left = 515, Top = 18, Width = 72 });
            slopeDirCombo = CreateDirCombo(588, 14);
            page.Controls.Add(new Label { Text = "NDVI 方向：", Left = 680, Top = 18, Width = 75 });
            ndviDirCombo = CreateDirCombo(756, 14);

            page.Controls.Add(new Label
            {
                Text = "连续因子（DEM/坡度/NDVI）采用动态自然断点法划分 1–5 级；下表可按需微调土地利用与气候类型的 1–5 级映射：",
                Left = 20, Top = 48, Width = 680, ForeColor = Color.DimGray
            });
            Button resetTablesBtn = new Button { Text = "恢复默认映射", Left = 716, Top = 43, Width = 108, Height = 25 };
            resetTablesBtn.Click += delegate { BindRuleTablesToGrids(); };

            page.Controls.Add(new Label { Text = "土地利用（ESA WorldCover 11 类 -> 1–5 级）", Left = 20, Top = 74, Width = 380 });
            landcoverGrid = CreateMappingGrid(20, 96, 390, 260);
            page.Controls.Add(new Label { Text = "气候类型（Köppen–Geiger 30 类 -> 1–5 级）", Left = 430, Top = 74, Width = 390 });
            climateGrid = CreateMappingGrid(430, 96, 394, 260);

            page.Controls.AddRange(new Control[] {
                presetCombo, demDirCombo, slopeDirCombo, ndviDirCombo, resetTablesBtn, landcoverGrid, climateGrid
            });
            return page;
        }

        private TabPage BuildStage3Tab()
        {
            TabPage page = new TabPage("板块三：生态敏感性评价与成图");
            page.BackColor = Color.White;

            radioAhp = new RadioButton { Text = "AHP 5×5 判断矩阵（含 CR < 0.10 检验）", Left = 20, Top = 14, Width = 285, Checked = true };
            radioCustomWeight = new RadioButton { Text = "用户自定义权重", Left = 320, Top = 14, Width = 140 };
            page.Controls.Add(new Label { Text = "最终分级：", Left = 540, Top = 16, Width = 72 });
            finalMethodCombo = new ComboBox { Left = 614, Top = 12, Width = 210, DropDownStyle = ComboBoxStyle.DropDownList };
            finalMethodCombo.Items.AddRange(new object[] { "自然断点法（推荐）", "等间距分级（1.8/2.6/3.4/4.2）" });
            finalMethodCombo.SelectedIndex = 0;

            EventHandler modeToggle = delegate { UpdateWeightModeState(); };
            radioAhp.CheckedChanged += modeToggle;
            radioCustomWeight.CheckedChanged += modeToggle;

            // AHP 5x5 grid
            ahpGrid = new DataGridView
            {
                Left = 20, Top = 44, Width = 470, Height = 165,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersWidth = 92, ColumnHeadersHeight = 26,
                SelectionMode = DataGridViewSelectionMode.CellSelect
            };
            for (int i = 0; i < 5; i++)
            {
                ahpGrid.Columns.Add("c" + i, FactorTitles[i]);
                ahpGrid.Columns[i].Width = 72;
                ahpGrid.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
            }
            for (int r = 0; r < 5; r++)
            {
                int rowIdx = ahpGrid.Rows.Add();
                ahpGrid.Rows[rowIdx].HeaderCell.Value = FactorTitles[r];
                for (int c = 0; c < 5; c++)
                {
                    ahpGrid.Rows[rowIdx].Cells[c].Value = DefaultAhp[r, c].ToString("0.####", CultureInfo.InvariantCulture);
                    if (r == c)
                    {
                        ahpGrid.Rows[rowIdx].Cells[c].ReadOnly = true;
                        ahpGrid.Rows[rowIdx].Cells[c].Style.BackColor = Color.WhiteSmoke;
                    }
                }
            }
            ahpGrid.CellEndEdit += AhpGrid_CellEndEdit;

            Button calcAhpBtn = new Button { Text = "校验 AHP 权重与 CR", Left = 20, Top = 215, Width = 148, Height = 27 };
            calcAhpBtn.Click += delegate { CheckAhpNow(); };
            ahpSummaryLabel = new Label { Left = 176, Top = 219, Width = 315, Height = 22, ForeColor = Color.DarkGreen, Text = "默认预设矩阵（可按研究区自定义调整）" };

            // Custom weights panel
            GroupBox customBox = new GroupBox { Text = "自定义权重（非负，自动或一键归一化）", Left = 505, Top = 42, Width = 320, Height = 200 };
            double[] initW = { 0.12, 0.24, 0.28, 0.22, 0.14 };
            for (int i = 0; i < 5; i++)
            {
                int y = 26 + i * 28;
                customBox.Controls.Add(new Label { Text = FactorTitles[i] + "：", Left = 14, Top = y + 3, Width = 100 });
                NumericUpDown num = new NumericUpDown
                {
                    Left = 118, Top = y, Width = 90, DecimalPlaces = 4,
                    Increment = 0.05M, Minimum = 0M, Maximum = 10M, Value = (decimal)initW[i]
                };
                num.ValueChanged += delegate { UpdateCustomWeightSum(); };
                customWeightInputs[i] = num;
                customBox.Controls.Add(num);
            }
            Button normBtn = new Button { Text = "一键归一化", Left = 218, Top = 26, Width = 90, Height = 28 };
            normBtn.Click += delegate { NormalizeCustomWeights(); };
            weightSumLabel = new Label { Left = 14, Top = 170, Width = 295, ForeColor = Color.DarkGreen, Text = "权重总和：1.0000" };
            customBox.Controls.AddRange(new Control[] { normBtn, weightSumLabel });

            // Result stats grid
            statsGrid = new DataGridView
            {
                Left = 20, Top = 250, Width = 805, Height = 112,
                ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            statsGrid.Columns.Add("group", "指标分组");
            statsGrid.Columns.Add("label", "项目");
            statsGrid.Columns.Add("value", "数值 / 占比");
            statsGrid.Columns.Add("unit", "单位");

            page.Controls.AddRange(new Control[] {
                radioAhp, radioCustomWeight, finalMethodCombo,
                ahpGrid, calcAhpBtn, ahpSummaryLabel, customBox, statsGrid
            });
            UpdateWeightModeState();
            return page;
        }

        private static ComboBox CreateDirCombo(int x, int y)
        {
            ComboBox cb = new ComboBox { Left = x, Top = y, Width = 82, DropDownStyle = ComboBoxStyle.DropDownList };
            cb.Items.AddRange(new object[] { "正向", "负向" });
            cb.SelectedIndex = 0;
            return cb;
        }

        private static DataGridView CreateMappingGrid(int x, int y, int w, int h)
        {
            DataGridView grid = new DataGridView
            {
                Left = x, Top = y, Width = w, Height = h,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            grid.Columns.Add("code", "编码");
            grid.Columns[0].ReadOnly = true;
            grid.Columns[0].FillWeight = 28;
            grid.Columns.Add("grade", "敏感等级(1-5)");
            grid.Columns[1].FillWeight = 72;
            return grid;
        }

        private void LoadAdminTree()
        {
            string treePath = settings.EngineResource("assets", "china_admin_tree.json");
            if (!File.Exists(treePath))
            {
                AppendLog("[WARN] 未找到行政区划树: " + treePath);
                return;
            }
            Dictionary<string, object> rootObj = WorkflowJson.ReadObject(treePath);
            countryRoot = ParseAdminNode(rootObj, "provinces");

            provinceCombo.Items.Clear();
            provinceCombo.Items.Add(new AdminNode { Code = "100000", Name = "全国（整国 1km）", Level = "country", Bounds = countryRoot.Bounds, Pacs = new int[0] });
            foreach (AdminNode prov in countryRoot.Children)
            {
                provinceCombo.Items.Add(prov);
            }
            SelectLudingPreset();
        }

        private static AdminNode ParseAdminNode(IDictionary<string, object> data, string childKey)
        {
            AdminNode node = new AdminNode
            {
                Code = WorkflowJson.Text(data, "code"),
                Name = WorkflowJson.Text(data, "name"),
                Level = WorkflowJson.Text(data, "level")
            };
            List<double> b = new List<double>();
            foreach (object v in WorkflowJson.Items(data, "bounds"))
            {
                b.Add(Convert.ToDouble(v, CultureInfo.InvariantCulture));
            }
            node.Bounds = b.ToArray();
            List<int> p = new List<int>();
            foreach (object v in WorkflowJson.Items(data, "pacs"))
            {
                p.Add(Convert.ToInt32(v, CultureInfo.InvariantCulture));
            }
            node.Pacs = p.ToArray();

            string nextChildKey = childKey == "provinces" ? "cities" : childKey == "cities" ? "counties" : null;
            if (childKey != null && data.ContainsKey(childKey))
            {
                foreach (object item in WorkflowJson.Items(data, childKey))
                {
                    node.Children.Add(ParseAdminNode(WorkflowJson.AsObject(item), nextChildKey));
                }
            }
            return node;
        }

        private void OnProvinceChanged()
        {
            cityCombo.Items.Clear();
            countyCombo.Items.Clear();
            AdminNode prov = provinceCombo.SelectedItem as AdminNode;
            if (prov == null || prov.Level == "country")
            {
                UpdateScaleHint();
                return;
            }
            cityCombo.Items.Add(new AdminNode { Code = prov.Code, Name = "（整省）" + prov.Name, Level = "province", Bounds = prov.Bounds, Pacs = prov.Pacs });
            foreach (AdminNode city in prov.Children)
            {
                cityCombo.Items.Add(city);
            }
            cityCombo.SelectedIndex = 0;
        }

        private void OnCityChanged()
        {
            countyCombo.Items.Clear();
            AdminNode city = cityCombo.SelectedItem as AdminNode;
            if (city == null || city.Level == "province")
            {
                UpdateScaleHint();
                return;
            }
            countyCombo.Items.Add(new AdminNode { Code = city.Code, Name = "（整市/州）" + city.Name, Level = "city", Bounds = city.Bounds, Pacs = city.Pacs });
            foreach (AdminNode county in city.Children)
            {
                countyCombo.Items.Add(county);
            }
            countyCombo.SelectedIndex = 0;
        }

        private void SelectLudingPreset()
        {
            for (int i = 0; i < provinceCombo.Items.Count; i++)
            {
                AdminNode prov = provinceCombo.Items[i] as AdminNode;
                if (prov != null && prov.Name.Contains("四川"))
                {
                    provinceCombo.SelectedIndex = i;
                    for (int j = 0; j < cityCombo.Items.Count; j++)
                    {
                        AdminNode city = cityCombo.Items[j] as AdminNode;
                        if (city != null && city.Name.Contains("甘孜"))
                        {
                            cityCombo.SelectedIndex = j;
                            for (int k = 0; k < countyCombo.Items.Count; k++)
                            {
                                AdminNode county = countyCombo.Items[k] as AdminNode;
                                if (county != null && county.Name.Contains("泸定"))
                                {
                                    countyCombo.SelectedIndex = k;
                                    return;
                                }
                            }
                        }
                    }
                }
            }
            if (provinceCombo.Items.Count > 0) provinceCombo.SelectedIndex = 0;
        }

        private AdminNode CurrentSelectedAdmin()
        {
            AdminNode county = countyCombo.SelectedItem as AdminNode;
            if (county != null) return county;
            AdminNode city = cityCombo.SelectedItem as AdminNode;
            if (city != null) return city;
            return provinceCombo.SelectedItem as AdminNode;
        }

        private void UpdateAoiModeState()
        {
            bool useAdmin = radioAdmin.Checked;
            provinceCombo.Enabled = useAdmin;
            cityCombo.Enabled = useAdmin;
            countyCombo.Enabled = useAdmin;
            minLonBox.Enabled = !useAdmin;
            minLatBox.Enabled = !useAdmin;
            maxLonBox.Enabled = !useAdmin;
            maxLatBox.Enabled = !useAdmin;
            UpdateScaleHint();
        }

        private void UpdateScaleHint()
        {
            if (radioAdmin.Checked)
            {
                AdminNode node = CurrentSelectedAdmin();
                if (node == null) return;
                bool large = node.Level == "country" || node.Level == "province" || EstimateBoundsAreaKm2(node.Bounds) > 150000.0;
                scaleHintLabel.Text = "已选行政区：" + node.Name + "（级别：" + node.Level + "）｜预计尺度："
                    + (large ? "1km（超大区域防 OOM 自动切换）" : "100m 精细尺度")
                    + "｜统一重投影为中国 Albers 等面积并叠加研究区空心红框。";
            }
            else
            {
                double[] b = TryReadBbox();
                bool large = b != null && EstimateBoundsAreaKm2(b) > 150000.0;
                scaleHintLabel.Text = b == null
                    ? "请输入合法的经纬度范围 [minLon < maxLon, minLat < maxLat]。"
                    : "已选 BBOX 范围｜预计尺度：" + (large ? "1km" : "100m") + "｜统一重投影为中国 Albers 等面积。";
            }
        }

        private static double EstimateBoundsAreaKm2(double[] b)
        {
            if (b == null || b.Length != 4) return 0;
            double midLat = (b[1] + b[3]) * 0.5 * Math.PI / 180.0;
            double wKm = Math.Abs(b[2] - b[0]) * 111.32 * Math.Cos(midLat);
            double hKm = Math.Abs(b[3] - b[1]) * 110.57;
            return wKm * hKm;
        }

        private double[] TryReadBbox()
        {
            double x0, y0, x1, y1;
            if (Double.TryParse(minLonBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out x0)
                && Double.TryParse(minLatBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out y0)
                && Double.TryParse(maxLonBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out x1)
                && Double.TryParse(maxLatBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out y1)
                && x0 < x1 && y0 < y1)
            {
                return new[] { x0, y0, x1, y1 };
            }
            return null;
        }

        private void LoadDefaultRuleTables()
        {
            string rulesPath = settings.EngineResource("configs", "china_eco_default_rules.json");
            if (!File.Exists(rulesPath)) return;
            Dictionary<string, object> doc = WorkflowJson.ReadObject(rulesPath);
            Dictionary<string, object> factors = WorkflowJson.AsObject(doc["factors"]);
            defaultLandcoverMap = ReadIntMap(WorkflowJson.AsObject(WorkflowJson.AsObject(factors["landcover"])["mapping"]));
            defaultClimateMap = ReadIntMap(WorkflowJson.AsObject(WorkflowJson.AsObject(factors["climate"])["mapping"]));
            BindRuleTablesToGrids();
        }

        private static Dictionary<string, int> ReadIntMap(IDictionary<string, object> raw)
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> kv in raw)
            {
                map[kv.Key] = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture);
            }
            return map;
        }

        private void BindRuleTablesToGrids()
        {
            FillMappingGrid(landcoverGrid, defaultLandcoverMap);
            FillMappingGrid(climateGrid, defaultClimateMap);
        }

        private static void FillMappingGrid(DataGridView grid, Dictionary<string, int> map)
        {
            grid.Rows.Clear();
            List<string> keys = new List<string>(map.Keys);
            keys.Sort(delegate(string a, string b) { return Int32.Parse(a).CompareTo(Int32.Parse(b)); });
            foreach (string key in keys)
            {
                grid.Rows.Add(key, map[key].ToString(CultureInfo.InvariantCulture));
            }
        }

        private static Dictionary<string, object> ReadGridMapping(DataGridView grid)
        {
            Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (DataGridViewRow row in grid.Rows)
            {
                string code = Convert.ToString(row.Cells[0].Value);
                int grade = Convert.ToInt32(row.Cells[1].Value, CultureInfo.InvariantCulture);
                if (grade < 1 || grade > 5) throw new InvalidDataException("分类等级必须在 1–5 之间: 编码 " + code);
                map[code] = grade;
            }
            return map;
        }

        private void AhpGrid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (updatingAhp || e.RowIndex == e.ColumnIndex || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            double v;
            if (!Double.TryParse(Convert.ToString(ahpGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value),
                NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v <= 0)
            {
                ahpGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value = "1";
                v = 1.0;
            }
            updatingAhp = true;
            try
            {
                ahpGrid.Rows[e.ColumnIndex].Cells[e.RowIndex].Value = (1.0 / v).ToString("0.####", CultureInfo.InvariantCulture);
            }
            finally
            {
                updatingAhp = false;
            }
        }

        private List<object> ReadAhpMatrix()
        {
            List<object> rows = new List<object>();
            for (int r = 0; r < 5; r++)
            {
                List<object> cols = new List<object>();
                for (int c = 0; c < 5; c++)
                {
                    cols.Add(Double.Parse(Convert.ToString(ahpGrid.Rows[r].Cells[c].Value), CultureInfo.InvariantCulture));
                }
                rows.Add(cols);
            }
            return rows;
        }

        private void CheckAhpNow()
        {
            try
            {
                string temp = Path.Combine(Path.GetTempPath(), "geoauto_china_ahp_" + Guid.NewGuid().ToString("N") + ".json");
                WorkflowJson.SerializeJobJson(new Dictionary<string, object> {
                    { "mode", "china" },
                    { "matrix", ReadAhpMatrix() }
                }, temp);
                try
                {
                    PythonWorkflowRunner runner = new PythonWorkflowRunner(settings);
                    AhpResult res = runner.ComputeAhp(temp, null);
                    ahpSummaryLabel.ForeColor = res.Consistent ? Color.DarkGreen : Color.Firebrick;
                    ahpSummaryLabel.Text = String.Format(CultureInfo.InvariantCulture,
                        "λmax={0:0.0000}  CI={1:0.0000}  CR={2:0.0000}（{3}）",
                        res.LambdaMax, res.Ci, res.Cr, res.Consistent ? "通过" : "不通过");
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "AHP 校验失败：" + error.Message, "AHP 检验");
            }
        }

        private void UpdateWeightModeState()
        {
            ahpGrid.Enabled = radioAhp.Checked;
            for (int i = 0; i < 5; i++)
            {
                customWeightInputs[i].Enabled = radioCustomWeight.Checked;
            }
        }

        private void UpdateCustomWeightSum()
        {
            double sum = 0;
            for (int i = 0; i < 5; i++) sum += (double)customWeightInputs[i].Value;
            weightSumLabel.Text = "权重总和：" + sum.ToString("0.0000", CultureInfo.InvariantCulture);
            weightSumLabel.ForeColor = Math.Abs(sum - 1.0) < 0.001 ? Color.DarkGreen : Color.DarkOrange;
        }

        private void NormalizeCustomWeights()
        {
            double sum = 0;
            for (int i = 0; i < 5; i++) sum += (double)customWeightInputs[i].Value;
            if (sum <= 0) return;
            for (int i = 0; i < 5; i++)
            {
                customWeightInputs[i].Value = Math.Round((decimal)((double)customWeightInputs[i].Value / sum), 4);
            }
            UpdateCustomWeightSum();
        }

        private void OpenDataSourceSettings()
        {
            using (DataSourceSettingsDialog dialog = new DataSourceSettingsDialog(settings, settingsPath))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    RefreshSourceSummary();
                }
            }
        }

        private void RefreshSourceSummary()
        {
            string mode = settings.DataSourceMode ?? "auto";
            string target = mode == "local" ? settings.LocalBundleDir
                : mode == "public_url" ? settings.CosPublicBaseUrl
                : mode == "remote_cog" ? settings.RemoteManifestUrl
                : mode == "cos" ? "私有 COS" : "智能优先 / 离线回退";
            sourceSummaryLabel.Text = settings.EngineSourceLabel + "  |  " + mode + "  |  " + (target ?? "").Split('?')[0];
        }

        private void ResetRunDir()
        {
            currentRunDir = null;
            runDirLabel.Text = "当前运行目录：（下次执行将新建目录）";
        }

        private Dictionary<string, object> BuildJobPayload(string pipeline, string runDir)
        {
            Dictionary<string, object> job = new Dictionary<string, object>
            {
                { "pipeline", pipeline },
                { "run_dir", runDir },
                { "source_mode", settings.DataSourceMode ?? "auto" },
                { "local_bundle_dir", settings.LocalBundleDir ?? "" },
                { "remote_manifest_url", settings.RemoteManifestUrl ?? "" },
                { "cos_public_base_url", settings.CosPublicBaseUrl ?? "" },
                { "cos_cred_file", settings.CosCredFile ?? "" },
                { "cos_prefix", settings.CosPrefix ?? "" },
                { "cache_dir", settings.CacheDir ?? "" },
                { "use_cache", useCacheCheck.Checked },
                { "fallback_to_pilot", true }
            };

            if (pipeline == "china-extract" || pipeline == "china-all")
            {
                if (radioAdmin.Checked)
                {
                    AdminNode node = CurrentSelectedAdmin();
                    if (node == null) throw new InvalidOperationException("请先选择一个中国行政区划。");
                    List<object> pacList = new List<object>();
                    if (node.Pacs != null)
                    {
                        foreach (int p in node.Pacs) pacList.Add(p);
                    }
                    job["aoi"] = new Dictionary<string, object>
                    {
                        { "mode", "admin" }, { "level", node.Level }, { "code", node.Code },
                        { "name", node.Name }, { "pacs", pacList }
                    };
                }
                else
                {
                    double[] b = TryReadBbox();
                    if (b == null) throw new InvalidOperationException("经纬度 BBOX 输入无效。");
                    job["aoi"] = new Dictionary<string, object>
                    {
                        { "mode", "bbox" }, { "bbox", new List<object> { b[0], b[1], b[2], b[3] } }
                    };
                }
            }

            if (pipeline == "china-reclass" || pipeline == "china-all")
            {
                job["preset"] = presetCombo.SelectedIndex == 1 ? "soil_water_conservation" : "habitat_conservation";
                job["directions"] = new Dictionary<string, object>
                {
                    { "dem", demDirCombo.SelectedIndex == 1 ? "negative" : "positive" },
                    { "slope", slopeDirCombo.SelectedIndex == 1 ? "negative" : "positive" },
                    { "ndvi", ndviDirCombo.SelectedIndex == 1 ? "negative" : "positive" }
                };
                job["landcover_mapping"] = ReadGridMapping(landcoverGrid);
                job["climate_mapping"] = ReadGridMapping(climateGrid);
            }

            if (pipeline == "china-evaluate" || pipeline == "china-all")
            {
                job["final_method"] = finalMethodCombo.SelectedIndex == 1 ? "equal_interval" : "natural_breaks";
                if (radioAhp.Checked)
                {
                    job["weight_mode"] = "ahp";
                    job["ahp_matrix"] = ReadAhpMatrix();
                }
                else
                {
                    Dictionary<string, object> w = new Dictionary<string, object>();
                    for (int i = 0; i < 5; i++) w[FactorKeys[i]] = (double)customWeightInputs[i].Value;
                    job["weight_mode"] = "custom";
                    job["weights"] = w;
                    job["normalize_weights"] = true;
                }
            }
            return job;
        }

        /// <summary>
        /// 按当前选项卡阶段或“三步联跑”模式序列化 job_*.json，在后台线程通过 PythonWorkflowRunner 调起引擎。
        /// </summary>
        private void ExecuteSelectedStage(bool runAll)
        {
            if (isRunning) return;
            string pipeline = runAll ? "china-all"
                : tabs.SelectedIndex == 0 ? "china-extract"
                : tabs.SelectedIndex == 1 ? "china-reclass"
                : "china-evaluate";

            string runDir = currentRunDir;
            if (String.IsNullOrEmpty(runDir) || pipeline == "china-extract" || pipeline == "china-all")
            {
                runDir = Path.Combine(settings.OutputRootDir, pipeline + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));
            }

            Dictionary<string, object> payload;
            try
            {
                payload = BuildJobPayload(pipeline, runDir);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "参数检查", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string jobPath = Path.Combine(runDir, "job_" + pipeline + ".json");
            WorkflowJson.SerializeJobJson(payload, jobPath);

            isRunning = true;
            SetBusy(true);
            logBox.Clear();
            AppendLog("启动流水线: " + pipeline + " -> " + runDir);

            Thread worker = new Thread(delegate()
            {
                PythonWorkflowRunner runner = new PythonWorkflowRunner(settings);
                activeRunner = runner;
                WorkflowExecutionOutcome outcome = runner.RunWorkflow(jobPath, null, delegate(string line)
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((Action)delegate { AppendLog(line); });
                    }
                });
                activeRunner = null;
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)delegate { OnExecutionFinished(pipeline, runDir, outcome); });
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        /// <summary>
        /// 引擎返回 UI 线程后更新运行目录缓存、填充统计指标表并回调 RasterAutoLoader 加载核心交付图层。
        /// </summary>
        private void OnExecutionFinished(string pipeline, string runDir, WorkflowExecutionOutcome outcome)
        {
            isRunning = false;
            SetBusy(false);
            if (outcome.Status == WorkflowExitStatus.Success || outcome.Status == WorkflowExitStatus.PartialSuccess)
            {
                currentRunDir = runDir;
                runDirLabel.Text = "当前运行目录：" + currentRunDir + "（改权重可直接重跑板块三，零重复拉取）";
            }
            AppendLog("结束状态: " + outcome.Status + " | " + outcome.Summary);

            if (outcome.Result != null)
            {
                PopulateStatsGrid(outcome.Result.Metrics);
                lastStatsCsv = outcome.Result.StatsCsv;
                exportCsvBtn.Enabled = !String.IsNullOrEmpty(lastStatsCsv) && File.Exists(lastStatsCsv);
                if (loadLayersCallback != null && outcome.Result.Layers.Count > 0)
                {
                    // Load core top deliverables (boundary + primary outputs) to avoid cluttering TOC
                    List<WorkflowLayerOutput> toLoad = SelectCoreLayersForPipeline(pipeline, outcome.Result.Layers);
                    RasterLoadResult loaded = loadLayersCallback(toLoad, false);
                    foreach (string w in loaded.Warnings) AppendLog("[加载警告] " + w);
                }
                foreach (string w in outcome.Result.Warnings) AppendLog("[警告] " + w);
            }
            else if (outcome.Status != WorkflowExitStatus.Canceled)
            {
                MessageBox.Show(this, outcome.Summary, "执行失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static List<WorkflowLayerOutput> SelectCoreLayersForPipeline(string pipeline, IList<WorkflowLayerOutput> all)
        {
            if (pipeline == "china-evaluate" || pipeline == "china-all")
            {
                List<WorkflowLayerOutput> core = new List<WorkflowLayerOutput>();
                foreach (WorkflowLayerOutput item in all)
                {
                    if (item.Role == "study_area_boundary" || item.Role == "sensitivity_class" || item.Role == "sensitivity_score")
                    {
                        core.Add(item);
                    }
                }
                if (core.Count > 0) return core;
            }
            return new List<WorkflowLayerOutput>(all);
        }

        private void PopulateStatsGrid(IList<WorkflowMetricItem> metrics)
        {
            statsGrid.Rows.Clear();
            foreach (WorkflowMetricItem item in metrics)
            {
                statsGrid.Rows.Add(item.Group, item.Label, item.ValueText, item.Unit);
            }
        }

        private void ExportStatsCsv()
        {
            if (String.IsNullOrEmpty(lastStatsCsv) || !File.Exists(lastStatsCsv)) return;
            using (SaveFileDialog dlg = new SaveFileDialog { Filter = "CSV 统计表 (*.csv)|*.csv", FileName = "china_eco_stats.csv" })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    File.Copy(lastStatsCsv, dlg.FileName, true);
                    MessageBox.Show(this, "统计表已导出至：\n" + dlg.FileName, "导出完成");
                }
            }
        }

        private void SetBusy(bool busy)
        {
            runStageBtn.Enabled = !busy;
            runAllBtn.Enabled = !busy;
            cancelBtn.Enabled = busy;
        }

        private void AppendLog(string line)
        {
            logBox.AppendText(line + Environment.NewLine);
        }

        /// <summary>Headless smoke check for CLI verification (--self-test-china).</summary>
        public static void RunHeadlessSelfTest(WorkflowRuntimeSettings runtimeSettings)
        {
            using (ChinaEcoWorkbenchForm form = new ChinaEcoWorkbenchForm(runtimeSettings, null, null, null))
            {
                if (form.provinceCombo.Items.Count < 30)
                {
                    throw new InvalidOperationException("Admin tree failed to load 34 provinces.");
                }
                Dictionary<string, object> job = form.BuildJobPayload("china-all", Path.Combine(runtimeSettings.OutputRootDir, "self_test_china"));
                if (!job.ContainsKey("cos_public_base_url") || !job.ContainsKey("aoi") || !job.ContainsKey("landcover_mapping") || !job.ContainsKey("ahp_matrix"))
                {
                    throw new InvalidOperationException("China workbench payload missing required sections.");
                }
            }
        }
    }
}
