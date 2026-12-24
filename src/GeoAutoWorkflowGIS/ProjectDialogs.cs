/* ============================================================================
 * 文件名：ProjectDialogs.cs
 * 【所属模块与职责】通用业务对话框与表格读写工具集合，集中包含图层列表项封装、SQL 查询框、
 *   字段选择框、分类统计参数框、CSV/DBF 文件读取器以及带柱状图的表格查看/导出窗口。
 * 【上游谁调用本文件】主要由 Form1.cs（打开数据表、属性表、SQL 查询、分类统计）调用；
 *   FieldSelectionDialog、LayerListItem 和 TableViewDialog.WriteCsv 亦被 DataQualityCheckDialog、
 *   Editing\SimpleAttributeEditDialog 复用。
 * 【本文件向下调用谁】调用 ArcObjects IMap / IFeatureLayer / ShapefileWorkspaceFactory 读取图层字段与 DBF 表，
 *   调用 Microsoft.VisualBasic.FileIO.TextFieldParser 解析 CSV，调用 WinForms Chart 绘制柱状图。
 * 【核心运行流程】1.弹出对应参数对话框完成图层/字段/SQL 校验 → 2.读取属性或 CSV/DBF 生成 DataTable
 *   → 3.在 TableViewDialog 中展示表格或柱状图 → 4.按 UTF-8 BOM 安全导出 CSV。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using GeoAutoWorkflowGIS.Workflow;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Geodatabase;

namespace GeoAutoWorkflowGIS
{
    /// <summary>
    /// 保存图层对象，并在下拉框中显示可直接阅读的图层名称。
    /// </summary>
    internal sealed class LayerListItem
    {
        public LayerListItem(ILayer layer)
        {
            Layer = layer; // 保存原始 ArcObjects 图层对象，后续查询直接使用该对象。
        }

        public ILayer Layer { get; private set; } // 提供只读图层对象，避免界面意外替换图层。

        public override string ToString()
        {
            return Layer == null ? "<无>" : Layer.Name; // 下拉框显示图层名称，而不是类型名称。
        }
    }

    /// <summary>
    /// SQL 属性查询对话框，供用户选择要素图层并输入 WHERE 条件。
    /// </summary>
    internal sealed class QueryDialog : Form
    {
        private readonly IMap map; // 保存当前地图，用于填充要素图层列表。
        private readonly ComboBox layerComboBox; // 让用户选择要执行查询的图层。
        private readonly TextBox whereTextBox; // 接收用户输入的 SQL WHERE 子句。

        public QueryDialog(IMap currentMap)
        {
            map = currentMap; // 保存传入的地图对象。
            Text = "SQL 属性查询"; // 设置对话框标题。
            ClientSize = new Size(560, 245); // 设置固定而清晰的对话框尺寸。
            StartPosition = FormStartPosition.CenterParent; // 在父窗体中央显示。
            FormBorderStyle = FormBorderStyle.FixedDialog; // 固定边框可避免输入区域被随意缩放。
            MaximizeBox = false; // 隐藏最大化按钮。
            MinimizeBox = false; // 隐藏最小化按钮。
            ShowInTaskbar = false; // 对话框不单独显示在任务栏。
            AutoScaleMode = AutoScaleMode.None; // 保持 ArcObjects 工程一致的固定像素布局。

            layerComboBox = new ComboBox(); // 创建图层选择框。
            layerComboBox.DropDownStyle = ComboBoxStyle.DropDownList; // 只允许从已有要素图层中选择。

            whereTextBox = new TextBox(); // 创建 SQL 条件输入框。
            whereTextBox.Multiline = true; // 允许多行 SQL，方便书写复杂条件。
            whereTextBox.ScrollBars = ScrollBars.Vertical; // SQL 较长时显示垂直滚动条。
            whereTextBox.Text = "1=1"; // 默认条件用于选中当前图层全部要素。

            Button okButton = new Button(); // 创建确定按钮。
            okButton.Text = "执行查询"; // 设置按钮文字。
            okButton.DialogResult = DialogResult.OK; // 点击后返回 OK。
            okButton.Click += OkButtonClick; // 在关闭前验证用户输入。

            Button cancelButton = new Button(); // 创建取消按钮。
            cancelButton.Text = "取消"; // 设置按钮文字。
            cancelButton.DialogResult = DialogResult.Cancel; // 点击后关闭对话框。

            TableLayoutPanel layout = new TableLayoutPanel(); // 使用表格布局让标签和输入框整齐排列。
            layout.Dock = DockStyle.Fill; // 让布局铺满整个对话框。
            layout.Padding = new Padding(14); // 为内容留出统一边距。
            layout.ColumnCount = 2; // 使用两列：标签和输入控件。
            layout.RowCount = 4; // 使用四行：图层、SQL、说明和按钮。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); // 固定标签列宽。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // 输入列占满剩余空间。
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38)); // 图层行。
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // SQL 输入行。
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38)); // 使用提示行。
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // 按钮行。

            layout.Controls.Add(CreateLabel("查询图层："), 0, 0); // 添加图层标签。
            layout.Controls.Add(layerComboBox, 1, 0); // 添加图层下拉框。
            layout.Controls.Add(CreateLabel("WHERE："), 0, 1); // 添加 SQL 标签。
            layout.Controls.Add(whereTextBox, 1, 1); // 添加 SQL 输入框。
            Label hint = new Label(); // 创建输入提示。
            hint.Text = "示例：NAME LIKE 'China%' 或 POPULATION > 1000000"; // 给出直观示例。
            hint.ForeColor = Color.DimGray; // 使用灰色降低提示的视觉权重。
            hint.AutoSize = true; // 标签根据文字自动确定大小。
            layout.Controls.Add(hint, 1, 2); // 将提示放在 SQL 输入框下方。

            FlowLayoutPanel buttons = new FlowLayoutPanel(); // 创建按钮容器。
            buttons.FlowDirection = FlowDirection.RightToLeft; // 按钮从右向左排列。
            buttons.Dock = DockStyle.Fill; // 按钮容器填满底部单元格。
            buttons.Controls.Add(cancelButton); // 添加取消按钮。
            buttons.Controls.Add(okButton); // 添加确定按钮。
            layout.Controls.Add(buttons, 0, 3); // 将按钮行放入布局。
            layout.SetColumnSpan(buttons, 2); // 按钮行跨越两列。

            Controls.Add(layout); // 将主布局加入对话框。

            layerComboBox.Dock = DockStyle.Fill; // 下拉框填满单元格。
            whereTextBox.Dock = DockStyle.Fill; // SQL 输入框填满单元格。
            AcceptButton = okButton; // 按 Enter 执行查询。
            CancelButton = cancelButton; // 按 Esc 取消。

            LoadFeatureLayers(); // 初始化时填充要素图层。
        }

        public ILayer SelectedLayer
        {
            get
            {
                LayerListItem item = layerComboBox.SelectedItem as LayerListItem; // 将当前项转换回图层包装对象。
                return item == null ? null : item.Layer; // 无选择时返回空值。
            }
        }

        public string WhereClause
        {
            get { return whereTextBox.Text.Trim(); } // 去掉首尾空白，避免产生无效 SQL。
        }

        private static Label CreateLabel(string text)
        {
            Label label = new Label(); // 创建标签。
            label.Text = text; // 设置标签文字。
            label.TextAlign = ContentAlignment.MiddleLeft; // 让标签垂直居中。
            label.Dock = DockStyle.Fill; // 标签填满单元格。
            return label; // 返回已配置标签。
        }

        internal static Label CreateLabelForDialog(string text)
        {
            return CreateLabel(text); // 供其他对话框复用相同的标签样式。
        }

        private void LoadFeatureLayers()
        {
            if (map == null)
            {
                return; // 地图为空时不进行任何操作。
            }

            for (int layerIndex = 0; layerIndex < map.LayerCount; layerIndex++)
            {
                ILayer layer = map.get_Layer(layerIndex); // 逐层读取地图中的图层。
                if (layer is IFeatureLayer) // 仅将可查询的要素图层加入下拉框。
                {
                    layerComboBox.Items.Add(new LayerListItem(layer)); // 包装图层并加入下拉框。
                }
            }

            if (layerComboBox.Items.Count > 0)
            {
                layerComboBox.SelectedIndex = 0; // 默认选择第一个要素图层。
            }
        }

        private void OkButtonClick(object sender, EventArgs e)
        {
            if (SelectedLayer == null)
            {
                MessageBox.Show(this, "当前地图没有可查询的要素图层。", "提示");
                DialogResult = DialogResult.None; // 阻止对话框关闭。
                return;
            }

            if (WhereClause.Length == 0)
            {
                MessageBox.Show(this, "请输入 SQL WHERE 条件。", "提示");
                DialogResult = DialogResult.None; // 阻止空条件提交。
            }
        }
    }

    /// <summary>
    /// 字段选择对话框，供渲染功能选择分类字段或数值字段。
    /// </summary>
    internal sealed class FieldSelectionDialog : Form
    {
        private readonly ComboBox fieldComboBox; // 保存字段下拉框。
        private readonly IFeatureLayer featureLayer; // 保存待渲染的要素图层。
        private readonly bool numericOnly; // 标记是否只允许选择数值字段。

        public FieldSelectionDialog(IFeatureLayer targetLayer, bool onlyNumeric, string title)
        {
            featureLayer = targetLayer; // 保存目标图层。
            numericOnly = onlyNumeric; // 保存字段类型限制。
            Text = title; // 设置对话框标题。
            ClientSize = new Size(420, 150); // 设置紧凑对话框尺寸。
            StartPosition = FormStartPosition.CenterParent; // 居中显示。
            FormBorderStyle = FormBorderStyle.FixedDialog; // 固定对话框边框。
            MaximizeBox = false; // 隐藏最大化按钮。
            MinimizeBox = false; // 隐藏最小化按钮。
            AutoScaleMode = AutoScaleMode.None; // 使用固定设计坐标。

            fieldComboBox = new ComboBox(); // 创建字段选择框。
            fieldComboBox.DropDownStyle = ComboBoxStyle.DropDownList; // 禁止输入不存在的字段。
            fieldComboBox.Dock = DockStyle.Fill; // 填满所在单元格。

            Button okButton = new Button(); // 创建确定按钮。
            okButton.Text = "确定"; // 设置按钮文字。
            okButton.DialogResult = DialogResult.OK; // 点击后返回 OK。
            okButton.Click += OkButtonClick; // 校验字段选择。

            Button cancelButton = new Button(); // 创建取消按钮。
            cancelButton.Text = "取消"; // 设置按钮文字。
            cancelButton.DialogResult = DialogResult.Cancel; // 点击后取消。

            TableLayoutPanel layout = new TableLayoutPanel(); // 创建布局容器。
            layout.Dock = DockStyle.Fill; // 铺满对话框。
            layout.Padding = new Padding(14); // 增加统一内边距。
            layout.ColumnCount = 2; // 标签和字段框两列。
            layout.RowCount = 2; // 字段行和按钮行两行。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); // 固定标签宽度。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // 字段框占满剩余空间。
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // 字段行。
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 按钮行。

            layout.Controls.Add(QueryDialog.CreateLabelForDialog("选择字段："), 0, 0); // 添加字段标签。
            layout.Controls.Add(fieldComboBox, 1, 0); // 添加字段下拉框。

            FlowLayoutPanel buttons = new FlowLayoutPanel(); // 创建按钮容器。
            buttons.FlowDirection = FlowDirection.RightToLeft; // 按钮从右向左排列。
            buttons.Dock = DockStyle.Fill; // 填满按钮行。
            buttons.Controls.Add(cancelButton); // 添加取消按钮。
            buttons.Controls.Add(okButton); // 添加确定按钮。
            layout.Controls.Add(buttons, 0, 1); // 放置按钮容器。
            layout.SetColumnSpan(buttons, 2); // 按钮容器跨越两列。
            Controls.Add(layout); // 加入对话框。

            AcceptButton = okButton; // Enter 确认。
            CancelButton = cancelButton; // Esc 取消。
            LoadFields(); // 加载字段列表。
        }

        public string SelectedFieldName
        {
            get { return fieldComboBox.SelectedItem == null ? string.Empty : fieldComboBox.SelectedItem.ToString(); }
        }

        private void LoadFields()
        {
            IFields fields = featureLayer.FeatureClass.Fields; // 获取要素类的字段集合。
            object preferredField = null; // 保存最适合当前操作的默认字段。
            bool preferredIsObjectId = false; // 标记当前默认字段是否为 OID。
            bool preferredIsString = false; // 标记当前默认字段是否为文本字段。
            for (int fieldIndex = 0; fieldIndex < fields.FieldCount; fieldIndex++)
            {
                IField field = fields.get_Field(fieldIndex); // 读取单个字段定义。
                bool visible = IsVisibleField(field); // 排除几何和二进制字段。
                bool numeric = IsNumericField(field); // 判断字段是否为数值类型。

                if (visible && (!numericOnly || numeric))
                {
                    fieldComboBox.Items.Add(field.Name); // 将符合要求的字段加入下拉框。
                    if (preferredField == null
                        || (numericOnly && preferredIsObjectId && field.Type != esriFieldType.esriFieldTypeOID)
                        || (!numericOnly && !preferredIsString && field.Type == esriFieldType.esriFieldTypeString))
                    {
                        preferredField = field.Name; // 优先使用文本字段或非 OID 数值字段。
                        preferredIsObjectId = field.Type == esriFieldType.esriFieldTypeOID; // 记录新默认字段是否为 OID。
                        preferredIsString = field.Type == esriFieldType.esriFieldTypeString; // 记录新默认字段是否为文本。
                    }
                }
            }

            if (fieldComboBox.Items.Count > 0)
            {
                fieldComboBox.SelectedItem = preferredField ?? fieldComboBox.Items[0]; // 选择更适合操作的字段。
            }
        }

        private void OkButtonClick(object sender, EventArgs e)
        {
            if (SelectedFieldName.Length == 0)
            {
                MessageBox.Show(this, "当前图层没有符合要求的字段。", "提示");
                DialogResult = DialogResult.None; // 阻止关闭对话框。
            }
        }

        internal static bool IsVisibleField(IField field)
        {
            if (field == null)
            {
                return false; // 空字段定义不可使用。
            }

            return field.Type != esriFieldType.esriFieldTypeGeometry
                && field.Type != esriFieldType.esriFieldTypeBlob
                && field.Type != esriFieldType.esriFieldTypeRaster; // 几何、二进制和栅格字段不显示在表格或统计中。
        }

        internal static bool IsNumericField(IField field)
        {
            if (field == null)
            {
                return false; // 空字段不是数值字段。
            }

            return field.Type == esriFieldType.esriFieldTypeSmallInteger
                || field.Type == esriFieldType.esriFieldTypeInteger
                || field.Type == esriFieldType.esriFieldTypeSingle
                || field.Type == esriFieldType.esriFieldTypeDouble
                || field.Type == esriFieldType.esriFieldTypeOID; // ArcGIS 常见数值类型均可参与统计。
        }
    }

    /// <summary>
    /// 分类统计参数对话框，用于选择统计图层、分类字段和汇总数值字段。
    /// </summary>
    internal sealed class StatisticsDialog : Form
    {
        private readonly IMap map; // 保存当前地图。
        private readonly ComboBox layerComboBox; // 要素图层选择框。
        private readonly ComboBox groupFieldComboBox; // 分类字段选择框。
        private readonly ComboBox valueFieldComboBox; // 数值汇总字段选择框。

        public StatisticsDialog(IMap currentMap)
        {
            map = currentMap; // 保存地图对象。
            Text = "分类统计"; // 设置窗口标题。
            ClientSize = new Size(470, 245); // 设置对话框尺寸。
            StartPosition = FormStartPosition.CenterParent; // 在父窗体中央打开。
            FormBorderStyle = FormBorderStyle.FixedDialog; // 固定边框。
            MaximizeBox = false; // 禁用最大化。
            MinimizeBox = false; // 禁用最小化。
            ShowInTaskbar = false; // 不显示独立任务栏按钮。
            AutoScaleMode = AutoScaleMode.None; // 固定像素布局。

            layerComboBox = new ComboBox(); // 创建图层下拉框。
            layerComboBox.DropDownStyle = ComboBoxStyle.DropDownList; // 只允许选择现有图层。
            layerComboBox.SelectedIndexChanged += LayerChanged; // 切换图层时重新加载字段。

            groupFieldComboBox = new ComboBox(); // 创建分类字段下拉框。
            groupFieldComboBox.DropDownStyle = ComboBoxStyle.DropDownList; // 只允许选择已有字段。

            valueFieldComboBox = new ComboBox(); // 创建数值字段下拉框。
            valueFieldComboBox.DropDownStyle = ComboBoxStyle.DropDownList; // 只允许选择已有字段。

            Button okButton = new Button(); // 创建确定按钮。
            okButton.Text = "开始统计"; // 设置按钮文字。
            okButton.DialogResult = DialogResult.OK; // 关闭时返回 OK。
            okButton.Click += OkButtonClick; // 校验统计参数。

            Button cancelButton = new Button(); // 创建取消按钮。
            cancelButton.Text = "取消"; // 设置按钮文字。
            cancelButton.DialogResult = DialogResult.Cancel; // 取消对话框。

            TableLayoutPanel layout = new TableLayoutPanel(); // 创建参数布局。
            layout.Dock = DockStyle.Fill; // 铺满窗口。
            layout.Padding = new Padding(14); // 增加边距。
            layout.ColumnCount = 2; // 两列布局。
            layout.RowCount = 5; // 图层、分类字段、数值字段、说明和按钮。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100)); // 固定标签列。
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // 内容列自动扩展。
            for (int row = 0; row < 3; row++)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); // 为三个选择框分配固定行高。
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 提示行自适应。
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // 按钮行固定高度。

            layout.Controls.Add(QueryDialog.CreateLabelForDialog("统计图层："), 0, 0); // 图层标签。
            layout.Controls.Add(layerComboBox, 1, 0); // 图层选择框。
            layout.Controls.Add(QueryDialog.CreateLabelForDialog("分类字段："), 0, 1); // 分类字段标签。
            layout.Controls.Add(groupFieldComboBox, 1, 1); // 分类字段选择框。
            layout.Controls.Add(QueryDialog.CreateLabelForDialog("汇总字段："), 0, 2); // 数值字段标签。
            layout.Controls.Add(valueFieldComboBox, 1, 2); // 数值字段选择框。
            Label hint = new Label(); // 创建统计说明。
            hint.Text = "矢量可选数值汇总。整型栅格按首波段统计有效像元。"; // 解释空值行为。
            hint.ForeColor = Color.DimGray; // 使用灰色辅助文字。
            hint.AutoSize = true; // 自动调整标签大小。
            layout.Controls.Add(hint, 1, 3); // 放置说明。

            FlowLayoutPanel buttons = new FlowLayoutPanel(); // 创建按钮区域。
            buttons.FlowDirection = FlowDirection.RightToLeft; // 从右向左排列。
            buttons.Dock = DockStyle.Fill; // 填满按钮单元格。
            buttons.Controls.Add(cancelButton); // 添加取消按钮。
            buttons.Controls.Add(okButton); // 添加确定按钮。
            layout.Controls.Add(buttons, 0, 4); // 放置按钮区域。
            layout.SetColumnSpan(buttons, 2); // 跨越两列。
            Controls.Add(layout); // 将布局加入窗口。

            layerComboBox.Dock = DockStyle.Fill; // 图层框填充。
            groupFieldComboBox.Dock = DockStyle.Fill; // 分类字段框填充。
            valueFieldComboBox.Dock = DockStyle.Fill; // 数值字段框填充。
            AcceptButton = okButton; // Enter 执行。
            CancelButton = cancelButton; // Esc 取消。
            LoadLayers(); // 初始化图层列表。
        }

        public ILayer SelectedLayer
        {
            get
            {
                LayerListItem item = layerComboBox.SelectedItem as LayerListItem; // 获取图层包装对象。
                return item == null ? null : item.Layer;
            }
        }

        public string GroupFieldName
        {
            get { return groupFieldComboBox.SelectedItem == null ? string.Empty : groupFieldComboBox.SelectedItem.ToString(); }
        }

        public string ValueFieldName
        {
            get { return valueFieldComboBox.SelectedItem == null ? string.Empty : valueFieldComboBox.SelectedItem.ToString(); }
        }

        private void LoadLayers()
        {
            if (map == null)
            {
                return; // 地图不存在时直接返回。
            }

            for (int layerIndex = 0; layerIndex < map.LayerCount; layerIndex++)
            {
                ILayer layer = map.get_Layer(layerIndex); // 读取地图图层。
                if (LayerRendererDialog.Supports(layer, LayerRenderMode.UniqueValue))
                {
                    layerComboBox.Items.Add(new LayerListItem(layer)); // 加入图层选择框。
                }
            }

            if (layerComboBox.Items.Count > 0)
            {
                layerComboBox.SelectedIndex = 0; // 默认选中第一个要素图层。
            }
        }

        private void LayerChanged(object sender, EventArgs e)
        {
            groupFieldComboBox.Items.Clear(); // 清除旧图层的分类字段。
            valueFieldComboBox.Items.Clear(); // 清除旧图层的数值字段。
            IFeatureLayer layer = SelectedLayer as IFeatureLayer;
            groupFieldComboBox.Enabled = valueFieldComboBox.Enabled = layer != null;
            if (SelectedLayer is IRasterLayer)
            {
                groupFieldComboBox.Items.Add("Band_1（像元值）");
                groupFieldComboBox.SelectedIndex = 0;
                return;
            }

            if (layer == null)
            {
                return; // 没有图层时不继续加载字段。
            }

            IFields fields = layer.FeatureClass.Fields; // 获取字段集合。
            string preferredGroupField = string.Empty; // 优先使用文本字段作为分类字段。
            valueFieldComboBox.Items.Add(string.Empty); // 第一项为空，表示只统计数量。
            for (int fieldIndex = 0; fieldIndex < fields.FieldCount; fieldIndex++)
            {
                IField field = fields.get_Field(fieldIndex); // 逐个读取字段。
                if (!FieldSelectionDialog.IsVisibleField(field))
                {
                    continue; // 跳过几何等不可用字段。
                }

                groupFieldComboBox.Items.Add(field.Name); // 分类字段可以包含文本字段。
                if (preferredGroupField.Length == 0
                    || (field.Type == esriFieldType.esriFieldTypeString
                        && fields.get_Field(layer.FeatureClass.FindField(preferredGroupField)).Type != esriFieldType.esriFieldTypeString))
                {
                    preferredGroupField = field.Name; // 优先选择文本字段。
                }

                if (FieldSelectionDialog.IsNumericField(field))
                {
                    valueFieldComboBox.Items.Add(field.Name); // 仅数值字段可用于汇总。
                }
            }

            groupFieldComboBox.SelectedItem = groupFieldComboBox.Items.Contains("LU_TYPE") ? "LU_TYPE" : preferredGroupField;
            valueFieldComboBox.SelectedItem = valueFieldComboBox.Items.Contains("AREA_KM2") ? "AREA_KM2" : string.Empty;
        }

        private void OkButtonClick(object sender, EventArgs e)
        {
            if (SelectedLayer == null || GroupFieldName.Length == 0)
            {
                MessageBox.Show(this, "请选择图层和分类字段。", "提示");
                DialogResult = DialogResult.None; // 阻止无参数关闭。
            }
        }
    }

    /// <summary>
    /// 外部表格文件读取工具（支持 CSV 自动识别 UTF-8/GBK 与 DBF 属性表）。
    /// </summary>
    internal static class TableFileReader
    {
        /// <summary>
        /// 按扩展名读取 CSV 或 DBF 文件并转为 DataTable。
        /// </summary>
        public static DataTable Read(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".dbf") return ReadDbf(path);
            if (extension != ".csv") throw new InvalidDataException("请选择 CSV 或 DBF 文件。");

            // 严格解码，遇到非 UTF-8 字节时再尝试中文 Windows 常用的 GBK。
            string text;
            try { text = File.ReadAllText(path, new UTF8Encoding(false, true)); }
            catch (DecoderFallbackException) { text = File.ReadAllText(path, Encoding.GetEncoding(936)); }

            DataTable table = new DataTable(Path.GetFileName(path));
            using (TextFieldParser parser = new TextFieldParser(new StringReader(text)))
            {
                parser.SetDelimiters(",");
                parser.TrimWhiteSpace = false;
                string[] headers = parser.ReadFields();
                if (headers == null) throw new InvalidDataException("CSV 文件为空。");
                foreach (string header in headers)
                {
                    string name = header.Trim();
                    string column = name;
                    for (int n = 2; table.Columns.Contains(column); n++) column = name + "_" + n;
                    table.Columns.Add(column);
                }
                while (!parser.EndOfData)
                {
                    string[] values = parser.ReadFields();
                    if (values.Length != headers.Length)
                        throw new InvalidDataException("CSV 第 " + (table.Rows.Count + 2) + " 条记录与表头列数不一致。");
                    table.Rows.Add(values);
                }
            }
            return table;
        }

        /// <summary>
        /// 利用 ArcObjects ShapefileWorkspaceFactory 读取 DBF 表格中的可见字段。
        /// </summary>
        private static DataTable ReadDbf(string path)
        {
            Type type = Type.GetTypeFromProgID("esriDataSourcesFile.ShapefileWorkspaceFactory", true);
            IWorkspaceFactory factory = (IWorkspaceFactory)Activator.CreateInstance(type);
            IFeatureWorkspace workspace = (IFeatureWorkspace)factory.OpenFromFile(Path.GetDirectoryName(path), 0);
            ITable source = workspace.OpenTable(Path.GetFileName(path));
            DataTable table = new DataTable(Path.GetFileName(path));
            IFields fields = source.Fields;
            List<int> indexes = new List<int>();
            for (int i = 0; i < fields.FieldCount; i++)
            {
                IField field = fields.get_Field(i);
                if (!FieldSelectionDialog.IsVisibleField(field)) continue;
                table.Columns.Add(field.Name);
                indexes.Add(i);
            }

            ICursor cursor = source.Search(null, true);
            try
            {
                IRow row;
                while ((row = cursor.NextRow()) != null)
                {
                    DataRow data = table.NewRow();
                    for (int i = 0; i < indexes.Count; i++)
                        data[i] = row.get_Value(indexes[i]);
                    table.Rows.Add(data);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(cursor);
            }
            return table;
        }
    }

    /// <summary>
    /// 通用表格查看窗口，可显示属性表或统计结果并导出 CSV。
    /// </summary>
    internal sealed class TableViewDialog : Form
    {
        private readonly DataTable table; // 保存待显示的表格数据。
        private readonly DataGridView grid; // 保存表格控件。

        public TableViewDialog(string title, DataTable sourceTable, bool statistics = false)
        {
            table = sourceTable; // 保存数据表引用。
            Text = title; // 设置窗口标题。
            ClientSize = new Size(900, 520); // 设置较大的表格查看区域。
            StartPosition = FormStartPosition.CenterParent; // 居中显示。
            AutoScaleMode = AutoScaleMode.None; // 防止表格列宽在运行时被错误放大。

            grid = new DataGridView(); // 创建数据表格。
            grid.Dock = DockStyle.Fill; // 表格铺满窗口。
            grid.ReadOnly = true; // 属性表查看窗口不允许直接修改数据。
            grid.AllowUserToAddRows = false; // 禁止显示空白新增行。
            grid.AllowUserToDeleteRows = false; // 禁止在查看窗口删除行。
            grid.RowHeadersVisible = false; // 隐藏无意义的行标题列。
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells; // 按内容自动调整列宽。
            grid.DataSource = table; // 绑定数据源。

            Button exportButton = new Button(); // 创建 CSV 导出按钮。
            exportButton.Text = "导出 CSV"; // 设置按钮文字。
            exportButton.Dock = DockStyle.Right; // 放在底部工具栏右侧。
            exportButton.Click += ExportButtonClick; // 绑定导出事件。

            Button closeButton = new Button(); // 创建关闭按钮。
            closeButton.Text = "关闭"; // 设置按钮文字。
            closeButton.Dock = DockStyle.Right; // 放在底部工具栏右侧。
            closeButton.Click += delegate { Close(); }; // 点击后关闭窗口。

            FlowLayoutPanel bottomPanel = new FlowLayoutPanel(); // 创建底部按钮区域。
            bottomPanel.Dock = DockStyle.Bottom; // 固定在窗口底部。
            bottomPanel.Height = 42; // 设置底部区域高度。
            bottomPanel.FlowDirection = FlowDirection.RightToLeft; // 按钮从右向左排列。
            bottomPanel.Controls.Add(closeButton); // 添加关闭按钮。
            bottomPanel.Controls.Add(exportButton); // 添加导出按钮。

            if (statistics)
            {
                TabControl tabs = new TabControl { Dock = DockStyle.Fill };
                tabs.TabPages.Add("统计表格");
                tabs.TabPages.Add("柱状图");
                tabs.TabPages[0].Controls.Add(grid);
                tabs.TabPages[1].Controls.Add(BuildChart(table));
                Controls.Add(tabs);
            }
            else Controls.Add(grid);
            Controls.Add(bottomPanel); // 添加底部按钮。
        }

        private static Chart BuildChart(DataTable data)
        {
            Chart chart = new Chart { Dock = DockStyle.Fill };
            ChartArea area = chart.ChartAreas.Add("分类");
            area.AxisX.Title = data.Columns[0].ColumnName;
            area.AxisX.MajorGrid.Enabled = false;
            area.AxisY.MajorGrid.LineColor = Color.Gainsboro;
            string metric = data.Columns.Contains("汇总值") ? "汇总值" : data.Columns[1].ColumnName;
            area.AxisY.Title = metric;
            Series series = chart.Series.Add(metric);
            series.ChartType = SeriesChartType.Column;
            series.Color = Color.SteelBlue;
            series.ToolTip = "#AXISLABEL  #VALY";
            foreach (DataRow row in data.Rows)
                series.Points.AddXY(Convert.ToString(row[0]), Convert.ToDouble(row[metric]));
            return chart;
        }

        private void ExportButtonClick(object sender, EventArgs e)
        {
            SaveFileDialog dialog = new SaveFileDialog(); // 创建保存文件对话框。
            dialog.Title = "导出数据表"; // 设置保存标题。
            dialog.Filter = "CSV 文件 (*.csv)|*.csv"; // 仅允许 CSV 格式。
            dialog.FileName = "数据表.csv"; // 提供默认文件名。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时直接返回。
            }

            try
            {
                WriteCsv(dialog.FileName, table); // 将 DataTable 写入 CSV。
                MessageBox.Show(this, "导出成功：" + dialog.FileName, "完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "导出失败：" + ex.Message, "错误");
            }
        }

        internal static void WriteCsv(string fileName, DataTable table)
        {
            StringBuilder builder = new StringBuilder(); // 使用 StringBuilder 逐行构造 CSV 内容。
            for (int columnIndex = 0; columnIndex < table.Columns.Count; columnIndex++)
            {
                if (columnIndex > 0)
                {
                    builder.Append(","); // 列之间使用逗号分隔。
                }
                builder.Append(EscapeCsv(table.Columns[columnIndex].ColumnName)); // 写入并转义列名。
            }
            builder.AppendLine(); // 完成表头换行。

            foreach (DataRow row in table.Rows)
            {
                for (int columnIndex = 0; columnIndex < table.Columns.Count; columnIndex++)
                {
                    if (columnIndex > 0)
                    {
                        builder.Append(","); // 数据列分隔符。
                    }
                    builder.Append(EscapeCsv(Convert.ToString(row[columnIndex]))); // 写入并转义单元格值。
                }
                builder.AppendLine(); // 每行结束后换行。
            }

            File.WriteAllText(fileName, builder.ToString(), new UTF8Encoding(true)); // 以 UTF-8 保存 CSV，兼容中文。
        }

        private static string EscapeCsv(string value)
        {
            string safeValue = value == null ? string.Empty : value; // 将空值转换为空字符串。
            return "\"" + safeValue.Replace("\"", "\"\"") + "\""; // 使用双引号包裹并转义内部双引号。
        }
    }
}
