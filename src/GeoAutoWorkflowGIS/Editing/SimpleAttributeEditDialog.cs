/* ============================================================================
 * 文件名：Editing\SimpleAttributeEditDialog.cs
 * 【所属模块与职责】单要素简易属性编辑对话框，仅展示当前要素可编辑且非 OID/GlobalID/几何的业务字段，
 *   并在回写前按字段数据类型完成解析与 ArcObjects 字段合法性校验。
 * 【上游谁调用本文件】由 Editing\EngineEditService.Attributes() 在用户点击“数据编辑 → 编辑属性...”时调用。
 * 【本文件向下调用谁】复用 ProjectDialogs.cs 中的 FieldSelectionDialog.IsVisibleField() 过滤字段，
 *   调用 ArcObjects IField.CheckValue() 与 IFeature.Store() 持久化修改。
 * 【核心运行流程】1.列出当前选中要素全部可编辑字段及原值 → 2.用户在表格内修改单元格
 *   → 3.仅对发生变更的字段执行类型转换与 CheckValue 校验 → 4.调用 feature.Store() 在编辑事务内提交。
 * ============================================================================ */

using System;
using System.Drawing;
using System.Windows.Forms;
using ESRI.ArcGIS.Geodatabase;

namespace GeoAutoWorkflowGIS.Editing
{
    /// <summary>
    /// 单个矢量要素的可编辑属性表编辑对话框。
    /// </summary>
    internal sealed class SimpleAttributeEditDialog : Form
    {
        private readonly DataGridView grid = new DataGridView();

        public SimpleAttributeEditDialog(IFeature feature)
        {
            Text = "编辑属性  OID " + feature.OID;
            ClientSize = new Size(490, 340);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.RowHeadersVisible = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.Columns.Add("Field", "字段");
            grid.Columns.Add("Value", "值");
            grid.Columns[0].ReadOnly = true;
            for (int i = 0; i < feature.Fields.FieldCount; i++)
            {
                IField field = feature.Fields.get_Field(i);
                if (!field.Editable || !FieldSelectionDialog.IsVisibleField(field) ||
                    field.Type == esriFieldType.esriFieldTypeOID || field.Type == esriFieldType.esriFieldTypeGlobalID) continue;
                DataGridViewRow row = grid.Rows[grid.Rows.Add(field.Name, feature.get_Value(i))];
                row.Tag = i;
            }
            FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft };
            Button ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Enabled = grid.Rows.Count > 0 };
            Button cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { cancel, ok });
            Controls.Add(grid);
            Controls.Add(buttons);
            CancelButton = cancel;
        }

        /// <summary>
        /// 仅将发生修改的单元格按目标字段类型转换、校验并写回要素。
        /// </summary>
        internal void Store(IFeature feature)
        {
            grid.EndEdit();
            foreach (DataGridViewRow row in grid.Rows)
            {
                int index = (int)row.Tag;
                IField field = feature.Fields.get_Field(index);
                string text = Convert.ToString(row.Cells[1].Value);
                if (text == Convert.ToString(feature.get_Value(index))) continue;
                object value = text;
                if (text.Length == 0 && field.IsNullable) value = DBNull.Value;
                else switch (field.Type)
                {
                    case esriFieldType.esriFieldTypeSmallInteger: value = short.Parse(text); break;
                    case esriFieldType.esriFieldTypeInteger: value = int.Parse(text); break;
                    case esriFieldType.esriFieldTypeSingle: value = float.Parse(text); break;
                    case esriFieldType.esriFieldTypeDouble: value = double.Parse(text); break;
                    case esriFieldType.esriFieldTypeDate: value = DateTime.Parse(text); break;
                }
                if (!field.CheckValue(value)) throw new ArgumentException(field.Name + " 的值无效。");
                feature.set_Value(index, value);
            }
            feature.Store();
        }
    }
}
