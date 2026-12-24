/* ============================================================================
 * 文件名：Eco\EcoClipDialog.cs
 * 【所属模块与职责】生态敏感性桌面四步法的公共对话框基类（EcoDialog）与第 1 步“图像裁剪”弹窗（EcoClipDialog）。
 *   EcoDialog 统一提供输入图层/文件选择、输出 TIFF 路径设置、覆盖确认、等待光标与异常弹窗。
 * 【上游谁调用本文件】由 Form1.WireMenuCommands() 中“生态敏感性评价 → 1. 生态因子图像裁剪...”创建，
 *   并由同目录 EcoReclassDialog、EcoWeightedOverlayDialog 继承复用。
 * 【本文件向下调用谁】点击“执行”后调用抽象方法 Execute()；EcoClipDialog 调用 EcoRasterService.ClipRasterByMask()。
 * 【核心运行流程】1.收集地图内面边界/栅格图层或本地浏览文件 → 2.校验输出 .tif 路径与覆盖提示
 *   → 3.调用子类 Execute() 生成 TIFF → 4.返回 DialogResult.OK，交由 Form1.LoadEcoResult() 自动加载回地图。
 * ============================================================================ */

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;
using Path = System.IO.Path;

namespace GeoAutoWorkflowGIS.Eco
{
    /// <summary>
    /// 生态敏感性桌面四步法共用窗体基类，封装数据下拉框、输出路径与执行包装。
    /// </summary>
    // 三个步骤共用文件选择、输出确认和错误提示。
    internal abstract class EcoDialog : Form
    {
        protected const string RasterFilter = "栅格 (*.tif;*.tiff;*.img)|*.tif;*.tiff;*.img";
        private readonly TextBox output = new TextBox();
        public string OutputPath { get { return output.Text.Trim(); } }
        public string RenderHint { get; private set; }
        public string[] ClassLabels { get; protected set; }

        protected EcoDialog(string title, int height, string renderHint)
        {
            Text = title;
            RenderHint = renderHint;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(720, height);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;
            LabelAt("输出 TIFF", 16, height - 92, 95);
            output.SetBounds(112, height - 88, 488, 26);
            Controls.Add(output);
            ButtonAt("另存为…", 610, height - 93, 94, delegate
            {
                using (var dialog = new SaveFileDialog { Filter = "TIFF (*.tif)|*.tif", OverwritePrompt = false })
                    if (dialog.ShowDialog(this) == DialogResult.OK) output.Text = dialog.FileName;
            });
            ButtonAt("执行", 506, height - 46, 94, Run);
            CancelButton = ButtonAt("取消", 610, height - 46, 94, delegate { Close(); });
        }

        protected Label LabelAt(string text, int x, int y, int width)
        {
            var label = new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft };
            label.SetBounds(x, y, width, 30);
            Controls.Add(label);
            return label;
        }

        protected Button ButtonAt(string text, int x, int y, int width, EventHandler handler)
        {
            var button = new Button { Text = text };
            button.SetBounds(x, y, width, 32);
            button.Click += handler;
            Controls.Add(button);
            return button;
        }

        protected DataGridView Table(int top, int height)
        {
            var table = new DataGridView { AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, BackgroundColor = Color.White, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = 30, AllowUserToResizeRows = false };
            table.RowTemplate.Height = 30;
            table.SetBounds(16, top, 688, height);
            Controls.Add(table);
            return table;
        }

        protected sealed class Source
        {
            public string Name, File;
            public override string ToString() { return Name + "  —  " + File; }
        }

        protected ComboBox SourceBox(IMap map, int top, bool mask, ILayer selected)
        {
            LabelAt(mask ? "面边界" : "输入栅格", 16, top, 95);
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 620 };
            box.SetBounds(112, top + 5, 488, 26);
            Controls.Add(box);
            for (int i = 0; i < map.LayerCount; i++)
            {
                ILayer layer = map.get_Layer(i);
                if (!layer.Valid) continue;
                string path;
                if (mask)
                {
                    IFeatureLayer feature = layer as IFeatureLayer;
                    if (feature == null || feature.FeatureClass.ShapeType != esriGeometryType.esriGeometryPolygon) continue;
                    IDataset dataset = (IDataset)feature.FeatureClass;
                    path = Path.Combine(dataset.Workspace.PathName, dataset.Name);
                    if (!File.Exists(path) && File.Exists(path + ".shp")) path += ".shp";
                }
                else if (layer is IRasterLayer) path = ((IRasterLayer)layer).FilePath;
                else continue;
                int index = box.Items.Add(new Source { Name = layer.Name, File = path });
                if (layer == selected) box.SelectedIndex = index;
            }
            if (box.SelectedIndex < 0 && box.Items.Count > 0) box.SelectedIndex = 0;
            ButtonAt("浏览…", 610, top, 94, delegate
            {
                using (var dialog = new OpenFileDialog { Filter = mask ? "面边界 (*.shp)|*.shp" : RasterFilter })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        box.SelectedIndex = box.Items.Add(new Source { Name = dialog.SafeFileName, File = dialog.FileName });
            });
            return box;
        }

        protected static string SelectedFile(ComboBox box)
        {
            if (box.SelectedItem == null) throw new ArgumentException("请先选择输入数据。");
            return ((Source)box.SelectedItem).File;
        }

        protected abstract void Execute();

        private void Run(object sender, EventArgs e)
        {
            try
            {
                if (OutputPath.Length == 0) throw new ArgumentException("请先设置输出 TIFF 路径。");
                if (File.Exists(OutputPath) && MessageBox.Show(this, "覆盖已有结果？\n" + OutputPath,
                    Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                UseWaitCursor = true;
                Execute();
                DialogResult = DialogResult.OK;
            }
            catch (Exception error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { UseWaitCursor = false; }
        }
    }

    /// <summary>
    /// 生态敏感性评价第 1 步：按矢量面边界裁剪生态因子栅格对话框。
    /// </summary>
    internal sealed class EcoClipDialog : EcoDialog
    {
        private readonly ComboBox boundary, raster;

        public EcoClipDialog(IMap map) : base("生态因子图像裁剪", 212, "continuous")
        {
            boundary = SourceBox(map, 16, true, null);
            raster = SourceBox(map, 66, false, null);
        }

        protected override void Execute()
        {
            EcoRasterService.ClipRasterByMask(SelectedFile(raster), SelectedFile(boundary), OutputPath);
        }
    }
}
