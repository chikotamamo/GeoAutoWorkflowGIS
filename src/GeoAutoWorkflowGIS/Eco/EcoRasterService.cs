/* ============================================================================
 * 文件名：Eco\EcoRasterService.cs
 * 【所属模块与职责】桌面端生态敏感性栅格计算核心服务（纯 ArcObjects 实现，不依赖 Python），
 *   提供按面裁剪、5 级自定义重分类、多因子加权叠加与栅格极值读取；若无 Spatial Analyst 扩展许可，
 *   重分类与加权叠加自动无缝降级为 256×256 像元块（PixelBlock）原生算法。
 * 【上游谁调用本文件】由 EcoClipDialog、EcoReclassDialog、EcoWeightedOverlayDialog 的 Execute()/ReadRange() 调用。
 * 【本文件向下调用谁】在独立 STA 线程中调用 ArcObjects DataManagementTools.Clip、SpatialAnalystTools.Reclassify /
 *   WeightedSum，或在无许可时直接调用 RasterWorkspaceFactory / IRasterCursor / IRasterEdit 分块读写 GeoTIFF。
 * 【核心运行流程】1.校验输入输出路径与网格一致性 → 2.尝试检出 Spatial Analyst 许可运行标准 GP 工具
 *   → 3.无许可时回退为 256×256 分块像元运算 → 4.整型重分类结果关闭后构建 VAT 属性表以支持唯一值着色。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.esriSystem;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;
using ESRI.ArcGIS.Geoprocessor;
using Path = System.IO.Path;
using GP = ESRI.ArcGIS.Geoprocessor.Geoprocessor;
using SA = ESRI.ArcGIS.SpatialAnalystTools;

namespace GeoAutoWorkflowGIS.Eco
{
    internal class ReclassRule
    {
        public double Lower, Upper;
        public int NewValue;
        public string Meaning;
    }

    internal class WeightedFactorItem
    {
        public string RasterPath;
        public double Weight;
    }

    /// <summary>
    /// 桌面端生态敏感性栅格处理服务（裁剪 / 重分类 / 加权叠加 / 极值统计，含无许可像素块回退）。
    /// </summary>
    internal static class EcoRasterService
    {
        private const esriLicenseExtensionCode Spatial = esriLicenseExtensionCode.esriLicenseExtensionCodeSpatialAnalyst;
        private const float ScoreNoData = -9999f;

        /// <summary>
        /// 按矢量面边界几何裁剪栅格数据并输出为 GeoTIFF（独立 STA 线程执行防重入）。
        /// </summary>
        internal static void ClipRasterByMask(string rasterPath, string maskShpPath, string outputTifPath)
        {
            Prepare(outputTifPath, rasterPath);
            // 地图中的面要素还可能来自文件地理数据库，交由 GP 解析完整数据集路径。
            if (String.IsNullOrWhiteSpace(maskShpPath)) throw new ArgumentException("请选择面边界。");
            Execute(new ESRI.ArcGIS.DataManagementTools.Clip(rasterPath, "#", outputTifPath)
            {
                in_template_dataset = maskShpPath,
                clipping_geometry = "ClippingGeometry",
                maintain_clipping_extent = "NO_MAINTAIN_EXTENT"
            }, outputTifPath);
        }

        private static void Prepare(string output, params string[] inputs)
        {
            if (!String.Equals(Path.GetExtension(output), ".tif", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择输出 .tif 文件。");
            foreach (string file in inputs)
            {
                if (!File.Exists(file)) throw new FileNotFoundException("找不到输入文件：" + file);
                if (String.Equals(Path.GetFullPath(file), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("输出不能覆盖输入文件。");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        }

        private static void Execute(IGPProcess tool, string output)
        {
            // GP 自带消息循环。与地图 ActiveX 控件隔离，避免导出栅格时重入地图窗口。
            Exception failure = null;
            Thread thread = new Thread(delegate()
            {
                try { RunTool(tool, output); }
                catch (Exception error) { failure = error; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw new InvalidOperationException(failure.Message, failure);
        }

        private static void RunTool(IGPProcess tool, string output)
        {
            GP gp = new GP { OverwriteOutput = true, AddOutputsToMap = false };
            object result = null;
            try
            {
                result = gp.Execute(tool, null);
                if (!File.Exists(output)) throw new IOException("未生成输出文件。");
            }
            catch (Exception error)
            {
                object severity = null;
                throw new InvalidOperationException(error.Message + "\n" + gp.GetMessages(ref severity), error);
            }
            finally { Release(result); }
        }

        // 只归还本次检出的许可。工具执行错误需提示用户，不能误报为无许可。
        private static bool RunSpatial(bool forceFallback, Action run)
        {
            if (forceFallback) return false;
            IAoInitialize ao = null;
            bool acquired = false;
            try
            {
                try
                {
                    ao = new AoInitializeClass();
                    if (!ao.IsExtensionCheckedOut(Spatial))
                    {
                        if (ao.IsExtensionCodeAvailable(ao.InitializedProduct(), Spatial) != esriLicenseStatus.esriLicenseAvailable)
                            return false;
                        acquired = ao.CheckOutExtension(Spatial) == esriLicenseStatus.esriLicenseCheckedOut;
                        if (!acquired) return false;
                    }
                }
                catch (COMException) { return false; }
                run();
                return true;
            }
            finally
            {
                try { if (acquired) ao.CheckInExtension(Spatial); }
                finally { Release(ao); }
            }
        }

        /// <summary>
        /// 根据最小/最大值等间距生成默认 5 级敏感性重分类规则（1 极低敏感 ～ 5 高敏感）。
        /// </summary>
        internal static List<ReclassRule> BuildDefaultFiveClassRules(double minVal, double maxVal, bool isFinalResult)
        {
            string[] labels = { "极低敏感", "低敏感", "中敏感", "中高敏感", "高敏感" };
            var rules = new List<ReclassRule>();
            double step = (maxVal - minVal) / 5;
            for (int i = 0; i < 5; i++)
                rules.Add(new ReclassRule { Lower = minVal + step * i, Upper = i == 4 ? maxVal : minVal + step * (i + 1),
                    NewValue = i + 1, Meaning = labels[i] });
            return rules;
        }

        private static bool Finite(double value)
        {
            return !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        /// <summary>
        /// 将连续或分类栅格按区间规则重分类为 1–5 整型等级（优先 Spatial Analyst，无许可回退像元块算法）。
        /// </summary>
        internal static void ReclassifyRaster(string inputTifPath, IList<ReclassRule> rules, string outputTifPath,
            bool forcePixelBlockFallback = false)
        {
            if (rules == null || rules.Count == 0 || rules.Any(r => r == null || !Finite(r.Lower) || !Finite(r.Upper)
                || r.Lower > r.Upper || r.NewValue < 1 || r.NewValue > 5))
                throw new ArgumentException("每行下限应小于等于上限，新值限 1–5。");
            var ordered = rules.OrderBy(r => r.Lower).ToList();
            for (int i = 1; i < ordered.Count; i++)
                if (ordered[i].Lower < ordered[i - 1].Upper) throw new ArgumentException("区间不能重叠，可共用端点。");
            Prepare(outputTifPath, inputTifPath);
            // 常量栅格的五个默认区间相同，公共端点只映射一次。
            var ranges = ordered.GroupBy(r => new { r.Lower, r.Upper }).Select(g => g.First());
            string remap = String.Join(";", ranges.Select(r => String.Format(CultureInfo.InvariantCulture,
                "{0:R} {1:R} {2}", r.Lower, r.Upper, r.NewValue)));
            if (RunSpatial(forcePixelBlockFallback, delegate
            {
                Execute(new SA.Reclassify(inputTifPath, "Value", remap, outputTifPath) { missing_values = "NODATA" }, outputTifPath);
            })) return;

            // 与 Reclassify 一样，公共端点归前一区间。0 专用于 NoData。
            Process(new[] { inputTifPath }, outputTifPath, false, delegate(double[] values)
            {
                foreach (var rule in ordered)
                    if (values[0] >= rule.Lower && values[0] <= rule.Upper) return rule.NewValue;
                return 0;
            });
        }

        /// <summary>
        /// 对至少两个同网格因子栅格执行权重和=1 的加权叠加，输出浮点敏感性得分栅格。
        /// </summary>
        internal static void WeightedOverlayRasters(IList<WeightedFactorItem> items, string outputTifPath,
            bool forcePixelBlockFallback = false)
        {
            if (items == null || items.Count < 2 || items.Any(i => i == null || !Finite(i.Weight) || i.Weight < 0)
                || Math.Abs(items.Sum(i => i.Weight) - 1.0) > 1e-4)
                throw new ArgumentException("请至少选择两个因子，权重应非负且总和为 1（允许误差 0.0001）。");
            string[] paths = items.Select(i => i.RasterPath).ToArray();
            Prepare(outputTifPath, paths);
            if (RunSpatial(forcePixelBlockFallback, delegate
            {
                string table = String.Join(";", items.Select(i => String.Format(CultureInfo.InvariantCulture,
                    "'{0}' Value {1:R}", i.RasterPath, i.Weight)));
                Execute(new SA.WeightedSum(table, outputTifPath), outputTifPath);
            })) return;

            Process(paths, outputTifPath, true, delegate(double[] values)
            {
                double score = 0;
                for (int i = 0; i < values.Length; i++) score += values[i] * items[i].Weight;
                return score;
            });
        }

        /// <summary>
        /// 分块扫描单波段栅格全部有效像元，返回 [最小值, 最大值] 用于生成默认分级表。
        /// </summary>
        internal static double[] ReadRasterMinMax(string tifPath)
        {
            double min = Double.PositiveInfinity, max = Double.NegativeInfinity;
            Process(new[] { tifPath }, null, false, delegate(double[] values)
            {
                min = Math.Min(min, values[0]);
                max = Math.Max(max, values[0]);
                return 0;
            });
            if (min > max) throw new ArgumentException("输入栅格没有有效像元。");
            return new[] { min, max };
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }

        // 按创建的逆序释放本次打开的对象，不强制释放地图可能共用的工作空间。
        private sealed class ComScope : IDisposable
        {
            private readonly Stack<object> objects = new Stack<object>();
            public T Add<T>(T value) { objects.Push(value); return value; }
            public void Dispose() { while (objects.Count > 0) Release(objects.Pop()); }
        }

        private static IRasterWorkspace2 OpenWorkspace(ComScope scope, string file)
        {
            IWorkspaceFactory factory = scope.Add<IWorkspaceFactory>(new RasterWorkspaceFactoryClass());
            return (IRasterWorkspace2)scope.Add(factory.OpenFromFile(Path.GetDirectoryName(Path.GetFullPath(file)), 0));
        }

        private static IRaster CreateOutput(ComScope scope, IRasterProps grid, string file, bool score)
        {
            IRasterWorkspace2 workspace = OpenWorkspace(scope, file);
            string name = Path.GetFileName(file);
            if (File.Exists(file)) ((IDataset)scope.Add(workspace.OpenRasterDataset(name))).Delete();
            IEnvelope extent = scope.Add(grid.Extent);
            IPnt size = scope.Add(grid.MeanCellSize());
            IRasterDataset dataset = scope.Add(workspace.CreateRasterDataset(name, "TIFF", scope.Add(extent.LowerLeft),
                grid.Width, grid.Height, size.X, size.Y, 1, score ? rstPixelType.PT_FLOAT : rstPixelType.PT_UCHAR,
                scope.Add(grid.SpatialReference), true));
            IRasterBand band = scope.Add(((IRasterBandCollection)dataset).Item(0));
            ((IRasterProps)band).NoDataValue = score ? (object)ScoreNoData : (byte)0;
            return scope.Add(dataset.CreateDefaultRaster());
        }

        private static void CheckGrid(ComScope scope, IRasterProps first, IRasterProps other)
        {
            IEnvelope a = scope.Add(first.Extent), b = scope.Add(other.Extent);
            IClone sr = (IClone)scope.Add(first.SpatialReference);
            if (first.Width != other.Width || first.Height != other.Height ||
                !sr.IsEqual((IClone)scope.Add(other.SpatialReference)) ||
                Math.Abs(a.XMin - b.XMin) > 1e-8 || Math.Abs(a.YMin - b.YMin) > 1e-8 ||
                Math.Abs(a.XMax - b.XMax) > 1e-8 || Math.Abs(a.YMax - b.YMax) > 1e-8)
                throw new ArgumentException("请先统一栅格坐标系、范围、行列数和像元大小。");
        }

        // 以第一幅栅格的游标决定每块的实际大小，其余因子读取相同窗口。
        private static void Process(string[] files, string output, bool score, Func<double[], double> calculate)
        {
            using (var scope = new ComScope())
            {
                IRaster[] inputs = new IRaster[files.Length];
                for (int i = 0; i < files.Length; i++)
                {
                    var dataset = scope.Add(OpenWorkspace(scope, files[i]).OpenRasterDataset(Path.GetFileName(files[i])));
                    inputs[i] = scope.Add(dataset.CreateDefaultRaster());
                    if (((IRasterBandCollection)inputs[i]).Count != 1) throw new ArgumentException("请选择单波段生态因子。");
                    if (i > 0) CheckGrid(scope, (IRasterProps)inputs[0], (IRasterProps)inputs[i]);
                }
                IRaster target = output == null ? null : CreateOutput(scope, (IRasterProps)inputs[0], output, score);
                IPnt size = scope.Add<IPnt>(new PntClass());
                size.SetCoords(256, 256);
                IRasterCursor cursor = scope.Add(((IRaster2)inputs[0]).CreateCursorEx(size));
                do
                {
                    using (var block = new ComScope())
                    {
                        IPnt origin = block.Add(cursor.TopLeft);
                        var sources = new IPixelBlock3[files.Length];
                        sources[0] = (IPixelBlock3)block.Add(cursor.PixelBlock);
                        IPnt window = block.Add<IPnt>(new PntClass());
                        window.SetCoords(sources[0].Width, sources[0].Height);
                        for (int i = 1; i < files.Length; i++)
                        {
                            var pixels = block.Add(inputs[i].CreatePixelBlock(window));
                            inputs[i].Read(origin, pixels);
                            sources[i] = (IPixelBlock3)pixels;
                        }
                        var dest = target == null ? null : (IPixelBlock3)block.Add(target.CreatePixelBlock(window));
                        CalculateBlock(sources, dest, score, calculate);
                        if (target != null) ((IRasterEdit)target).Write(origin, (IPixelBlock)dest);
                    }
                } while (cursor.Next());
                if (target != null) ((IRasterEdit)target).Refresh();
            }
            if (output != null && !score)
            {
                // TIFF 写完关闭后再建属性表，使无扩展许可的结果也能按整数唯一值渲染。
                using (var scope = new ComScope())
                {
                    var dataset = scope.Add(OpenWorkspace(scope, output).OpenRasterDataset(Path.GetFileName(output)));
                    ((IRasterDatasetEdit2)dataset).BuildAttributeTable();
                }
            }
        }

        private static void CalculateBlock(IPixelBlock3[] sources, IPixelBlock3 dest, bool score, Func<double[], double> calculate)
        {
            int width = sources[0].Width, height = sources[0].Height;
            var data = sources.Select(b => (System.Array)b.get_PixelData(0)).ToArray();
            double[] values = new double[sources.Length];
            byte[,] classes = dest != null && !score ? new byte[width, height] : null;
            float[,] scores = score ? new float[width, height] : null;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool valid = true;
                for (int i = 0; i < sources.Length; i++)
                {
                    values[i] = Convert.ToDouble(data[i].GetValue(x, y));
                    if (Convert.ToByte(sources[i].GetNoDataMaskVal(0, x, y)) == 0 || !Finite(values[i]))
                    {
                        valid = false;
                        break;
                    }
                }
                double result = valid ? calculate(values) : 0;
                if (score) scores[x, y] = valid ? (float)result : ScoreNoData;
                else if (classes != null) classes[x, y] = (byte)result;
            }
            if (dest != null) dest.set_PixelData(0, score ? (object)scores : classes);
        }
    }
}
