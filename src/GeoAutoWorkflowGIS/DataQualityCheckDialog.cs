/* ============================================================================
 * 文件名：DataQualityCheckDialog.cs
 * 【所属模块与职责】矢量数据质量与拓扑检查高阶对话框，检查空几何、非简单/自相交、面重叠、编号重复与数值越界。
 * 【上游谁调用本文件】由 Form1.RunDataQualityCheck()（“查询与统计 → 数据质量与拓扑检查”）模态弹出。
 * 【本文件向下调用谁】调用 ArcObjects ITopologicalOperator3 / ISpatialFilter / IRelationalOperator 检查几何与拓扑；
 *   复用 ProjectDialogs.cs 中的 FieldSelectionDialog 与 TableViewDialog.WriteCsv() 导出检查报告。
 * 【核心运行流程】1.选择目标矢量图层并自动识别常用编号/面积字段 → 2.遍历要素执行属性与几何/拓扑规则检查
 *   → 3.表格展示异常类型、OID 与详情 → 4.支持一键在主地图高亮异常要素或导出 CSV 报告。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;

namespace GeoAutoWorkflowGIS
{
    /// <summary>
    /// 矢量数据质量与拓扑检查对话框（支持异常高亮定位与 CSV 报告导出）。
    /// </summary>
    internal sealed class DataQualityCheckDialog : Form
    {
        private readonly ComboBox layers = Combo(335);
        private readonly ComboBox ids = Combo(145);
        private readonly ComboBox numbers = Combo(145);
        private readonly CheckBox empty = Check("空几何或零面积、零长度");
        private readonly CheckBox simple = Check("非简单或自相交几何");
        private readonly CheckBox overlaps = Check("面要素重叠");
        private readonly CheckBox duplicate = Check("编号重复或为空");
        private readonly CheckBox range = Check("数值范围");
        private readonly TextBox minimum = new TextBox { Text = "0", Width = 90 };
        private readonly TextBox maximum = new TextBox { Width = 90 };
        private readonly DataGridView results = new DataGridView();
        private readonly Button highlight = new Button { Text = "地图高亮异常要素", Width = 140 };
        private readonly Button export = new Button { Text = "导出检查报告 CSV", Width = 150 };
        private readonly Label status = new Label { AutoSize = true, Padding = new Padding(8, 6, 0, 0) };

        private static ComboBox Combo(int width)
        {
            return new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
        }

        private static CheckBox Check(string text)
        {
            return new CheckBox { Text = text, AutoSize = true, Checked = true };
        }

        private IFeatureLayer Layer { get { return (IFeatureLayer)((LayerListItem)layers.SelectedItem).Layer; } }

        public DataQualityCheckDialog(IMap map, Action refresh)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "数据质量与拓扑检查";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(795, 490);
            FlowLayoutPanel options = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 145, Padding = new Padding(8) };
            Label layerLabel = new Label { AutoSize = true, Text = "目标图层" };
            options.Controls.AddRange(new Control[] { layerLabel, layers, empty, simple, overlaps, duplicate, ids,
                range, numbers, new Label { AutoSize = true, Text = "最小值" }, minimum,
                new Label { AutoSize = true, Text = "最大值" }, maximum, new Label { AutoSize = true, Text = "留空表示不限" } });
            foreach (Control end in new Control[] { layers, overlaps, ids }) options.SetFlowBreak(end, true);
            results.Dock = DockStyle.Fill;
            results.ReadOnly = true;
            results.AllowUserToAddRows = results.AllowUserToDeleteRows = results.RowHeadersVisible = false;
            results.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38 };
            Button run = new Button { Text = "开始检查", Width = 100 };
            actions.Controls.AddRange(new Control[] { run, highlight, export, status });
            Controls.Add(results);
            Controls.Add(options);
            Controls.Add(actions);
            layers.SelectedIndexChanged += delegate { LoadFields(); };
            InvalidateResults();
            for (int i = 0; i < map.LayerCount; i++)
            {
                IFeatureLayer fl = map.get_Layer(i) as IFeatureLayer;
                if (fl != null && fl.FeatureClass != null) layers.Items.Add(new LayerListItem(fl));
            }
            run.Enabled = layers.Items.Count > 0;
            if (run.Enabled) layers.SelectedIndex = 0;
            else status.Text = "请先加载矢量图层。";
            run.Click += delegate
            {
                try
                {
                    InvalidateResults();
                    DataTable report = Inspect();
                    results.DataSource = report;
                    results.Columns[1].FillWeight = 40;
                    results.Columns[2].FillWeight = 220;
                    status.Text = "检查完成，异常记录 " + report.Rows.Count + " 条";
                    highlight.Enabled = report.Rows.Count > 0;
                    export.Enabled = true;
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "检查失败"); }
            };
            highlight.Click += delegate
            {
                try
                {
                    map.ClearSelection();
                    HashSet<int> selected = new HashSet<int>();
                    foreach (DataRow row in ((DataTable)results.DataSource).Rows)
                    {
                        int oid = (int)row[1];
                        if (selected.Add(oid)) map.SelectFeature(Layer, Layer.FeatureClass.GetFeature(oid));
                    }
                    refresh();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "高亮失败"); }
            };
            export.Click += delegate
            {
                using (SaveFileDialog file = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = "检查报告.csv" })
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    try { TableViewDialog.WriteCsv(file.FileName, (DataTable)results.DataSource); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "导出失败"); }
                }
            };
        }

        private void InvalidateResults()
        {
            results.DataSource = null;
            status.Text = "";
            highlight.Enabled = export.Enabled = false;
        }

        private void LoadFields()
        {
            InvalidateResults();
            IFeatureClass fc = Layer.FeatureClass;
            overlaps.Enabled = overlaps.Checked = fc.ShapeType == esriGeometryType.esriGeometryPolygon;
            ids.Items.Clear();
            numbers.Items.Clear();
            for (int i = 0; i < fc.Fields.FieldCount; i++)
            {
                IField field = fc.Fields.get_Field(i);
                if (!FieldSelectionDialog.IsVisibleField(field)) continue;
                ids.Items.Add(field.Name);
                if (FieldSelectionDialog.IsNumericField(field) && field.Type != esriFieldType.esriFieldTypeOID)
                    numbers.Items.Add(field.Name);
            }
            if (ids.Items.Count > 0) ids.SelectedIndex = 0;
            foreach (string name in new[] { "TB_ID", "ID", "CODE", "编号", "编码" })
            {
                int index = ids.FindStringExact(name);
                if (index >= 0) { ids.SelectedIndex = index; break; }
            }
            range.Enabled = range.Checked = numbers.Items.Count > 0;
            if (range.Enabled) numbers.SelectedIndex = Math.Max(0, numbers.FindStringExact("AREA_KM2"));
        }

        /// <summary>
        /// 按勾选规则逐要素扫描当前矢量图层，返回包含异常类型、OID 与详情的数据表。
        /// </summary>
        internal DataTable Inspect()
        {
            IFeatureClass fc = Layer.FeatureClass;
            int key = duplicate.Checked ? fc.FindField(ids.Text) : -1;
            int numeric = range.Checked ? fc.FindField(numbers.Text) : -1;
            double min = double.NegativeInfinity, max = double.PositiveInfinity;
            if (numeric >= 0)
            {
                if (!string.IsNullOrWhiteSpace(minimum.Text)) min = double.Parse(minimum.Text);
                if (!string.IsNullOrWhiteSpace(maximum.Text)) max = double.Parse(maximum.Text);
                if (min > max) throw new ArgumentException("最小值不能超过最大值。");
            }
            DataTable report = new DataTable("质量检查");
            report.Columns.Add("异常类型");
            report.Columns.Add("OID", typeof(int));
            report.Columns.Add("详情");
            Dictionary<string, int> seen = new Dictionary<string, int>();
            HashSet<string> repeated = new HashSet<string>();
            IFeatureCursor cursor = fc.Search(null, true);
            try
            {
                IFeature f;
                while ((f = cursor.NextFeature()) != null)
                {
                    int oid = f.OID;
                    if (key >= 0)
                    {
                        string id = Convert.ToString(f.get_Value(key)).Trim();
                        string detail = ids.Text + "=" + id;
                        if (id.Length == 0) report.Rows.Add("编号为空", oid, ids.Text);
                        else if (!seen.ContainsKey(id)) seen.Add(id, oid);
                        else
                        {
                            if (repeated.Add(id)) report.Rows.Add("编号重复", seen[id], detail);
                            report.Rows.Add("编号重复", oid, detail);
                        }
                    }
                    if (numeric >= 0)
                    {
                        object raw = f.get_Value(numeric);
                        if (raw != null && raw != DBNull.Value)
                        {
                            double value = Convert.ToDouble(raw);
                            if (value < min || value > max)
                                report.Rows.Add("数值越界", oid, numbers.Text + "=" + value);
                        }
                    }
                    if (!empty.Checked && !simple.Checked && !overlaps.Checked) continue;
                    IGeometry shape = f.ShapeCopy;
                    if (shape == null || shape.IsEmpty)
                    {
                        if (empty.Checked) report.Rows.Add("空几何", oid, "无有效几何");
                        continue;
                    }
                    ITopologicalOperator3 op = shape as ITopologicalOperator3;
                    if (simple.Checked && op != null)
                    {
                        esriNonSimpleReasonEnum reason;
                        op.IsKnownSimple_2 = false;
                        if (!op.get_IsSimpleEx(out reason))
                        {
                            // 自相交的有向面积可能抵消，不能据此判为零面积。
                            report.Rows.Add("非简单或自相交几何", oid, reason.ToString());
                            continue;
                        }
                    }
                    if (empty.Checked)
                    {
                        if (shape is IArea && Math.Abs(((IArea)shape).Area) < 1e-6)
                            report.Rows.Add("零面积", oid, "面积小于 1e-6");
                        else if (shape is ICurve && ((ICurve)shape).Length < 1e-6)
                            report.Rows.Add("零长度", oid, "长度小于 1e-6");
                    }
                    if (overlaps.Checked) FindOverlaps(fc, oid, shape, report);
                }
            }
            finally { Marshal.FinalReleaseComObject(cursor); }
            return report;
        }

        /// <summary>
        /// 利用外接矩形空间过滤器筛选候选面要素，并用 Overlaps 精确判定面重叠异常。
        /// </summary>
        private static void FindOverlaps(IFeatureClass fc, int oid, IGeometry shape, DataTable report)
        {
            ISpatialFilter filter = new SpatialFilterClass
            {
                Geometry = shape.Envelope, GeometryField = fc.ShapeFieldName,
                SpatialRel = esriSpatialRelEnum.esriSpatialRelEnvelopeIntersects
            };
            IFeatureCursor candidates = fc.Search(filter, true);
            try
            {
                IFeature other;
                while ((other = candidates.NextFeature()) != null)
                {
                    if (oid >= other.OID || other.Shape == null || other.Shape.IsEmpty) continue;
                    if (((IRelationalOperator)shape).Overlaps(other.Shape))
                    {
                        report.Rows.Add("面重叠", oid, "与 OID " + other.OID + " 重叠");
                        report.Rows.Add("面重叠", other.OID, "与 OID " + oid + " 重叠");
                    }
                }
            }
            finally { Marshal.FinalReleaseComObject(candidates); }
        }
    }
}
