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
