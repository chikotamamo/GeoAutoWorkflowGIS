namespace GeoAutoWorkflowGIS
{
    partial class Form1
    {
        /// <summary>
        /// 必需的设计器变量。
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// 清理所有正在使用的资源。
        /// </summary>
        /// <param name="disposing">如果应释放托管资源，为 true；否则为 false。</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows 窗体设计器生成的代码

        /// <summary>
        /// 设计器支持所需的方法 - 不要
        /// 使用代码编辑器修改此方法的内容。
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            this.menuStrip1 = new System.Windows.Forms.MenuStrip();
            this.文件操作ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.打开文件ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.打开shpToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.打开tifToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.打开数据表ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.地图控制ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移动图层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.放大地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.缩小地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.保存地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.输出地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.生态敏感性分析ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.要素识别ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.距离量测ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.面积量测ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.清楚所选要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.panel1 = new System.Windows.Forms.Panel();
            this.splitContainer1 = new System.Windows.Forms.SplitContainer();
            this.axToolbarControl1 = new ESRI.ArcGIS.Controls.AxToolbarControl();
            this.splitContainer2 = new System.Windows.Forms.SplitContainer();
            this.splitContainer3 = new System.Windows.Forms.SplitContainer();
            this.axTOCControl1 = new ESRI.ArcGIS.Controls.AxTOCControl();
            this.axMapControl2 = new ESRI.ArcGIS.Controls.AxMapControl();
            this.axLicenseControl1 = new ESRI.ArcGIS.Controls.AxLicenseControl();
            this.axMapControl1 = new ESRI.ArcGIS.Controls.AxMapControl();
            this.上移一层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移至顶层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.下移一层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移至底层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移除图层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.menuStrip1.SuspendLayout();
            this.panel1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).BeginInit();
            this.splitContainer1.Panel1.SuspendLayout();
            this.splitContainer1.Panel2.SuspendLayout();
            this.splitContainer1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.axToolbarControl1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer2)).BeginInit();
            this.splitContainer2.Panel1.SuspendLayout();
            this.splitContainer2.Panel2.SuspendLayout();
            this.splitContainer2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer3)).BeginInit();
            this.splitContainer3.Panel1.SuspendLayout();
            this.splitContainer3.Panel2.SuspendLayout();
            this.splitContainer3.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.axTOCControl1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.axMapControl2)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.axLicenseControl1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.axMapControl1)).BeginInit();
            this.SuspendLayout();
            // 
            // menuStrip1
            // 
            this.menuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.文件操作ToolStripMenuItem,
            this.地图控制ToolStripMenuItem,
            this.生态敏感性分析ToolStripMenuItem});
            this.menuStrip1.Location = new System.Drawing.Point(0, 0);
            this.menuStrip1.Name = "menuStrip1";
            this.menuStrip1.Size = new System.Drawing.Size(1022, 28);
            this.menuStrip1.TabIndex = 0;
            this.menuStrip1.Text = "menuStrip1";
            // 
            // 文件操作ToolStripMenuItem
            // 
            this.文件操作ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.打开文件ToolStripMenuItem,
            this.打开shpToolStripMenuItem,
            this.打开tifToolStripMenuItem,
            this.打开数据表ToolStripMenuItem,
            new System.Windows.Forms.ToolStripSeparator(),
            this.保存地图ToolStripMenuItem,
            this.输出地图ToolStripMenuItem});
            this.文件操作ToolStripMenuItem.Name = "文件操作ToolStripMenuItem";
            this.文件操作ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.文件操作ToolStripMenuItem.Text = "文件操作";
            // 
            // 打开文件ToolStripMenuItem
            // 
            this.打开文件ToolStripMenuItem.Name = "打开文件ToolStripMenuItem";
            this.打开文件ToolStripMenuItem.Size = new System.Drawing.Size(153, 24);
            this.打开文件ToolStripMenuItem.Text = "打开 MXD";
            this.打开文件ToolStripMenuItem.Click += new System.EventHandler(this.打开文件ToolStripMenuItem_Click_1);
            // 
            // 打开shpToolStripMenuItem
            // 
            this.打开shpToolStripMenuItem.Name = "打开shpToolStripMenuItem";
            this.打开shpToolStripMenuItem.Size = new System.Drawing.Size(153, 24);
            this.打开shpToolStripMenuItem.Text = "打开 SHP";
            this.打开shpToolStripMenuItem.Click += new System.EventHandler(this.打开shpToolStripMenuItem_Click);
            // 
            // 打开tifToolStripMenuItem
            // 
            this.打开tifToolStripMenuItem.Name = "打开tifToolStripMenuItem";
            this.打开tifToolStripMenuItem.Size = new System.Drawing.Size(153, 24);
            this.打开tifToolStripMenuItem.Text = "打开栅格（TIF/IMG）";
            this.打开tifToolStripMenuItem.Click += new System.EventHandler(this.打开tifToolStripMenuItem_Click);
            // 
            // 打开数据表ToolStripMenuItem
            // 
            this.打开数据表ToolStripMenuItem.Name = "打开数据表ToolStripMenuItem";
            this.打开数据表ToolStripMenuItem.Size = new System.Drawing.Size(153, 24);
            this.打开数据表ToolStripMenuItem.Text = "打开数据表（CSV/DBF）";
            this.打开数据表ToolStripMenuItem.Click += new System.EventHandler(this.打开数据表ToolStripMenuItem_Click);
            // 
            // 地图控制ToolStripMenuItem
            // 
            this.地图控制ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.放大地图ToolStripMenuItem,
            this.缩小地图ToolStripMenuItem,
            new System.Windows.Forms.ToolStripSeparator(),
            this.要素识别ToolStripMenuItem,
            this.距离量测ToolStripMenuItem,
            this.面积量测ToolStripMenuItem,
            this.清楚所选要素ToolStripMenuItem,
            new System.Windows.Forms.ToolStripSeparator(),
            this.移动图层ToolStripMenuItem,
            this.移除图层ToolStripMenuItem});
            this.地图控制ToolStripMenuItem.Name = "地图控制ToolStripMenuItem";
            this.地图控制ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.地图控制ToolStripMenuItem.Text = "地图控制";
            // 
            // 移动图层ToolStripMenuItem
            // 
            this.移动图层ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.上移一层ToolStripMenuItem,
            this.移至顶层ToolStripMenuItem,
            this.下移一层ToolStripMenuItem,
            this.移至底层ToolStripMenuItem});
            this.移动图层ToolStripMenuItem.Name = "移动图层ToolStripMenuItem";
            this.移动图层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.移动图层ToolStripMenuItem.Text = "移动图层";
            // 
            // 放大地图ToolStripMenuItem
            // 
            this.放大地图ToolStripMenuItem.Name = "放大地图ToolStripMenuItem";
            this.放大地图ToolStripMenuItem.Size = new System.Drawing.Size(138, 24);
            this.放大地图ToolStripMenuItem.Text = "放大";
            // 
            // 缩小地图ToolStripMenuItem
            // 
            this.缩小地图ToolStripMenuItem.Name = "缩小地图ToolStripMenuItem";
            this.缩小地图ToolStripMenuItem.Size = new System.Drawing.Size(138, 24);
            this.缩小地图ToolStripMenuItem.Text = "缩小";
            // 
            // 保存地图ToolStripMenuItem
            // 
            this.保存地图ToolStripMenuItem.Name = "保存地图ToolStripMenuItem";
            this.保存地图ToolStripMenuItem.Size = new System.Drawing.Size(138, 24);
            this.保存地图ToolStripMenuItem.Text = "保存地图副本";
            // 
            // 输出地图ToolStripMenuItem
            // 
            this.输出地图ToolStripMenuItem.Name = "输出地图ToolStripMenuItem";
            this.输出地图ToolStripMenuItem.Size = new System.Drawing.Size(138, 24);
            this.输出地图ToolStripMenuItem.Text = "输出地图（300 dpi）";
            // 
            // 生态敏感性分析ToolStripMenuItem
            // 
            this.生态敏感性分析ToolStripMenuItem.Name = "生态敏感性分析ToolStripMenuItem";
            this.生态敏感性分析ToolStripMenuItem.Size = new System.Drawing.Size(126, 24);
            this.生态敏感性分析ToolStripMenuItem.Text = "生态敏感性评价";
            // 
            // 要素识别ToolStripMenuItem
            // 
            this.要素识别ToolStripMenuItem.Name = "要素识别ToolStripMenuItem";
            this.要素识别ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.要素识别ToolStripMenuItem.Text = "要素识别";
            // 
            // 距离量测ToolStripMenuItem
            // 
            this.距离量测ToolStripMenuItem.Name = "距离量测ToolStripMenuItem";
            this.距离量测ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.距离量测ToolStripMenuItem.Text = "距离量测";
            // 
            // 面积量测ToolStripMenuItem
            // 
            this.面积量测ToolStripMenuItem.Name = "面积量测ToolStripMenuItem";
            this.面积量测ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.面积量测ToolStripMenuItem.Text = "面积量测";
            // 
            // 清楚所选要素ToolStripMenuItem
            // 
            this.清楚所选要素ToolStripMenuItem.Name = "清楚所选要素ToolStripMenuItem";
            this.清楚所选要素ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.清楚所选要素ToolStripMenuItem.Text = "清除选择";
            // 
            // panel1
            // 
            this.panel1.Controls.Add(this.splitContainer1);
            this.panel1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.panel1.Location = new System.Drawing.Point(0, 28);
            this.panel1.Name = "panel1";
            this.panel1.Size = new System.Drawing.Size(1022, 698);
            this.panel1.TabIndex = 1;
            // 
            // splitContainer1
            // 
            this.splitContainer1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer1.Location = new System.Drawing.Point(0, 0);
            this.splitContainer1.Name = "splitContainer1";
            this.splitContainer1.Orientation = System.Windows.Forms.Orientation.Horizontal;
            // 
            // splitContainer1.Panel1
            // 
            this.splitContainer1.Panel1.Controls.Add(this.axToolbarControl1);
            // 
            // splitContainer1.Panel2
            // 
            this.splitContainer1.Panel2.Controls.Add(this.splitContainer2);
            this.splitContainer1.Panel2.Paint += new System.Windows.Forms.PaintEventHandler(this.splitContainer1_Panel2_Paint);
            this.splitContainer1.Size = new System.Drawing.Size(1022, 698);
            this.splitContainer1.SplitterDistance = 25;
            this.splitContainer1.TabIndex = 0;
            // 
            // axToolbarControl1
            // 
            this.axToolbarControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.axToolbarControl1.Location = new System.Drawing.Point(0, 0);
            this.axToolbarControl1.Name = "axToolbarControl1";
            this.axToolbarControl1.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("axToolbarControl1.OcxState")));
            this.axToolbarControl1.Size = new System.Drawing.Size(1022, 28);
            this.axToolbarControl1.TabIndex = 0;
            // 
            // splitContainer2
            // 
            this.splitContainer2.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer2.Location = new System.Drawing.Point(0, 0);
            this.splitContainer2.Name = "splitContainer2";
            // 
            // splitContainer2.Panel1
            // 
            this.splitContainer2.Panel1.Controls.Add(this.splitContainer3);
            // 
            // splitContainer2.Panel2
            // 
            this.splitContainer2.Panel2.Controls.Add(this.axMapControl1);
            this.splitContainer2.Panel2.Controls.Add(this.axLicenseControl1);
            this.splitContainer2.Size = new System.Drawing.Size(1022, 669);
            this.splitContainer2.SplitterDistance = 224;
            this.splitContainer2.TabIndex = 0;
            // 
            // splitContainer3
            // 
            this.splitContainer3.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer3.Location = new System.Drawing.Point(0, 0);
            this.splitContainer3.Name = "splitContainer3";
            this.splitContainer3.Orientation = System.Windows.Forms.Orientation.Horizontal;
            // 
            // splitContainer3.Panel1
            // 
            this.splitContainer3.Panel1.Controls.Add(this.axTOCControl1);
            // 
            // splitContainer3.Panel2
            // 
            this.splitContainer3.Panel2.Controls.Add(this.axMapControl2);
            this.splitContainer3.Size = new System.Drawing.Size(224, 669);
            this.splitContainer3.SplitterDistance = 459;
            this.splitContainer3.TabIndex = 0;
            // 
            // axTOCControl1
            // 
            this.axTOCControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.axTOCControl1.Location = new System.Drawing.Point(0, 0);
            this.axTOCControl1.Name = "axTOCControl1";
            this.axTOCControl1.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("axTOCControl1.OcxState")));
            this.axTOCControl1.Size = new System.Drawing.Size(224, 459);
            this.axTOCControl1.TabIndex = 0;
            this.axTOCControl1.OnMouseDown += new ESRI.ArcGIS.Controls.ITOCControlEvents_Ax_OnMouseDownEventHandler(this.axTOCControl1_OnMouseDown);
            // 
            // axMapControl2
            // 
            this.axMapControl2.Dock = System.Windows.Forms.DockStyle.Fill;
            this.axMapControl2.Location = new System.Drawing.Point(0, 0);
            this.axMapControl2.Name = "axMapControl2";
            this.axMapControl2.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("axMapControl2.OcxState")));
            this.axMapControl2.Size = new System.Drawing.Size(224, 206);
            this.axMapControl2.TabIndex = 0;
            // 
            // axLicenseControl1
            // 
            this.axLicenseControl1.Enabled = true;
            this.axLicenseControl1.Location = new System.Drawing.Point(542, 515);
            this.axLicenseControl1.Name = "axLicenseControl1";
            this.axLicenseControl1.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("axLicenseControl1.OcxState")));
            this.axLicenseControl1.Size = new System.Drawing.Size(32, 32);
            this.axLicenseControl1.TabIndex = 1;
            // 
            // axMapControl1
            // 
            this.axMapControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.axMapControl1.Location = new System.Drawing.Point(0, 0);
            this.axMapControl1.Name = "axMapControl1";
            this.axMapControl1.OcxState = ((System.Windows.Forms.AxHost.State)(resources.GetObject("axMapControl1.OcxState")));
            this.axMapControl1.Size = new System.Drawing.Size(794, 669);
            this.axMapControl1.TabIndex = 0;
            this.axMapControl1.OnMouseDown += new ESRI.ArcGIS.Controls.IMapControlEvents2_Ax_OnMouseDownEventHandler(this.axMapControl1_OnMouseDown);
            // 
            // 上移一层ToolStripMenuItem
            // 
            this.上移一层ToolStripMenuItem.Name = "上移一层ToolStripMenuItem";
            this.上移一层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.上移一层ToolStripMenuItem.Text = "上移一层";
            // 
            // 移至顶层ToolStripMenuItem
            // 
            this.移至顶层ToolStripMenuItem.Name = "移至顶层ToolStripMenuItem";
            this.移至顶层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.移至顶层ToolStripMenuItem.Text = "移至顶层";
            // 
            // 下移一层ToolStripMenuItem
            // 
            this.下移一层ToolStripMenuItem.Name = "下移一层ToolStripMenuItem";
            this.下移一层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.下移一层ToolStripMenuItem.Text = "下移一层";
            // 
            // 移至底层ToolStripMenuItem
            // 
            this.移至底层ToolStripMenuItem.Name = "移至底层ToolStripMenuItem";
            this.移至底层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.移至底层ToolStripMenuItem.Text = "移至底层";
            // 
            // 移除图层ToolStripMenuItem
            // 
            this.移除图层ToolStripMenuItem.Name = "移除图层ToolStripMenuItem";
            this.移除图层ToolStripMenuItem.Size = new System.Drawing.Size(152, 24);
            this.移除图层ToolStripMenuItem.Text = "移除当前图层";
            // 
            // Form1
            // 
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            this.ClientSize = new System.Drawing.Size(1022, 726);
            this.Controls.Add(this.panel1);
            this.Controls.Add(this.menuStrip1);
            this.MainMenuStrip = this.menuStrip1;
            this.Name = "Form1";
            this.Text = "GeoAutoWorkflowGIS - 遥感与GIS自动化处理桌面系统";
            this.Load += new System.EventHandler(this.Form1_Load);
            this.menuStrip1.ResumeLayout(false);
            this.menuStrip1.PerformLayout();
            this.panel1.ResumeLayout(false);
            this.splitContainer1.Panel1.ResumeLayout(false);
            this.splitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).EndInit();
            this.splitContainer1.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.axToolbarControl1)).EndInit();
            this.splitContainer2.Panel1.ResumeLayout(false);
            this.splitContainer2.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer2)).EndInit();
            this.splitContainer2.ResumeLayout(false);
            this.splitContainer3.Panel1.ResumeLayout(false);
            this.splitContainer3.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer3)).EndInit();
            this.splitContainer3.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.axTOCControl1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.axMapControl2)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.axLicenseControl1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.axMapControl1)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.MenuStrip menuStrip1;
        private System.Windows.Forms.ToolStripMenuItem 文件操作ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 地图控制ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 生态敏感性分析ToolStripMenuItem;
        private System.Windows.Forms.Panel panel1;
        private System.Windows.Forms.SplitContainer splitContainer1;
        private System.Windows.Forms.SplitContainer splitContainer2;
        private System.Windows.Forms.SplitContainer splitContainer3;
        private ESRI.ArcGIS.Controls.AxToolbarControl axToolbarControl1;
        private ESRI.ArcGIS.Controls.AxTOCControl axTOCControl1;
        private ESRI.ArcGIS.Controls.AxMapControl axMapControl2;
        private ESRI.ArcGIS.Controls.AxLicenseControl axLicenseControl1;
        private ESRI.ArcGIS.Controls.AxMapControl axMapControl1;
        private System.Windows.Forms.ToolStripMenuItem 打开文件ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 打开shpToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 打开tifToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 打开数据表ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 移动图层ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 放大地图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 缩小地图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 保存地图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 输出地图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 要素识别ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 距离量测ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 面积量测ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 清楚所选要素ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 上移一层ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 移至顶层ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 下移一层ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 移至底层ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 移除图层ToolStripMenuItem;
    }
}

