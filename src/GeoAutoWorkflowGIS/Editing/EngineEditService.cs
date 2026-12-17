using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Controls;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;

namespace GeoAutoWorkflowGIS.Editing
{
    internal sealed class EngineEditService
    {
        // EngineEditor 是 ArcObjects 单例，目标层与任务始终从工具栏共用的编辑器读取。
        private readonly IEngineEditor editor = new EngineEditorClass();
        private IEngineEditLayers Layers { get { return (IEngineEditLayers)editor; } }
        public bool Editing { get { return editor.EditState == esriEngineEditState.esriEngineStateEditing; } }
        public bool CanStart { get { return editor.EditState == esriEngineEditState.esriEngineStateNotEditing; } }

        public void Start(IMap map, ILayer preferred)
        {
            if (!CanStart) return;
            IFeatureLayer first = null;
            for (int i = 0; i < map.LayerCount; i++)
            {
                IFeatureLayer layer = map.get_Layer(i) as IFeatureLayer;
                if (layer == null || layer.FeatureClass == null || !layer.Valid) continue;
                if (first == null) first = layer;
                if (layer == preferred) { first = layer; break; }
            }
            if (first == null) throw new InvalidOperationException("请先加载可编辑的矢量图层。");
            editor.StartEditing(((IDataset)first.FeatureClass).Workspace, map);
            try
            {
                if (!Layers.IsEditable(first)) throw new InvalidOperationException("当前图层不可编辑。");
                Layers.SetTargetLayer(first, 0);
                editor.EnableUndoRedo(true);
            }
            catch
            {
                editor.StopEditing(false);
                throw;
            }
        }

        private IFeatureLayer Target()
        {
            if (!Editing || Layers.TargetLayer == null || !Layers.IsEditable(Layers.TargetLayer))
                throw new InvalidOperationException("请开始编辑并指定可编辑的目标层。");
            return Layers.TargetLayer;
        }

        public void SetSketchTask(bool modify)
        {
            IFeatureLayer layer = Target();
            if (modify && ((IFeatureSelection)layer).SelectionSet.Count != 1)
                throw new InvalidOperationException("请在目标图层中选中一个要素后再编辑节点。");
            string name = modify ? "ControlToolsEditing_ModifyFeatureTask" : "ControlToolsEditing_CreateNewFeatureTask";
            editor.CurrentTask = editor.GetTaskByUniqueName(name);
            if (!modify) ((IEngineEditSketch)editor).GeometryType = layer.FeatureClass.ShapeType;
        }

        private static List<int> Selection(IFeatureLayer layer)
        {
            List<int> ids = new List<int>();
            IEnumIDs selected = ((IFeatureSelection)layer).SelectionSet.IDs;
            try
            {
                int id;
                while ((id = selected.Next()) >= 0) ids.Add(id);
            }
            finally { Marshal.FinalReleaseComObject(selected); }
            if (ids.Count == 0) throw new InvalidOperationException("请先在目标图层中选择要素。");
            return ids;
        }

        internal void Operation(string title, Action change)
        {
            editor.StartOperation();
            try
            {
                change();
                editor.StopOperation(title);
            }
            catch
            {
                editor.AbortOperation();
                throw;
            }
        }

        public void Merge()
        {
            IFeatureLayer layer = Target();
            IFeatureClass fc = layer.FeatureClass;
            List<int> ids = Selection(layer);
            if (ids.Count < 2 || (fc.ShapeType != esriGeometryType.esriGeometryPolygon &&
                                  fc.ShapeType != esriGeometryType.esriGeometryPolyline))
                throw new InvalidOperationException("请在同一线或面图层中至少选择两个要素。");

            IFeature keep = fc.GetFeature(ids[0]);
            Operation("合并选中要素", delegate
            {
                IGeometry merged = keep.ShapeCopy;
                for (int i = 1; i < ids.Count; i++)
                    merged = ((ITopologicalOperator)merged).Union(fc.GetFeature(ids[i]).ShapeCopy);
                keep.Shape = merged;
                keep.Store();
                for (int i = 1; i < ids.Count; i++) fc.GetFeature(ids[i]).Delete();
            });
            ((IFeatureSelection)layer).Clear();
            ((IFeatureSelection)layer).Add(keep);
        }

        public void Delete()
        {
            IFeatureLayer layer = Target();
            List<int> ids = Selection(layer);
            Operation("删除选中要素", delegate
            {
                foreach (int id in ids) layer.FeatureClass.GetFeature(id).Delete();
            });
            ((IFeatureSelection)layer).Clear();
        }

        public void Attributes(IWin32Window owner)
        {
            IFeatureLayer layer = Target();
            IFeature feature = layer.FeatureClass.GetFeature(Selection(layer)[0]);
            using (SimpleAttributeEditDialog dialog = new SimpleAttributeEditDialog(feature))
            {
                if (dialog.ShowDialog(owner) == DialogResult.OK)
                    Operation("编辑属性", delegate { dialog.Store(feature); });
            }
        }

        public void Save()
        {
            IFeatureLayer layer = Target();
            IMap map = editor.Map;
            editor.StopEditing(true);
            Start(map, layer);
        }

        public bool End(IWin32Window owner)
        {
            if (CanStart) return true;
            DialogResult result = editor.HasEdits()
                ? MessageBox.Show(owner, "是否保存本次编辑？", "结束编辑", MessageBoxButtons.YesNoCancel)
                : DialogResult.No;
            if (result == DialogResult.Cancel) return false;
            editor.StopEditing(result == DialogResult.Yes);
            return true;
        }
    }
}
