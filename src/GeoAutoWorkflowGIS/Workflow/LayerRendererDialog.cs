/* ============================================================================
 * 文件名：Workflow\LayerRendererDialog.cs
 * 【所属模块与职责】统一图层渲染配置对话框，支持矢量与栅格的唯一值渲染、分级色彩、点密度渲染和栅格灰度拉伸，
 *   并在入口处严格拦截不兼容组合（如浮点栅格禁用唯一值、点密度仅限面图层）。
 * 【上游谁调用本文件】由 Form1 顶部“图层渲染”菜单与目录右键“渲染”子菜单通过 OpenLayerRenderer() 调用；
 *   静态工具方法 Supports()、IsIntegerRaster()、ApplyRasterGraduated() 亦被 Form1、CategoryStatistics、RasterAutoLoader 复用。
 * 【本文件向下调用谁】调用 ArcObjects 各类 Renderer 接口；整型栅格无 VAT 表时复用 CategoryStatistics.Frequencies()；
 *   灰度拉伸复用 RasterAutoLoader.ApplyStretch()。
 * 【核心运行流程】1.按当前渲染模式筛选地图中兼容图层与字段 → 2.用户选择分级数与色带方案
 *   → 3.创建对应 ArcObjects 渲染器并设 NoData 透明 → 4.应用至图层并回调 RefreshMapAndToc() 刷新图例。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;

namespace GeoAutoWorkflowGIS.Workflow
{
    public enum LayerRenderMode
    {
        UniqueValue,
        GraduatedColor,
        DotDensity,
        GrayscaleStretch
    }

    /// <summary>
    /// 统一图层渲染配置对话框：支持唯一值渲染、分级色彩、点密度与灰度拉伸，兼容矢量与栅格并严守 ArcObjects 渲染红线。
    /// </summary>
    public sealed class LayerRendererDialog : Form
    {
        private sealed class LayerEntry
        {
            public ILayer Layer;
            public string Display;
            public override string ToString() { return Display; }
        }

        private readonly IMap map;
        private readonly LayerRenderMode mode;
        private readonly Action refreshCallback;

        private ComboBox layerCombo;
        private ComboBox fieldCombo;
        private NumericUpDown classCountInput;
        private ComboBox rampCombo;
        private Label hintLabel;
        private Button applyButton;

        public LayerRendererDialog(IMap targetMap, LayerRenderMode renderMode, Action onRefresh)
            : this(targetMap, renderMode, onRefresh, null) { }

        public LayerRendererDialog(IMap targetMap, LayerRenderMode renderMode, Action onRefresh, ILayer preselectedLayer)
        {
            map = targetMap;
            mode = renderMode;
            refreshCallback = onRefresh;
            InitializeUi();
            PopulateEligibleLayers(preselectedLayer);
        }

        private void InitializeUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 275);
            Font = new Font("Microsoft YaHei UI", 9F);
            Text = mode == LayerRenderMode.UniqueValue ? "图层渲染 - 唯一值渲染"
                : mode == LayerRenderMode.GraduatedColor ? "图层渲染 - 分级色彩"
                : mode == LayerRenderMode.GrayscaleStretch ? "图层渲染 - 栅格灰度拉伸"
                : "图层渲染 - 点密度渲染";

            Label lblLayer = new Label { Text = "目标图层：", Left = 20, Top = 22, Width = 85 };
            layerCombo = new ComboBox { Left = 110, Top = 18, Width = 325, DropDownStyle = ComboBoxStyle.DropDownList };
            layerCombo.SelectedIndexChanged += delegate { PopulateFieldsForSelectedLayer(); };

            Label lblField = new Label { Text = "渲染字段：", Left = 20, Top = 62, Width = 85 };
            fieldCombo = new ComboBox { Left = 110, Top = 58, Width = 325, DropDownStyle = ComboBoxStyle.DropDownList };

            Label lblClasses = new Label { Text = "分级数量：", Left = 20, Top = 102, Width = 85 };
            classCountInput = new NumericUpDown { Left = 110, Top = 98, Width = 90, Minimum = 3, Maximum = 9, Value = 5 };

            Label lblRamp = new Label { Text = "色带方案：", Left = 215, Top = 102, Width = 75 };
            rampCombo = new ComboBox { Left = 290, Top = 98, Width = 145, DropDownStyle = ComboBoxStyle.DropDownList };
            rampCombo.Items.AddRange(new object[] { "绿-黄-红（生态敏感）", "蓝-青-黄-红（连续热力）", "地形高程（绿-褐-白）" });
            bool stretch = mode == LayerRenderMode.GrayscaleStretch;
            if (stretch) rampCombo.Items.Add("黑-白（灰度）");
            rampCombo.SelectedIndex = stretch ? 3 : 0;

            bool showGraduated = mode == LayerRenderMode.GraduatedColor;
            lblClasses.Visible = showGraduated;
            classCountInput.Visible = showGraduated;
            lblRamp.Visible = rampCombo.Visible = showGraduated || stretch;

            hintLabel = new Label
            {
                Left = 20, Top = 142, Width = 415, Height = 68,
                ForeColor = Color.DimGray,
                Text = mode == LayerRenderMode.UniqueValue
                    ? "支持矢量分类字段与整型分类栅格；浮点栅格请改用“分级色彩”渲染。"
                    : mode == LayerRenderMode.GraduatedColor
                    ? "支持矢量数值字段与单波段栅格（浮点或整型），应用后自动刷新地图与图例。"
                    : stretch ? "按第一波段拉伸，默认黑白灰度，也可选择彩色色带。无数据像元透明。"
                    : "仅支持面状矢量图层（如研究区行政边界或区域多边形）。"
            };

            applyButton = new Button { Text = "应用渲染", Left = 250, Top = 224, Width = 90, Height = 32 };
            applyButton.Click += delegate { ApplySelectedRendering(); };
            Button closeButton = new Button { Text = "关闭", Left = 348, Top = 224, Width = 87, Height = 32, DialogResult = DialogResult.Cancel };
            CancelButton = closeButton;

            Controls.AddRange(new Control[] {
                lblLayer, layerCombo, lblField, fieldCombo,
                lblClasses, classCountInput, lblRamp, rampCombo,
                hintLabel, applyButton, closeButton
            });
        }

        /// <summary>
        /// 判断指定图层是否允许进入给定的渲染模式（如浮点栅格禁用唯一值、点密度仅限面要素）。
        /// </summary>
        internal static bool Supports(ILayer layer, LayerRenderMode mode)
        {
            IFeatureLayer vector = layer as IFeatureLayer;
            if (vector != null && vector.FeatureClass != null)
                return mode != LayerRenderMode.GrayscaleStretch &&
                    (mode != LayerRenderMode.DotDensity || vector.FeatureClass.ShapeType == esriGeometryType.esriGeometryPolygon);

            IRasterLayer raster = layer as IRasterLayer;
            return raster != null && raster.Raster != null && mode != LayerRenderMode.DotDensity &&
                (mode != LayerRenderMode.UniqueValue || IsIntegerRaster(raster.Raster));
        }

        private void PopulateEligibleLayers(ILayer preselected)
        {
            int selected = 0;
            for (int i = 0; map != null && i < map.LayerCount; i++)
            {
                ILayer layer = map.get_Layer(i);
                if (!Supports(layer, mode)) continue;
                if (layer == preselected) selected = layerCombo.Items.Count;
                string prefix = layer is IRasterLayer ? "[栅格] " : "[矢量] ";
                layerCombo.Items.Add(new LayerEntry { Layer = layer, Display = prefix + layer.Name });
            }
            if (layerCombo.Items.Count > 0)
            {
                applyButton.Enabled = true;
                layerCombo.SelectedIndex = selected;
            }
            else
            {
                applyButton.Enabled = false;
                hintLabel.ForeColor = Color.Firebrick;
                hintLabel.Text = mode == LayerRenderMode.DotDensity
                    ? "当前地图中没有面状矢量图层。请先加载行政区边界或运行中国生态敏感性分析生成边界 .shp 后再使用点密度渲染。"
                    : mode == LayerRenderMode.UniqueValue
                    ? "当前地图中没有可用的矢量图层或整型分类栅格（浮点栅格不可进入唯一值渲染，请使用“分级色彩”）。"
                    : mode == LayerRenderMode.GrayscaleStretch ? "请先加载栅格图层。"
                    : "当前地图中没有可渲染的矢量或栅格图层。";
            }
        }

        private void PopulateFieldsForSelectedLayer()
        {
            fieldCombo.Items.Clear();
            LayerEntry entry = layerCombo.SelectedItem as LayerEntry;
            if (entry == null)
            {
                return;
            }
            IRasterLayer rl = entry.Layer as IRasterLayer;
            if (rl != null)
            {
                fieldCombo.Items.Add("Band_1（栅格像元值）");
                fieldCombo.SelectedIndex = 0;
                fieldCombo.Enabled = false;
                applyButton.Enabled = true;
                return;
            }
            fieldCombo.Enabled = true;
            IFeatureLayer fl = entry.Layer as IFeatureLayer;
            bool numericOnly = mode != LayerRenderMode.UniqueValue;
            IFields fields = fl.FeatureClass.Fields;
            int preferredIndex = -1;
            for (int i = 0; i < fields.FieldCount; i++)
            {
                IField field = fields.get_Field(i);
                if (field.Type == esriFieldType.esriFieldTypeGeometry || field.Type == esriFieldType.esriFieldTypeBlob)
                {
                    continue;
                }
                bool isNumeric = field.Type == esriFieldType.esriFieldTypeSmallInteger
                    || field.Type == esriFieldType.esriFieldTypeInteger
                    || field.Type == esriFieldType.esriFieldTypeSingle
                    || field.Type == esriFieldType.esriFieldTypeDouble;
                if (numericOnly && !isNumeric)
                {
                    continue;
                }
                int idx = fieldCombo.Items.Add(field.Name);
                if (preferredIndex < 0 && field.Type != esriFieldType.esriFieldTypeOID)
                {
                    preferredIndex = idx;
                }
            }
            if (fieldCombo.Items.Count > 0)
            {
                fieldCombo.SelectedIndex = preferredIndex >= 0 ? preferredIndex : 0;
                applyButton.Enabled = true;
            }
            else
            {
                applyButton.Enabled = false;
                hintLabel.ForeColor = Color.Firebrick;
                hintLabel.Text = "该矢量图层缺少可用的" + (numericOnly ? "数值" : "") + "属性字段。";
            }
        }

        private void ApplySelectedRendering()
        {
            LayerEntry entry = layerCombo.SelectedItem as LayerEntry;
            if (entry == null)
            {
                return;
            }
            try
            {
                IFeatureLayer fl = entry.Layer as IFeatureLayer;
                IRasterLayer rl = entry.Layer as IRasterLayer;
                if (mode == LayerRenderMode.UniqueValue)
                {
                    if (fl != null)
                    {
                        ApplyVectorUnique(fl, Convert.ToString(fieldCombo.SelectedItem));
                    }
                    else if (rl != null)
                    {
                        ApplyIntegerRasterUnique(rl);
                    }
                }
                else if (mode == LayerRenderMode.GraduatedColor)
                {
                    int classes = (int)classCountInput.Value;
                    Color[] ramp = SelectedPalette();
                    if (fl != null)
                    {
                        ApplyVectorGraduated(fl, Convert.ToString(fieldCombo.SelectedItem), classes, ramp);
                    }
                    else if (rl != null)
                    {
                        ApplyRasterGraduated(rl, classes, ramp);
                    }
                }
                else if (mode == LayerRenderMode.GrayscaleStretch && rl != null)
                {
                    RasterAutoLoader.ApplyStretch(rl, SelectedPalette());
                }
                else if (mode == LayerRenderMode.DotDensity && fl != null)
                {
                    ApplyVectorDotDensity(fl, Convert.ToString(fieldCombo.SelectedItem));
                }

                if (refreshCallback != null)
                {
                    refreshCallback();
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "应用图层渲染失败：" + error.Message, "图层渲染", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private Color[] SelectedPalette()
        {
            if (rampCombo.SelectedIndex == 3) return new[] { Color.Black, Color.White };
            if (rampCombo.SelectedIndex == 1)
            {
                return new[] { Color.FromArgb(41, 76, 174), Color.FromArgb(72, 200, 218), Color.FromArgb(251, 226, 93), Color.FromArgb(192, 49, 51) };
            }
            if (rampCombo.SelectedIndex == 2)
            {
                return new[] { Color.FromArgb(34, 139, 72), Color.FromArgb(196, 214, 120), Color.FromArgb(170, 118, 66), Color.FromArgb(245, 245, 245) };
            }
            return new[] { Color.FromArgb(33, 128, 73), Color.FromArgb(143, 188, 84), Color.FromArgb(248, 224, 104), Color.FromArgb(241, 146, 57), Color.FromArgb(196, 48, 50) };
        }

        private void ApplyVectorUnique(IFeatureLayer fl, string fieldName)
        {
            int fieldIdx = fl.FeatureClass.FindField(fieldName);
            List<string> uniqueList = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            IFeatureCursor cursor = fl.FeatureClass.Search(null, false);
            try
            {
                IFeature feat;
                while ((feat = cursor.NextFeature()) != null)
                {
                    object raw = feat.get_Value(fieldIdx);
                    string val = raw == null || raw == DBNull.Value ? "<空值>" : Convert.ToString(raw, CultureInfo.InvariantCulture);
                    if (seen.Add(val))
                    {
                        uniqueList.Add(val);
                        if (uniqueList.Count > 200)
                        {
                            DialogResult confirm = MessageBox.Show(this,
                                "字段“" + fieldName + "”唯一值已超过 200 类，继续可能影响渲染速度。是否仅按前 200 类渲染？",
                                "类别过多提醒", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            if (confirm != DialogResult.Yes)
                            {
                                return;
                            }
                            break;
                        }
                    }
                }
            }
            finally
            {
                if (cursor != null) Marshal.FinalReleaseComObject(cursor);
            }

            IUniqueValueRenderer renderer = new UniqueValueRendererClass();
            renderer.FieldCount = 1;
            renderer.set_Field(0, fieldName);
            renderer.DefaultSymbol = CreateVectorSymbol(fl, Color.LightGray);
            renderer.UseDefaultSymbol = true;
            for (int i = 0; i < uniqueList.Count; i++)
            {
                renderer.AddValue(uniqueList[i], uniqueList[i], CreateVectorSymbol(fl, DistinctColor(i)));
            }
            ((IGeoFeatureLayer)fl).Renderer = (IFeatureRenderer)renderer;
        }

        private static void ApplyIntegerRasterUnique(IRasterLayer rl)
        {
            if (!IsIntegerRaster(rl.Raster))
            {
                throw new InvalidOperationException("浮点栅格禁止进入唯一值渲染，请改用“分级色彩”。");
            }
            // 无 VAT 的分类影像同样按实际像元值着色。
            List<long> vals = new List<long>(CategoryStatistics.Frequencies(rl.Raster).Keys);
            if (vals.Count == 0) throw new InvalidOperationException("栅格没有有效像元。");
            IRasterUniqueValueRenderer unique = new RasterUniqueValueRendererClass();
            IRasterRenderer rr = (IRasterRenderer)unique;
            rr.Raster = rl.Raster;
            rr.Update();
            unique.Field = "Value";
            unique.UseDefaultSymbol = false;
            unique.HeadingCount = 1;
            unique.set_Heading(0, "类别值");
            unique.set_ClassCount(0, vals.Count);
            for (int i = 0; i < vals.Count; i++)
            {
                ISimpleFillSymbol sym = new SimpleFillSymbolClass { Color = Rgb(DistinctColor(i)) };
                unique.AddValue(0, i, (double)vals[i]);
                unique.set_Symbol(0, i, (ISymbol)sym);
                unique.set_Label(0, i, vals[i].ToString(CultureInfo.InvariantCulture));
            }
            SetTransparentNoData(rr);
            rl.Renderer = rr;
        }

        private static void ApplyVectorGraduated(IFeatureLayer fl, string fieldName, int classes, Color[] palette)
        {
            int fieldIdx = fl.FeatureClass.FindField(fieldName);
            double minVal, maxVal;
            ReadFieldMinMax(fl.FeatureClass, fieldIdx, out minVal, out maxVal);
            if (maxVal <= minVal) maxVal = minVal + 1.0;

            IClassBreaksRenderer renderer = new ClassBreaksRendererClass();
            renderer.Field = fieldName;
            renderer.MinimumBreak = minVal;
            renderer.BreakCount = classes;
            for (int i = 0; i < classes; i++)
            {
                double upper = minVal + (maxVal - minVal) * (i + 1) / classes;
                renderer.set_Break(i, upper);
                renderer.set_Symbol(i, CreateVectorSymbol(fl, InterpolateColor(palette, classes <= 1 ? 0.0 : (double)i / (classes - 1))));
            }
            ((IGeoFeatureLayer)fl).Renderer = (IFeatureRenderer)renderer;
        }

        /// <summary>
        /// 为单波段栅格应用分级色彩渲染（缺失直方图时自动补算统计与直方图，NoData 设为透明）。
        /// </summary>
        internal static void ApplyRasterGraduated(IRasterLayer rl, int classes, Color[] palette)
        {
            IRasterBand band = ((IRasterBandCollection)rl.Raster).Item(0);
            bool hasStatistics;
            band.HasStatistics(out hasStatistics);
            if (!hasStatistics || band.Histogram == null) band.ComputeStatsAndHist();
            IRasterClassifyColorRampRenderer classify = new RasterClassifyColorRampRendererClass();
            IRasterRenderer renderer = (IRasterRenderer)classify;
            renderer.Raster = rl.Raster;
            classify.ClassCount = classes;
            renderer.Update();
            for (int i = 0; i < classes; i++)
            {
                ISimpleFillSymbol sym = new SimpleFillSymbolClass
                {
                    Color = Rgb(InterpolateColor(palette, classes <= 1 ? 0.0 : (double)i / (classes - 1)))
                };
                classify.set_Symbol(i, (ISymbol)sym);
            }
            renderer.Update();
            SetTransparentNoData(renderer);
            rl.Renderer = renderer;
        }

        private static void ApplyVectorDotDensity(IFeatureLayer fl, string fieldName)
        {
            if (fl.FeatureClass.ShapeType != esriGeometryType.esriGeometryPolygon)
                throw new InvalidOperationException("点密度渲染仅支持面图层。");
            int fieldIdx = fl.FeatureClass.FindField(fieldName);
            double minVal, maxVal;
            ReadFieldMinMax(fl.FeatureClass, fieldIdx, out minVal, out maxVal);
            IDotDensityRenderer renderer = new DotDensityRendererClass();
            IRendererFields rf = (IRendererFields)renderer;
            rf.ClearFields();
            rf.AddField(fieldName, fieldName);
            renderer.DotValue = maxVal <= 1.0 ? 1.0 : Math.Max(1.0, maxVal / 100.0);
            IDotDensityFillSymbol dot = new DotDensityFillSymbolClass
            {
                DotSize = 2,
                DotSpacing = 120,
                Color = Rgb(Color.FromArgb(196, 48, 50)),
                Outline = new SimpleLineSymbolClass { Width = 0.4, Color = Rgb(Color.DimGray) }
            };
            renderer.DotDensitySymbol = dot;
            renderer.CreateLegend();
            ((IGeoFeatureLayer)fl).Renderer = (IFeatureRenderer)renderer;
        }

        /// <summary>
        /// 判断栅格是否为整型（严格排除 PT_FLOAT / PT_DOUBLE 浮点像元，防止唯一值崩溃）。
        /// </summary>
        internal static bool IsIntegerRaster(IRaster raster)
        {
            try
            {
                IRasterProps props = (IRasterProps)raster;
                return props.IsInteger && props.PixelType != rstPixelType.PT_FLOAT && props.PixelType != rstPixelType.PT_DOUBLE;
            }
            catch (COMException)
            {
                return false;
            }
        }

        private static void ReadFieldMinMax(IFeatureClass fc, int fieldIdx, out double minVal, out double maxVal)
        {
            minVal = Double.MaxValue;
            maxVal = Double.MinValue;
            IFeatureCursor cursor = fc.Search(null, false);
            try
            {
                IFeature feat;
                while ((feat = cursor.NextFeature()) != null)
                {
                    object raw = feat.get_Value(fieldIdx);
                    if (raw == null || raw == DBNull.Value) continue;
                    double v = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                    if (v < minVal) minVal = v;
                    if (v > maxVal) maxVal = v;
                }
            }
            finally
            {
                if (cursor != null) Marshal.FinalReleaseComObject(cursor);
            }
            if (minVal == Double.MaxValue) { minVal = 0.0; maxVal = 1.0; }
        }

        private static ISymbol CreateVectorSymbol(IFeatureLayer fl, Color color)
        {
            if (fl.FeatureClass.ShapeType == esriGeometryType.esriGeometryPoint)
            {
                return (ISymbol)new SimpleMarkerSymbolClass { Style = esriSimpleMarkerStyle.esriSMSCircle, Size = 7, Color = Rgb(color) };
            }
            if (fl.FeatureClass.ShapeType == esriGeometryType.esriGeometryPolyline)
            {
                return (ISymbol)new SimpleLineSymbolClass { Width = 1.6, Color = Rgb(color) };
            }
            return (ISymbol)new SimpleFillSymbolClass
            {
                Color = Rgb(color),
                Outline = new SimpleLineSymbolClass { Width = 0.6, Color = Rgb(Color.FromArgb(90, 90, 90)) }
            };
        }

        private static Color DistinctColor(int index)
        {
            Color[] swatches = {
                Color.FromArgb(33, 128, 73), Color.FromArgb(65, 131, 215), Color.FromArgb(241, 146, 57),
                Color.FromArgb(196, 48, 50), Color.FromArgb(155, 89, 182), Color.FromArgb(248, 224, 104),
                Color.FromArgb(26, 188, 156), Color.FromArgb(143, 188, 84), Color.FromArgb(231, 76, 60),
                Color.FromArgb(52, 73, 94)
            };
            return swatches[index % swatches.Length];
        }

        private static Color InterpolateColor(Color[] stops, double t)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, t));
            double scaled = clamped * (stops.Length - 1);
            int i0 = (int)Math.Floor(scaled);
            int i1 = Math.Min(stops.Length - 1, i0 + 1);
            double f = scaled - i0;
            return Color.FromArgb(
                (int)Math.Round(stops[i0].R + (stops[i1].R - stops[i0].R) * f),
                (int)Math.Round(stops[i0].G + (stops[i1].G - stops[i0].G) * f),
                (int)Math.Round(stops[i0].B + (stops[i1].B - stops[i0].B) * f));
        }

        private static void SetTransparentNoData(IRasterRenderer renderer)
        {
            IRasterDisplayProps display = renderer as IRasterDisplayProps;
            if (display != null)
            {
                display.NoDataColor = (IColor)new RgbColorClass { NullColor = true };
            }
        }

        private static IColor Rgb(Color c)
        {
            return (IColor)new RgbColorClass { Red = c.R, Green = c.G, Blue = c.B, Transparency = 255 };
        }
    }
}
