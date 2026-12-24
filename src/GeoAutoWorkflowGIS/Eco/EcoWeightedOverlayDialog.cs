/* ============================================================================
 * 文件名：Eco\EcoWeightedOverlayDialog.cs
 * 【所属模块与职责】生态敏感性桌面四步法的第 3 步“生态因子加权评价”弹窗，支持勾选地图栅格或添加本地 TIFF、
 *   实时计算权重总和并一键归一化（强制约束权重非负且总和为 1）。
 * 【上游谁调用本文件】由 Form1.WireMenuCommands() 中“生态敏感性评价 → 3. 生态因子加权评价...”弹出。
 * 【本文件向下调用谁】点击“执行”后调用 EcoRasterService.WeightedOverlayRasters() 生成浮点综合得分 TIFF。
 * 【核心运行流程】1.列出当前地图所有栅格（可补充本地文件）→ 2.勾选参与因子并输入或一键归一化权重
 *   → 3.校验至少 2 个因子且权重和≈1 → 4.写出得分 TIFF 并由 Form1 按分级色彩回图。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;

namespace GeoAutoWorkflowGIS.Eco
{
    /// <summary>
    /// 多因子加权叠加评价参数对话框（含权重实时求和与一键归一化）。
    /// </summary>
    internal sealed class EcoWeightedOverlayDialog : EcoDialog
    {
        private readonly DataGridView grid;
        private readonly Label total;

        public EcoWeightedOverlayDialog(IMap map) : base("生态因子加权评价（权重和=1）", 466, "graduated")
        {
            LabelAt("勾选至少两个同网格的重分类因子。任一因子无数据的位置不参与评价。", 16, 8, 688);
            grid = Table(46, 245);
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "参与", FillWeight = 35 });
            grid.Columns.Add("layer", "图层");
            grid.Columns.Add("file", "栅格路径");
            grid.Columns.Add("weight", "权重");
            grid.Columns[1].ReadOnly = grid.Columns[2].ReadOnly = true;
            grid.Columns[2].FillWeight = 185;
            grid.Columns[3].FillWeight = 65;
            for (int i = 0; i < map.LayerCount; i++)
            {
                var layer = map.get_Layer(i) as IRasterLayer;
                if (layer != null && layer.Valid) grid.Rows.Add(false, layer.Name, layer.FilePath, "1");
            }
            total = LabelAt("", 16, 304, 305);
            ButtonAt("浏览添加本地栅格…", 322, 303, 205, Browse);
            ButtonAt("一键归一化", 540, 303, 164, NormalizeWeights);
            grid.CurrentCellDirtyStateChanged += delegate
            {
                if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += delegate { UpdateTotal(); };
            grid.EditingControlShowing += delegate(object sender, DataGridViewEditingControlShowingEventArgs e)
            {
                e.Control.TextChanged -= WeightChanged;
                e.Control.TextChanged += WeightChanged;
            };
            grid.CellEndEdit += delegate { UpdateTotal(); };
            UpdateTotal();
        }

        private void Browse(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog { Filter = RasterFilter, Multiselect = true })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    foreach (string file in dialog.FileNames)
                        grid.Rows.Add(true, System.IO.Path.GetFileName(file), file, "1");
            UpdateTotal();
        }

        private void WeightChanged(object sender, EventArgs e) { UpdateTotal(((Control)sender).Text); }

        private List<WeightedFactorItem> ReadItems(string editing = null)
        {
            var items = new List<WeightedFactorItem>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!Convert.ToBoolean(row.Cells[0].Value)) continue;
                string text = editing != null && row == grid.CurrentRow ? editing : Convert.ToString(row.Cells[3].Value);
                double weight;
                if (!Double.TryParse(text, out weight) || weight < 0 || Double.IsNaN(weight) || Double.IsInfinity(weight))
                    throw new ArgumentException("请输入非负权重。");
                items.Add(new WeightedFactorItem { RasterPath = Convert.ToString(row.Cells[2].Value), Weight = weight });
            }
            return items;
        }

        private void UpdateTotal(string editing = null)
        {
            try { total.Text = "当前权重之和 = " + ReadItems(editing).Sum(i => i.Weight).ToString("F4"); }
            catch (ArgumentException error) { total.Text = error.Message; }
        }

        private void NormalizeWeights(object sender, EventArgs e)
        {
            try
            {
                grid.EndEdit();
                var items = ReadItems();
                double sum = items.Sum(i => i.Weight);
                if (sum <= 0) throw new ArgumentException("请勾选因子并输入至少一个正权重。");
                int iRow = 0;
                foreach (DataGridViewRow row in grid.Rows)
                    if (Convert.ToBoolean(row.Cells[0].Value))
                        row.Cells[3].Value = (items[iRow++].Weight / sum).ToString("G12");
            }
            catch (ArgumentException error) { MessageBox.Show(this, error.Message, Text); }
        }

        protected override void Execute()
        {
            grid.EndEdit();
            EcoRasterService.WeightedOverlayRasters(ReadItems(), OutputPath);
        }
    }
}
