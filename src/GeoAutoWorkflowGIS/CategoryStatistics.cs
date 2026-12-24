/* ============================================================================
 * 文件名：CategoryStatistics.cs
 * 【所属模块与职责】矢量与整型栅格分类统计引擎，计算各类别要素数/汇总值或像元数/占比/近似面积。
 * 【上游谁调用本文件】由 Form1.RunCategoryStatistics()（“查询与统计 → 分类统计与柱状图”）
 *   以及 Workflow\LayerRendererDialog.ApplyIntegerRasterUnique() 调用。
 * 【本文件向下调用谁】调用 ArcObjects Geodatabase/DataSourcesRaster 接口遍历要素或栅格像元块，
 *   并复用 LayerRendererDialog.IsIntegerRaster() 判断是否为整型栅格。
 * 【核心运行流程】1.矢量按分组字段游标累计数量与可选数值和 → 2.栅格优先读 VAT 属性表，无表则逐块扫像元
 *   → 3.投影坐标系下换算近似面积(km²) → 4.返回 DataTable 交由 TableViewDialog 展示表格与柱状图。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Data;
using System.Runtime.InteropServices;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;
using GeoAutoWorkflowGIS.Workflow;

namespace GeoAutoWorkflowGIS
{
    /// <summary>
    /// 矢量要素分类汇总与整型栅格像元频数统计静态工具类。
    /// </summary>
    internal static class CategoryStatistics
    {
        /// <summary>
        /// 按指定分组字段统计矢量要素数量，可选对数值字段累加求和。
        /// </summary>
        internal static DataTable Vector(IFeatureClass fc, string groupField, string valueField)
        {
            int group = fc.FindField(groupField);
            int value = string.IsNullOrEmpty(valueField) ? -1 : fc.FindField(valueField);
            DataTable table = new DataTable("分类统计");
            table.Columns.Add("分类值");
            table.Columns.Add("要素数", typeof(int));
            if (value >= 0) table.Columns.Add("汇总值", typeof(double));
            Dictionary<string, DataRow> rows = new Dictionary<string, DataRow>();
            IFeatureCursor cursor = fc.Search(null, true);
            try
            {
                IFeature feature;
                while ((feature = cursor.NextFeature()) != null)
                {
                    object raw = feature.get_Value(group);
                    string key = raw == null || raw == DBNull.Value ? "<空值>" : Convert.ToString(raw);
                    DataRow row;
                    if (!rows.TryGetValue(key, out row))
                    {
                        row = table.Rows.Add(key, 0);
                        if (value >= 0) row[2] = 0.0;
                        rows.Add(key, row);
                    }
                    row[1] = (int)row[1] + 1;
                    if (value < 0) continue;
                    object number = feature.get_Value(value);
                    if (number != null && number != DBNull.Value) row[2] = (double)row[2] + Convert.ToDouble(number);
                }
            }
            finally { Marshal.FinalReleaseComObject(cursor); }
            return table;
        }

        /// <summary>
        /// 统计整型栅格首波段各像元值出现频数（优先读属性表 VAT，缺失时分块扫描）。
        /// </summary>
        internal static SortedDictionary<long, long> Frequencies(IRaster raster)
        {
            if (!LayerRendererDialog.IsIntegerRaster(raster))
                throw new ArgumentException("分类统计仅支持整型栅格。");
            IRasterBand band = ((IRasterBandCollection)raster).Item(0);
            SortedDictionary<long, long> counts = new SortedDictionary<long, long>();
            bool hasTable;
            band.HasTable(out hasTable);
            if (hasTable && band.AttributeTable != null) ReadTable(band.AttributeTable, counts);
            if (counts.Count == 0) ReadBlocks(raster, counts);
            return counts;
        }

        /// <summary>
        /// 生成整型栅格分类统计表（像元值、像元数、占比%，投影坐标系附带近似面积 km²）。
        /// </summary>
        internal static DataTable Raster(IRaster raster)
        {
            SortedDictionary<long, long> counts = Frequencies(raster);
            IRasterProps props = (IRasterProps)raster;
            DataTable table = new DataTable("栅格分类统计");
            table.Columns.Add("像元值", typeof(long));
            table.Columns.Add("像元数", typeof(long));
            table.Columns.Add("占比(%)", typeof(double));
            IProjectedCoordinateSystem projection = props.SpatialReference as IProjectedCoordinateSystem;
            double cellArea = 0;
            if (projection != null)
            {
                IPnt cell = props.MeanCellSize();
                cellArea = Math.Abs(cell.X * cell.Y) * Math.Pow(projection.CoordinateUnit.MetersPerUnit / 1000, 2);
                table.Columns.Add("近似面积(km²)", typeof(double));
            }
            long total = 0;
            foreach (long n in counts.Values) total += n;
            foreach (KeyValuePair<long, long> pair in counts)
            {
                DataRow row = table.Rows.Add(pair.Key, pair.Value, Math.Round(pair.Value * 100.0 / total, 6));
                if (projection != null) row[3] = pair.Value * cellArea;
            }
            return table;
        }

        private static void ReadTable(ITable vat, IDictionary<long, long> counts)
        {
            int value = vat.FindField("Value"), count = vat.FindField("Count");
            if (value < 0 || count < 0) return;
            ICursor cursor = vat.Search(null, true);
            try
            {
                IRow row;
                while ((row = cursor.NextRow()) != null)
                {
                    long n = Convert.ToInt64(row.get_Value(count));
                    if (n > 0) counts[Convert.ToInt64(row.get_Value(value))] = n;
                }
            }
            finally { Marshal.FinalReleaseComObject(cursor); }
        }

        private static void ReadBlocks(IRaster raster, IDictionary<long, long> counts)
        {
            IRasterCursor cursor = ((IRaster2)raster).CreateCursorEx(null);
            try
            {
                do
                {
                    IPixelBlock3 block = (IPixelBlock3)cursor.PixelBlock;
                    Array values = (Array)block.get_PixelData(0);
                    // 掩膜值为 0 表示无数据，数值 0 本身可以是有效类别。
                    bool masked = block.HasNoData(0);
                    int width = block.Width, height = block.Height;
                    for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        if (masked && Convert.ToByte(block.GetNoDataMaskVal(0, x, y)) == 0) continue;
                        long key = Convert.ToInt64(values.GetValue(x, y));
                        long n;
                        counts.TryGetValue(key, out n);
                        counts[key] = n + 1;
                    }
                } while (cursor.Next());
            }
            finally { Marshal.FinalReleaseComObject(cursor); }
        }
    }
}
