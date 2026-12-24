/* ============================================================================
 * 文件名：Eco\EcoReclassDialog.cs
 * 【所属模块与职责】生态敏感性桌面四步法的第 2 步“生态因子重分类”与第 4 步“综合结果重分类与成图”共用弹窗，
 *   支持自动读取极值并生成 5 级等间距区间，也允许用户自定义上下限、新值（1–5）与敏感性含义标签。
 * 【上游谁调用本文件】由 Form1.WireMenuCommands()（菜单 2/4）以及目录右键菜单“重分类...”调用。
 * 【本文件向下调用谁】读取极值与生成默认规则调用 EcoRasterService.ReadRasterMinMax() / BuildDefaultFiveClassRules()；
 *   执行重分类调用 EcoRasterService.ReclassifyRaster()，自定义图例通过 ClassLabels 传回 Form1.LoadEcoResult()。
 * 【核心运行流程】1.选定单波段栅格并读取 Min/Max → 2.自动填充 5 级等间距表格（支持手工编辑）
 *   → 3.解析校验每行区间与 1–5 新值 → 4.输出整型分类 TIFF 并回图显示。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;

namespace GeoAutoWorkflowGIS.Eco
{
    /// <summary>
    /// 生态因子 5 级自定义重分类与综合结果分级成图共用对话框。
    /// </summary>
    internal sealed class EcoReclassDialog : EcoDialog
    {
        private readonly ComboBox raster;
        private readonly Label range;
        private readonly DataGridView grid;
        private readonly bool final;
        private double[] limits;

        public EcoReclassDialog(IMap map, ILayer selected = null, bool isFinalResult = false)
            : base(isFinalResult ? "综合结果重分类与成图" : "生态因子重分类（5级自定义）", 438, "categorical")
        {
            final = isFinalResult;
            raster = SourceBox(map, 14, false, selected);
            range = LabelAt("", 16, 57, 472);
            ButtonAt("自动生成 5 类等间距", 496, 56, 208, delegate { FillRules(); });
            grid = Table(102, 190);
            grid.Columns.Add("id", "类别编号");
            grid.Columns[0].ReadOnly = true;
            grid.Columns[0].FillWeight = 65;
            grid.Columns.Add("lower", "下限");
            grid.Columns.Add("upper", "上限");
            grid.Columns.Add("value", "新值 (1–5)");
            grid.Columns[3].FillWeight = 75;
            grid.Columns.Add("meaning", "生态学含义");
            foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            LabelAt("相邻区间的公共端点归前一类。未覆盖的值和原无数据像元均为 NoData。", 16, 296, 688);
            raster.SelectedIndexChanged += delegate { ReadRange(); };
            if (raster.SelectedItem != null) ReadRange();
        }

        private void ReadRange()
        {
            grid.Rows.Clear();
            limits = null;
            try
            {
                limits = EcoRasterService.ReadRasterMinMax(SelectedFile(raster));
                range.Text = String.Format("Min = {0:G9}      Max = {1:G9}", limits[0], limits[1]);
                FillRules();
            }
            catch (Exception error) { range.Text = "读取失败：" + error.Message; }
        }

        private void FillRules()
        {
            if (limits == null) return;
            grid.Rows.Clear();
            foreach (var rule in EcoRasterService.BuildDefaultFiveClassRules(limits[0], limits[1], final))
            {
                int index = grid.Rows.Add(grid.Rows.Count + 1, rule.Lower.ToString("R"), rule.Upper.ToString("R"),
                    rule.NewValue, rule.Meaning);
                grid.Rows[index].Tag = rule.Meaning;
            }
        }

        protected override void Execute()
        {
            grid.EndEdit();
            var rules = new List<ReclassRule>();
            ClassLabels = new string[5];
            foreach (DataGridViewRow row in grid.Rows)
            {
                var rule = new ReclassRule();
                if (!Double.TryParse(Convert.ToString(row.Cells[1].Value), out rule.Lower)
                    || !Double.TryParse(Convert.ToString(row.Cells[2].Value), out rule.Upper)
                    || !Int32.TryParse(Convert.ToString(row.Cells[3].Value), out rule.NewValue))
                    throw new ArgumentException("请检查第 " + (row.Index + 1) + " 行的上下限与整数新值。");
                rule.Meaning = Convert.ToString(row.Cells[4].Value);
                // 仅覆盖用户手动修改的图例，倒序赋分时仍按新值显示默认敏感等级。
                if (rule.NewValue >= 1 && rule.NewValue <= 5 && rule.Meaning != (string)row.Tag)
                    ClassLabels[rule.NewValue - 1] = rule.Meaning;
                rules.Add(rule);
            }
            EcoRasterService.ReclassifyRaster(SelectedFile(raster), rules, OutputPath);
        }
    }
}
