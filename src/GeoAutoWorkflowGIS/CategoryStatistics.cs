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
    internal static class CategoryStatistics
    {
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
