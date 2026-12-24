/* ============================================================================
 * 文件名：Workflow\RasterAutoLoader.cs
 * 【所属模块与职责】工作流与生态分析结果自动回图器，按结果描述中的 RenderHint（categorical / graduated /
 *   ndvi / continuous / multiband）与 Role 自动配好 ArcObjects 色带、图例标签、透明 NoData 与研究区空心红框边界。
 * 【上游谁调用本文件】由 Form1.LoadEcoResult()、Form1.ApplyDemoStartup()，以及 ChinaEcoWorkbenchForm /
 *   WorkflowWorkbenchForm 通过回调委托调用；ApplyStretch() 亦被 LayerRendererDialog 复用。
 * 【本文件向下调用谁】调用 ArcObjects AxMapControl / AxTOCControl / RasterLayerClass / 各类 RasterRenderer；
 *   graduated 模式调用 LayerRendererDialog.ApplyRasterGraduated()；加载完成后回调 Form1.SyncWorkflowOverview() 同步鹰眼。
 * 【核心运行流程】1.按扩展名分离矢量边界 .shp 与栅格 .tif → 2.为每个栅格按 RenderHint/Role 构建最佳渲染器
 *   → 3.逆序压入主图确保主结果与边界框位于最顶层 → 4.缩放至主结果范围并刷新地图、目录与鹰眼。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Controls;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;
using ESRI.ArcGIS.esriSystem;

namespace GeoAutoWorkflowGIS.Workflow
{
    public sealed class RasterLoadResult
    {
        public IList<IRasterLayer> LoadedLayers { get; private set; }
        public IList<string> Warnings { get; private set; }

        internal RasterLoadResult(List<IRasterLayer> layers, List<string> warnings)
        {
            LoadedLayers = layers.AsReadOnly();
            Warnings = warnings.AsReadOnly();
        }
    }

    /// <summary>
    /// 自动化结果图层加载与智能符号化器（兼容生态四步法、手动批处理与中国五因子 V2 成果）。
    /// </summary>
    public sealed class RasterAutoLoader
    {
        private static readonly Color[] FiveClasses = {
            Color.FromArgb(33, 128, 73), Color.FromArgb(143, 188, 84), Color.FromArgb(248, 224, 104),
            Color.FromArgb(241, 146, 57), Color.FromArgb(196, 48, 50)
        };
        private static readonly Color[] AspectClasses = {
            Color.Silver, Color.RoyalBlue, Color.SteelBlue, Color.DeepSkyBlue, Color.Teal, Color.SeaGreen,
            Color.OliveDrab, Color.YellowGreen, Color.Gold, Color.DarkOrange, Color.Coral, Color.IndianRed,
            Color.Crimson, Color.MediumVioletRed, Color.DarkOrchid, Color.SlateBlue, Color.Indigo
        };
        private static readonly Color[] CoverClasses = {
            Color.Gold, Color.ForestGreen, Color.Olive, Color.YellowGreen, Color.RoyalBlue,
            Color.LightCyan, Color.Sienna, Color.DimGray, Color.MediumPurple
        };
        private static readonly string[] CoverLabels = {
            "农田", "森林", "灌木", "草原", "水域", "冰雪", "裸地", "不透水面", "湿地"
        };
        private static readonly Color[] NdviColors = {
            Color.FromArgb(182, 43, 38), Color.FromArgb(253, 226, 116), Color.FromArgb(23, 111, 65)
        };
        private static readonly Color[] ContinuousColors = {
            Color.FromArgb(41, 76, 174), Color.FromArgb(72, 200, 218),
            Color.FromArgb(251, 226, 93), Color.FromArgb(192, 49, 51)
        };

        private readonly AxMapControl mapControl;
        private readonly AxTOCControl tocControl;
        private readonly Action syncOverview;

        public RasterAutoLoader(AxMapControl mapControl, AxTOCControl tocControl = null,
            Action syncOverviewCallback = null)
        {
            if (mapControl == null)
            {
                throw new ArgumentNullException("mapControl");
            }
            this.mapControl = mapControl;
            this.tocControl = tocControl;
            syncOverview = syncOverviewCallback;
        }

        /// <summary>Call on the WinForms UI thread after binding the ArcGIS runtime.</summary>
        public RasterLoadResult LoadWorkflowLayers(IList<WorkflowLayerOutput> layers, bool clearExisting)
        {
            if (layers == null)
            {
                throw new ArgumentNullException("layers");
            }
            List<IRasterLayer> prepared = new List<IRasterLayer>();
            List<WorkflowLayerOutput> boundaries = new List<WorkflowLayerOutput>();
            List<string> warnings = new List<string>();
            foreach (WorkflowLayerOutput item in layers)
            {
                if (item == null || String.IsNullOrWhiteSpace(item.Path) || !File.Exists(item.Path))
                {
                    warnings.Add("Layer file unavailable: " + (item == null ? "(null)" : item.Path));
                    continue;
                }
                if (IsShapefile(item.Path))
                {
                    boundaries.Add(item);
                    continue;
                }
                if (!IsGeoTiff(item.Path))
                {
                    warnings.Add("GeoTIFF unavailable: " + item.Path);
                    continue;
                }
                try
                {
                    IRasterLayer layer = new RasterLayerClass();
                    layer.CreateFromFilePath(item.Path);
                    if (!layer.Valid)
                    {
                        warnings.Add("Invalid raster layer: " + item.Path);
                        continue;
                    }
                    layer.Name = String.IsNullOrEmpty(item.Name) ? System.IO.Path.GetFileNameWithoutExtension(item.Path) : item.Name;
                    SetRenderer(layer, item, warnings);
                    prepared.Add(layer);
                }
                catch (Exception error)
                {
                    warnings.Add(item.Path + ": " + error.Message);
                }
            }
            if (prepared.Count == 0 && boundaries.Count == 0)
            {
                return new RasterLoadResult(prepared, warnings);
            }
            if (clearExisting)
            {
                mapControl.ClearLayers();
            }
            List<IRasterLayer> loaded = new List<IRasterLayer>();
            // Add rasters in reverse so the first primary result sits near the top.
            for (int index = prepared.Count - 1; index >= 0; index--)
            {
                IRasterLayer layer = prepared[index];
                try
                {
                    mapControl.AddLayer(layer, 0);
                    loaded.Insert(0, layer);
                }
                catch (Exception error)
                {
                    warnings.Add(layer.Name + ": " + error.Message);
                }
            }
            // Add boundary shapefiles on top with hollow red outline symbology.
            for (int index = boundaries.Count - 1; index >= 0; index--)
            {
                TryAddBoundaryShapefile(boundaries[index], warnings);
            }
            if (loaded.Count > 0)
            {
                try
                {
                    IEnvelope area = loaded[0].AreaOfInterest;
                    if (area != null && !area.IsEmpty)
                    {
                        IEnvelope extent = (IEnvelope)((IClone)area).Clone();
                        if (extent.SpatialReference != null && mapControl.SpatialReference != null)
                        {
                            extent.Project(mapControl.SpatialReference);
                        }
                        mapControl.Extent = extent;
                    }
                }
                catch (Exception error)
                {
                    warnings.Add("Unable to zoom to the primary output: " + error.Message);
                }
            }
            mapControl.ActiveView.Refresh();
            if (tocControl != null)
            {
                tocControl.Update();
            }
            if (syncOverview != null)
            {
                syncOverview();
            }
            return new RasterLoadResult(loaded, warnings);
        }

        private void TryAddBoundaryShapefile(WorkflowLayerOutput item, List<string> warnings)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(item.Path);
                string file = System.IO.Path.GetFileName(item.Path);
                mapControl.AddShapeFile(dir, file);
                if (mapControl.LayerCount > 0)
                {
                    IGeoFeatureLayer geo = mapControl.get_Layer(0) as IGeoFeatureLayer;
                    if (geo != null)
                    {
                        geo.Name = String.IsNullOrEmpty(item.Name) ? "研究区边界" : item.Name;
                        ISimpleLineSymbol outline = new SimpleLineSymbolClass();
                        outline.Color = Rgb(Color.FromArgb(215, 38, 45));
                        outline.Width = 2.0;
                        ISimpleFillSymbol fill = new SimpleFillSymbolClass();
                        fill.Style = esriSimpleFillStyle.esriSFSHollow;
                        fill.Outline = outline;
                        ISimpleRenderer simple = new SimpleRendererClass();
                        simple.Symbol = (ISymbol)fill;
                        geo.Renderer = (IFeatureRenderer)simple;
                    }
                }
            }
            catch (Exception error)
            {
                warnings.Add(item.Path + ": " + error.Message);
            }
        }

        private static bool IsShapefile(string path)
        {
            return String.Equals(System.IO.Path.GetExtension(path), ".shp", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsGeoTiff(string path)
        {
            string extension = System.IO.Path.GetExtension(path);
            return String.Equals(extension, ".tif", StringComparison.OrdinalIgnoreCase)
                || String.Equals(extension, ".tiff", StringComparison.OrdinalIgnoreCase);
        }

        private static void SetRenderer(IRasterLayer layer, WorkflowLayerOutput item, List<string> warnings)
        {
            string hint = (item.RenderHint ?? "").ToLowerInvariant();
            if (hint == "graduated")
            {
                LayerRendererDialog.ApplyRasterGraduated(layer, 5, FiveClasses);
                return;
            }
            if (hint == "multiband" || (hint != "categorical" && hint != "ndvi" && hint != "continuous" && hint != "aspect"))
            {
                return;
            }
            Color[] colors = hint == "ndvi" ? NdviColors : ContinuousColors;
            if (hint == "categorical" && LayerRendererDialog.IsIntegerRaster(layer.Raster))
            {
                string role = (item.Role ?? "").ToLowerInvariant();
                colors = role == "aspect_reclass_17" ? AspectClasses
                    : role == "landcover_classes" ? CoverClasses : FiveClasses;
                try
                {
                    IRasterRenderer unique = CreateUniqueRenderer(layer.Raster, colors, role, item.ClassLabels);
                    if (unique != null)
                    {
                        layer.Renderer = unique;
                        return;
                    }
                }
                catch (Exception error)
                {
                    warnings.Add(layer.Name + "：唯一值渲染不可用。" + error.Message);
                }
                try
                {
                    IRasterClassifyColorRampRenderer classes = new RasterClassifyColorRampRendererClass();
                    IRasterRenderer renderer = (IRasterRenderer)classes;
                    renderer.Raster = layer.Raster;
                    classes.ClassCount = colors.Length;
                    renderer.Update();
                    classes.set_Break(0, 0.5);
                    for (int index = 0; index < colors.Length; index++)
                    {
                        int value = index + 1;
                        classes.set_Break(value, value + 0.5);
                        ISimpleFillSymbol symbol = new SimpleFillSymbolClass();
                        symbol.Color = Rgb(colors[index]);
                        classes.set_Symbol(index, (ISymbol)symbol);
                        classes.set_Label(index, ClassLabel(role, value, item.ClassLabels));
                    }
                    renderer.Update();
                    SetTransparentNoData(renderer);
                    layer.Renderer = renderer;
                    return;
                }
                catch (Exception error)
                {
                    warnings.Add(layer.Name + "：离散分级不可用，尝试拉伸渲染。" + error.Message);
                }
            }
            try
            {
                ApplyStretch(layer, colors);
            }
            catch (Exception error)
            {
                warnings.Add(layer.Name + ": retained default symbology. " + error.Message);
            }
        }

        /// <summary>
        /// 按传入色带为单波段栅格应用 CIELab 拉伸渲染，并将 NoData 像元设为透明。
        /// </summary>
        internal static void ApplyStretch(IRasterLayer layer, Color[] colors)
        {
            IRasterStretchColorRampRenderer stretch = new RasterStretchColorRampRendererClass();
            IRasterRenderer renderer = (IRasterRenderer)stretch;
            renderer.Raster = layer.Raster;
            stretch.BandIndex = 0;
            stretch.ColorRamp = ColorRamp(colors);
            renderer.Update();
            SetTransparentNoData(renderer);
            layer.Renderer = renderer;
        }

        private static IRasterRenderer CreateUniqueRenderer(IRaster raster, Color[] colors, string role, string[] labels)
        {
            IRasterBandCollection bands = (IRasterBandCollection)raster;
            IRasterBand band = bands.Item(0);
            bool hasTable;
            band.HasTable(out hasTable);
            if (!hasTable)
            {
                return null;
            }
            ITable table = band.AttributeTable;
            int valueIndex = table == null ? -1 : table.FindField("Value");
            if (valueIndex < 0)
            {
                return null;
            }
            IRasterUniqueValueRenderer unique = new RasterUniqueValueRendererClass();
            IRasterRenderer renderer = (IRasterRenderer)unique;
            renderer.Raster = raster;
            renderer.Update();
            unique.Field = table.Fields.get_Field(valueIndex).Name;
            unique.UseDefaultSymbol = false;
            unique.HeadingCount = 1;
            unique.set_Heading(0, "类别");
            unique.set_ClassCount(0, colors.Length);
            for (int index = 0; index < colors.Length; index++)
            {
                int value = index + 1;
                ISimpleFillSymbol symbol = new SimpleFillSymbolClass();
                symbol.Color = Rgb(colors[index]);
                unique.AddValue(0, index, value);
                unique.set_Symbol(0, index, (ISymbol)symbol);
                unique.set_Label(0, index, ClassLabel(role, value, labels));
            }
            SetTransparentNoData(renderer);
            return renderer;
        }

        private static string ClassLabel(string role, int value, string[] labels)
        {
            if (labels != null && value <= labels.Length && !String.IsNullOrWhiteSpace(labels[value - 1]))
                return value + " 级（" + labels[value - 1] + "）";
            if (role == "sensitivity_class" || role.EndsWith("_class"))
            {
                string[] levels = { "极低敏感", "低敏感", "中敏感", "中高敏感", "高敏感" };
                if (value >= 1 && value <= levels.Length)
                {
                    return value.ToString(CultureInfo.InvariantCulture) + " 级（" + levels[value - 1] + "）";
                }
            }
            if (role == "landcover_classes")
            {
                return CoverLabels[value - 1];
            }
            if (role == "aspect_reclass_17")
            {
                return value == 1 ? "平地" : String.Format(CultureInfo.InvariantCulture,
                    "{0:g}°–{1:g}°", (value - 2) * 22.5, (value - 1) * 22.5);
            }
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static IColorRamp ColorRamp(Color[] colors)
        {
            IMultiPartColorRamp multipart = new MultiPartColorRampClass();
            for (int index = 0; index < colors.Length - 1; index++)
            {
                IAlgorithmicColorRamp segment = new AlgorithmicColorRampClass();
                segment.FromColor = Rgb(colors[index]);
                segment.ToColor = Rgb(colors[index + 1]);
                segment.Algorithm = esriColorRampAlgorithm.esriCIELabAlgorithm;
                segment.Size = 64;
                multipart.AddRamp((IColorRamp)segment);
            }
            multipart.Size = 256;
            bool created;
            multipart.CreateRamp(out created);
            if (!created)
            {
                throw new InvalidOperationException("ArcObjects could not construct the color ramp.");
            }
            return (IColorRamp)multipart;
        }

        private static void SetTransparentNoData(IRasterRenderer renderer)
        {
            IRasterDisplayProps display = renderer as IRasterDisplayProps;
            if (display != null)
            {
                IRgbColor transparent = new RgbColorClass { NullColor = true };
                display.NoDataColor = (IColor)transparent;
            }
        }

        private static IColor Rgb(Color color)
        {
            IRgbColor rgb = new RgbColorClass { Red = color.R, Green = color.G, Blue = color.B, Transparency = 255 };
            return (IColor)rgb;
        }
    }
}
