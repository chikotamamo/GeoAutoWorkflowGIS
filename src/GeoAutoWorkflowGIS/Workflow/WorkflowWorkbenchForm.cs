/* ============================================================================
 * 文件名：Workflow\WorkflowWorkbenchForm.cs
 * 【所属模块与职责】手动批处理“自动化处理工作台”窗体（界面构建与交互部分，业务逻辑见同目录 .Jobs.cs），
 *   涵盖三条流水线选项卡：遥感批量预处理与 NDVI、地形与地类重分类、生态敏感性五因子评价（传统/对齐/AHP）。
 * 【上游谁调用本文件】由 Form1.OpenWorkflowWorkbench()（菜单“遥感与地形预处理工作台 / 检查 Python 扩展环境”）创建，
 *   亦被 Program.SelfTestWorkbench() 调用进行预设与 AHP 自检。
 * 【本文件向下调用谁】依赖同 Partial 类的 WorkflowWorkbenchForm.Jobs.cs 执行任务构建、后台调度与结果呈现；
 *   通过 WorkflowRuntimeSettings 与 PythonWorkflowRunner 调起 engine\workflow_cli.py。
 * 【核心运行流程】1.构建顶部环境栏、三大流水线输入页与底部日志/指标/图层页 → 2.支持编辑 5×5 AHP 互反判断矩阵并防抖校验
 *   → 3.按钮点击事件交由 WorkflowWorkbenchForm.Jobs.cs 序列化 job.json 并后台执行 → 4.完成后自动回载勾选图层。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GeoAutoWorkflowGIS.Workflow
{
    /// <summary>
    /// 手动批处理工作台主窗体（partial：本文件负责 UI 布局、AHP 矩阵互反联动与输入校验控件）。
    /// </summary>
    public sealed partial class WorkflowWorkbenchForm : Form
    {
        private static readonly string[] Pipelines = { "rs-preprocess", "terrain-reclass", "eco-evaluate" };
        private static readonly string[] Factors = { "dem", "slope", "population_density", "ndvi", "landcover" };
        private static readonly string[] FactorLabels = { "DEM", "坡度", "人口密度", "NDVI", "土地利用" };
        private readonly WorkflowRuntimeSettings settings;
        private readonly string settingsFile;
        private readonly Func<IList<WorkflowLayerOutput>, bool, RasterLoadResult> loadLayers;
        private readonly Action exportBmp;
        private readonly TabControl pipelines = new TabControl(), results = new TabControl();
        private readonly TextBox python = Box(270), proj = Box(270), output = Box(330);
        private readonly ComboBox preset = Choice("遥感预处理", "地形重分类", "生态评价");
        private readonly Label status = LabelFor("就绪"), environment = LabelFor("环境待检查");
        private readonly ProgressBar progress = new ProgressBar { Width = 105, Height = 16 };
        private readonly ListBox inputs = new ListBox { Width = 490, Height = 66, HorizontalScrollbar = true };
        private readonly CheckBox recursive = Check("递归扫描子目录", false), ndvi = Check("自动计算 NDVI 与统计", true),
            skip = Check("跳过已有输出（增量 manifest）", false), gee = Check("启用 GEE 云端导出", false);
        private readonly AoiEditor rsAoi = new AoiEditor(), ecoAoi = new AoiEditor();
        private readonly ComboBox crs = Choice("AUTO_UTM", "EPSG:32649", "EPSG:32650", "EPSG:32652", "EPSG:4508"),
            mask = Choice("auto", "landsat", "scl", "none"), scale = Choice("auto", "landsat", "s2", "none");
        private readonly NumericUpDown res = Number(10, 5000, 300);
        private readonly TextBox rsProject = Box(165), ecoProject = Box(175);
        private readonly DateTimePicker rsStart = Date(2025, 6, 1), rsEnd = Date(2025, 9, 1),
            ecoStart = Date(2025, 6, 1), ecoEnd = Date(2025, 9, 1);
        private readonly TextBox dem = Box(560), cover = Box(560), table = Box(560), processed = Box(440);
        private readonly ComboBox elevationMethod = Choice("equal_interval", "natural_breaks");
        private readonly CheckBox minEnabled = Check("启用最低有效高程阈值", true);
        private readonly NumericUpDown minimum = Number(-12000, 10000, 0);
        private readonly ComboBox action = Choice("evaluate", "validate", "probe", "fetch", "align"),
            evaluation = Choice("auto", "custom", "data_only"), finalMethod = Choice("natural_breaks", "equal_interval");
        private readonly CheckBox strict = Check("严格 NoData", true), useMatrix = Check("运行时使用上方 AHP 矩阵", true);
        private readonly NumericUpDown ecoResolution = Number(100, 100, 100), year = Number(2015, 2030, 2020);
        private readonly DataGridView matrix = Grid(), metrics = Grid(), layers = Grid();
        private readonly Label ahpInfo = LabelFor("尚未计算"), consistency = LabelFor("");
        private readonly TextBox log = new TextBox { Multiline = true, ReadOnly = true, WordWrap = false,
            ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, Font = new Font("Consolas", 9F) };
        private readonly CheckBox autoLoad = Check("完成后自动加载结果图层到地图", true),
            clearMap = Check("加载前清空当前图层", false);
        private readonly Timer debounce = new Timer { Interval = 650 }, cancelTimer = new Timer { Interval = 150 };
        private readonly List<Control> busyControls = new List<Control>();
        private Button cancelButton;
        private bool editing, closing;
        private PythonWorkflowRunner active;
        private WorkflowRunResult lastResult;
        private string lastRunDir;

        public WorkflowWorkbenchForm(WorkflowRuntimeSettings settings, string settingsFilePath,
            Func<IList<WorkflowLayerOutput>, bool, RasterLoadResult> loadLayersCallback, Action exportBmpCallback)
        {
            this.settings = settings;
            settingsFile = settingsFilePath;
            loadLayers = loadLayersCallback;
            exportBmp = exportBmpCallback;
            Text = "自动化处理工作台";
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(1060, 740);
            MinimumSize = new Size(920, 640);
            StartPosition = FormStartPosition.CenterParent;
            python.Text = settings.PythonExePath;
            proj.Text = settings.ProjLibDir;
            output.Text = settings.OutputRootDir;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1,
                RowCount = 5, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (RowStyle style in new[] { new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 65),
                new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 35) })
                layout.RowStyles.Add(style);
            Controls.Add(layout);
            FlowLayoutPanel top = Stack();
            top.Dock = DockStyle.Fill;
            top.Controls.Add(Row(LabelFor("Python 解释器"), python, Browse(python, false), LabelFor("PROJ_LIB 目录"), proj, Browse(proj, true)));
            top.Controls.Add(Row(LabelFor("输出根目录"), output, Browse(output, true), ButtonFor("保存配置", SaveSettings),
                ButtonFor("检查环境", delegate { CheckEnvironment(false); }), environment));
            top.Controls.Add(Row(LabelFor("离线示例"), preset, ButtonFor("载入示例", delegate { LoadPreset(preset.SelectedIndex); })));
            layout.Controls.Add(top, 0, 0);
            busyControls.Add(top);
            pipelines.Dock = DockStyle.Fill;
            layout.Controls.Add(pipelines, 0, 1);
            busyControls.Add(pipelines);
            BuildRemoteTab();
            BuildTerrainTab();
            BuildEcoTab();
            FlowLayoutPanel actions = Row();
            actions.Dock = DockStyle.Fill;
            actions.WrapContents = true;
            Button start = ButtonFor("开始自动化处理", StartWorkflow);
            busyControls.Add(start);
            cancelButton = ButtonFor("取消运行", CancelActive);
            cancelButton.Enabled = false;
            actions.Controls.AddRange(new Control[] { start, cancelButton, autoLoad, clearMap,
                ButtonFor("加载勾选图层到地图", LoadSelected), ButtonFor("导出统计 CSV", ExportStats),
                ButtonFor("打开输出目录", OpenOutput), ButtonFor("300 dpi 地图输出", delegate { if (exportBmp != null) exportBmp(); }) });
            layout.Controls.Add(actions, 0, 2);
            layout.Controls.Add(Row(progress, status), 0, 3);
            results.Dock = DockStyle.Fill;
            layout.Controls.Add(results, 0, 4);
            AddResultTab("实时执行日志", log);
            AddResultTab("指标与面积统计", metrics);
            AddResultTab("输出图层清单", layers);
            metrics.ReadOnly = true;
            AddColumns(metrics, "分组", "指标/类别", "数值", "单位");
            layers.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "加载", FillWeight = 35 });
            AddColumns(layers, "图层名", "角色", "渲染提示", "NoData", "文件路径");
            for (int i = 1; i < layers.Columns.Count; i++) layers.Columns[i].ReadOnly = true;
            layers.Columns[5].FillWeight = 230;
            debounce.Tick += delegate { debounce.Stop(); if (active == null) Guard(ComputeMatrix); };
            cancelTimer.Tick += delegate { if (active != null) active.Cancel(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (active != null) { e.Cancel = true; closing = true; CancelActive(); }
            };
            Disposed += delegate { debounce.Dispose(); cancelTimer.Dispose(); };
        }

        private void BuildRemoteTab()
        {
            FlowLayoutPanel page = AddPipeline("遥感批量预处理与NDVI");
            page.Controls.Add(Row(inputs, ButtonFor("添加影像...", AddImages), ButtonFor("添加目录...", AddDirectory),
                ButtonFor("清空", delegate { inputs.Items.Clear(); })));
            page.Controls.Add(Row(recursive, ndvi, skip, gee));
            rsAoi.AddTo(page);
            crs.DropDownStyle = ComboBoxStyle.DropDown;
            page.Controls.Add(Row(LabelFor("目标 CRS"), crs, LabelFor("分辨率(m)"), res,
                LabelFor("云掩膜模式"), mask, LabelFor("反射率缩放"), scale));
            FlowLayoutPanel cloud = Row(LabelFor("GEE 项目"), rsProject, LabelFor("起止日期"), rsStart, rsEnd);
            cloud.Visible = false;
            gee.CheckedChanged += delegate { cloud.Visible = gee.Checked; };
            page.Controls.Add(cloud);
            page.Controls.Add(Row(ButtonFor("校验目标网格", ValidateGrid)));
        }

        private void BuildTerrainTab()
        {
            FlowLayoutPanel page = AddPipeline("地形与地类重分类");
            page.Controls.Add(Row(LabelFor("DEM 栅格文件"), dem, Browse(dem, false)));
            page.Controls.Add(Row(LabelFor("土地覆盖栅格（可选）"), cover, Browse(cover, false)));
            page.Controls.Add(Row(LabelFor("分类目录表（可选）"), table, Browse(table, false)));
            minimum.DecimalPlaces = 2;
            page.Controls.Add(Row(LabelFor("高程 5 级重分类方法"), elevationMethod, minEnabled, minimum));
            minEnabled.CheckedChanged += delegate { minimum.Enabled = minEnabled.Checked; };
        }

        private void BuildEcoTab()
        {
            FlowLayoutPanel page = AddPipeline("生态敏感性五因子评价");
            page.Controls.Add(Row(LabelFor("执行动作"), action, LabelFor("评价模式"), evaluation,
                LabelFor("最终分级方法"), finalMethod, strict));
            strict.Enabled = false; // The accepted engine always enforces strict NoData.
            Label dirLabel = LabelFor("已对齐五因子目录");
            FlowLayoutPanel inputRow = Row(dirLabel, processed, Browse(processed, true));
            page.Controls.Add(inputRow);
            FlowLayoutPanel options = Stack();
            ecoAoi.AddTo(options);
            options.Controls.Add(Row(LabelFor("分辨率(m)"), ecoResolution, LabelFor("WorldPop 年份"), year,
                LabelFor("日期范围"), ecoStart, ecoEnd));
            options.Controls.Add(Row(LabelFor("GEE 项目"), ecoProject));
            page.Controls.Add(options);
            Action adjust = delegate
            {
                options.Visible = action.Text != "evaluate";
                bool online = action.Text == "probe" || action.Text == "fetch";
                ecoProject.Enabled = online;
                dirLabel.Text = action.Text == "align" ? "待对齐原始因子目录" : "已对齐五因子目录";
                inputRow.Enabled = action.Text == "evaluate" || action.Text == "align";
            };
            action.SelectedIndexChanged += delegate { adjust(); };
            adjust();
            page.Controls.Add(Row(LabelFor("注：默认矩阵为演示参数，正式报告请替换为有文献依据的判断矩阵")));
            matrix.Width = 650;
            matrix.Height = 153;
            matrix.RowHeadersVisible = true;
            matrix.RowHeadersWidth = 90;
            matrix.AllowUserToResizeRows = false;
            AddColumns(matrix, FactorLabels);
            double[] weights = { 0.10, 0.25, 0.15, 0.30, 0.20 };
            for (int row = 0; row < 5; row++)
            {
                matrix.Rows.Add();
                matrix.Rows[row].Height = 24;
                matrix.Rows[row].HeaderCell.Value = FactorLabels[row];
                for (int col = 0; col < 5; col++)
                    matrix[col, row].Value = Math.Round(weights[row] / weights[col], 4);
                matrix[row, row].ReadOnly = true;
                matrix[row, row].Style.BackColor = SystemColors.Control;
            }
            matrix.CellValidating += ValidateMatrixCell;
            matrix.CellValueChanged += UpdateReciprocal;
            page.Controls.Add(matrix);
            page.Controls.Add(Row(ButtonFor("计算 AHP 权重与 CR", ComputeMatrix), useMatrix, consistency));
            page.Controls.Add(Row(ahpInfo));
        }

        private static bool PositiveRatio(object value, out double number)
        {
            string text = Convert.ToString(value, CultureInfo.CurrentCulture);
            return (Double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out number)
                || Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                && number > 0 && !Double.IsInfinity(number) && Math.Round(1.0 / number, 4) > 0
                && !Double.IsInfinity(1.0 / number);
        }

        private void ValidateMatrixCell(object sender, DataGridViewCellValidatingEventArgs e)
        {
            double number;
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && !PositiveRatio(e.FormattedValue, out number))
            {
                e.Cancel = true;
                status.Text = "判断值须为正数，且倒数保留四位小数后须大于零。";
            }
        }

        private void UpdateReciprocal(object sender, DataGridViewCellEventArgs e)
        {
            if (editing || e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex == e.ColumnIndex) return;
            double number;
            if (!PositiveRatio(matrix[e.ColumnIndex, e.RowIndex].Value, out number)) return;
            editing = true;
            try { matrix[e.RowIndex, e.ColumnIndex].Value = Math.Round(1.0 / number, 4); }
            finally { editing = false; }
            consistency.Text = "待校验";
            ahpInfo.Text = "";
            debounce.Stop();
            debounce.Start();
        }

        private static TextBox Box(int width) { return new TextBox { Width = width }; }
        private static Label LabelFor(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(4, 7, 4, 2) };
        }
        private static ComboBox Choice(params string[] values)
        {
            ComboBox combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 122 };
            combo.Items.AddRange(values);
            combo.SelectedIndex = 0;
            return combo;
        }
        private static CheckBox Check(string text, bool value)
        {
            return new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(4, 5, 4, 2) };
        }
        private static NumericUpDown Number(decimal min, decimal max, decimal value)
        {
            return new NumericUpDown { Maximum = max, Minimum = min, Value = value, Width = 80 };
        }
        private static DateTimePicker Date(int y, int m, int d)
        {
            return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd",
                Value = new DateTime(y, m, d), Width = 108 };
        }
        private static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = new Padding(0) };
            row.Controls.AddRange(controls);
            return row;
        }
        private static FlowLayoutPanel Stack()
        {
            FlowLayoutPanel panel = Row();
            panel.FlowDirection = FlowDirection.TopDown;
            return panel;
        }
        private FlowLayoutPanel AddPipeline(string title)
        {
            TabPage tab = new TabPage(title) { AutoScroll = true, Padding = new Padding(6) };
            FlowLayoutPanel panel = Stack();
            tab.Controls.Add(panel);
            pipelines.TabPages.Add(tab);
            return panel;
        }
        private void AddResultTab(string title, Control control)
        {
            TabPage tab = new TabPage(title);
            control.Dock = DockStyle.Fill;
            tab.Controls.Add(control);
            results.TabPages.Add(tab);
        }
        private static DataGridView Grid()
        {
            return new DataGridView { AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window };
        }
        private static void AddColumns(DataGridView grid, params string[] titles)
        {
            foreach (string title in titles)
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, SortMode = DataGridViewColumnSortMode.NotSortable });
        }
        private Button ButtonFor(string title, Action click)
        {
            Button button = new Button { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            button.Click += delegate { Guard(click); };
            return button;
        }
        private void Guard(Action actionToRun)
        {
            try { actionToRun(); }
            catch (Exception error) { status.Text = "操作失败"; AppendLog(error.Message); MessageBox.Show(this, error.Message, "自动化处理"); }
        }
        private static Button Browse(TextBox box, bool folder)
        {
            Button button = new Button { Text = "浏览…", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            button.Click += delegate
            {
                if (folder)
                {
                    using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                        if (dialog.ShowDialog(button.FindForm()) == DialogResult.OK) box.Text = dialog.SelectedPath;
                }
                else
                {
                    using (OpenFileDialog dialog = new OpenFileDialog())
                        if (dialog.ShowDialog(button.FindForm()) == DialogResult.OK) box.Text = dialog.FileName;
                }
            };
            return button;
        }
        private void AddImages()
        {
            using (OpenFileDialog dlg = new OpenFileDialog { Multiselect = true, Filter = "栅格影像|*.tif;*.tiff;*.vrt|所有文件|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    foreach (string path in dlg.FileNames) if (!inputs.Items.Contains(path)) inputs.Items.Add(path);
        }
        private void AddDirectory()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                if (dlg.ShowDialog(this) == DialogResult.OK && !inputs.Items.Contains(dlg.SelectedPath)) inputs.Items.Add(dlg.SelectedPath);
        }

        private sealed class AoiEditor
        {
            private readonly ComboBox mode = Choice("矢量边界文件", "经纬度 BBOX");
            private readonly TextBox path = Box(400), bbox = Box(245), sourceCrs = Box(100);

            public void AddTo(FlowLayoutPanel panel)
            {
                bbox.Text = "109.43, 30.24, 109.52, 30.33";
                sourceCrs.Text = "EPSG:4326";
                FlowLayoutPanel file = Row(path, Browse(path, false));
                FlowLayoutPanel bounds = Row(LabelFor("西、南、东、北"), bbox, LabelFor("BBOX CRS"), sourceCrs);
                bounds.Visible = false;
                mode.SelectedIndexChanged += delegate { file.Visible = mode.SelectedIndex == 0; bounds.Visible = mode.SelectedIndex == 1; };
                panel.Controls.Add(Row(LabelFor("研究区"), mode, file, bounds));
            }
            public void SetFile(string value) { mode.SelectedIndex = 0; path.Text = value; }
            public void SetDefaultBounds() { mode.SelectedIndex = 1; }
            public Dictionary<string, object> Read()
            {
                if (mode.SelectedIndex == 0)
                    return new Dictionary<string, object> { { "mode", "file" }, { "path", Required(path.Text, "研究区文件") } };
                string[] parts = bbox.Text.Replace('，', ',').Split(',');
                if (parts.Length != 4) throw new ArgumentException("BBOX 需要四个以逗号隔开的坐标。");
                double[] values = Array.ConvertAll(parts, delegate(string s) { return Double.Parse(s.Trim(), CultureInfo.InvariantCulture); });
                if (!(values[0] < values[2] && values[1] < values[3])) throw new ArgumentException("BBOX 西、南坐标须小于东、北坐标。");
                return new Dictionary<string, object> { { "mode", "bbox" }, { "bbox", values }, { "crs", Required(sourceCrs.Text, "BBOX CRS") } };
            }
        }
    }
}
