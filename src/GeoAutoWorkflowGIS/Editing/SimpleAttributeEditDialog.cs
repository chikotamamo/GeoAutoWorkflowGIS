using System;
using System.Drawing;
using System.Windows.Forms;
using ESRI.ArcGIS.Geodatabase;

namespace GeoAutoWorkflowGIS.Editing
{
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
