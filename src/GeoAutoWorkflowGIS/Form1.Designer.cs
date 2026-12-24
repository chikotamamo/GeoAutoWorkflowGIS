/* ============================================================================
 * 文件名：Form1.Designer.cs
 * 【所属模块与职责】主窗体界面设计器代码，定义顶部 7 组完整菜单栏、工具栏占位、
 *   左侧图层目录/鹰眼分割区与右侧主地图控件布局（供 VS2010 设计器可视化预览）。
 * 【上游谁调用本文件】由 Form1 构造函数调用 InitializeComponent() 完成控件实例化。
 * 【本文件向下调用谁】仅实例化 WinForms 与 ArcObjects ActiveX 控件（OcxState 绑定 Form1.resx），
 *   并把基础文件打开与地图/目录鼠标事件挂接至 Form1.cs；其余菜单点击逻辑在 Form1.cs 中统一绑定。
 * 【核心运行流程】1.创建 7 组顶级菜单及全部子菜单项 → 2.创建工具栏/目录/鹰眼/主图控件
 *   → 3.从 Form1.resx 恢复 ActiveX OcxState 设计时许可 → 4.组装窗体停靠布局与 Load 事件。
 * ============================================================================ */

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
            this.toolStripSeparatorFile1 = new System.Windows.Forms.ToolStripSeparator();
            this.保存地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.输出地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.地图控制ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.放大地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.缩小地图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.平移ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.全图显示ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.上一视图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.下一视图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparatorMap1 = new System.Windows.Forms.ToolStripSeparator();
            this.要素识别ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.距离量测ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.面积量测ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.清楚所选要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparatorMap2 = new System.Windows.Forms.ToolStripSeparator();
            this.移动图层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.上移一层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移至顶层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.下移一层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移至底层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.移除图层ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.图层渲染ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.唯一值渲染ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.分级色彩ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.点密度渲染ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.栅格灰度拉伸ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.数据编辑ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.开始编辑ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.选择要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.新增要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.编辑节点ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.合并选中要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.删除选中要素ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.编辑属性ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparatorEdit1 = new System.Windows.Forms.ToolStripSeparator();
            this.撤销ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.恢复ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparatorEdit2 = new System.Windows.Forms.ToolStripSeparator();
            this.保存编辑ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.结束编辑ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.查询与统计ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.SQL属性查询ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.分类统计与柱状图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.数据质量与拓扑检查ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.生态敏感性分析ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.生态因子图像裁剪ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.生态因子重分类ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.生态因子加权评价ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.综合结果重分类与成图ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparatorEco1 = new System.Windows.Forms.ToolStripSeparator();
            this.中国五因子自动化工作台ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.遥感与地形预处理工作台ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.数据源与缓存设置ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.检查Python扩展环境ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.帮助ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.操作说明ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.关于ToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.panel1 = new System.Windows.Forms.Panel();
            this.splitContainer1 = new System.Windows.Forms.SplitContainer();
            this.axToolbarControl1 = new ESRI.ArcGIS.Controls.AxToolbarControl();
            this.splitContainer2 = new System.Windows.Forms.SplitContainer();
            this.splitContainer3 = new System.Windows.Forms.SplitContainer();
            this.axTOCControl1 = new ESRI.ArcGIS.Controls.AxTOCControl();
            this.axMapControl2 = new ESRI.ArcGIS.Controls.AxMapControl();
            this.axLicenseControl1 = new ESRI.ArcGIS.Controls.AxLicenseControl();
            this.axMapControl1 = new ESRI.ArcGIS.Controls.AxMapControl();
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
            this.图层渲染ToolStripMenuItem,
            this.数据编辑ToolStripMenuItem,
            this.查询与统计ToolStripMenuItem,
            this.生态敏感性分析ToolStripMenuItem,
            this.帮助ToolStripMenuItem});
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
            this.toolStripSeparatorFile1,
            this.保存地图ToolStripMenuItem,
            this.输出地图ToolStripMenuItem});
            this.文件操作ToolStripMenuItem.Name = "文件操作ToolStripMenuItem";
            this.文件操作ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.文件操作ToolStripMenuItem.Text = "文件操作";
            // 
            // 打开文件ToolStripMenuItem
            // 
            this.打开文件ToolStripMenuItem.Name = "打开文件ToolStripMenuItem";
            this.打开文件ToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.打开文件ToolStripMenuItem.Text = "打开 MXD";
            this.打开文件ToolStripMenuItem.Click += new System.EventHandler(this.打开文件ToolStripMenuItem_Click_1);
            // 
            // 打开shpToolStripMenuItem
            // 
            this.打开shpToolStripMenuItem.Name = "打开shpToolStripMenuItem";
            this.打开shpToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.打开shpToolStripMenuItem.Text = "打开 SHP";
            this.打开shpToolStripMenuItem.Click += new System.EventHandler(this.打开shpToolStripMenuItem_Click);
            // 
            // 打开tifToolStripMenuItem
            // 
            this.打开tifToolStripMenuItem.Name = "打开tifToolStripMenuItem";
            this.打开tifToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.打开tifToolStripMenuItem.Text = "打开栅格（TIF/IMG）";
            this.打开tifToolStripMenuItem.Click += new System.EventHandler(this.打开tifToolStripMenuItem_Click);
            // 
            // 打开数据表ToolStripMenuItem
            // 
            this.打开数据表ToolStripMenuItem.Name = "打开数据表ToolStripMenuItem";
            this.打开数据表ToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.打开数据表ToolStripMenuItem.Text = "打开数据表（CSV/DBF）";
            this.打开数据表ToolStripMenuItem.Click += new System.EventHandler(this.打开数据表ToolStripMenuItem_Click);
            // 
            // toolStripSeparatorFile1
            // 
            this.toolStripSeparatorFile1.Name = "toolStripSeparatorFile1";
            this.toolStripSeparatorFile1.Size = new System.Drawing.Size(221, 6);
            // 
            // 保存地图ToolStripMenuItem
            // 
            this.保存地图ToolStripMenuItem.Name = "保存地图ToolStripMenuItem";
            this.保存地图ToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.保存地图ToolStripMenuItem.Text = "保存地图副本";
            // 
            // 输出地图ToolStripMenuItem
            // 
            this.输出地图ToolStripMenuItem.Name = "输出地图ToolStripMenuItem";
            this.输出地图ToolStripMenuItem.Size = new System.Drawing.Size(224, 24);
            this.输出地图ToolStripMenuItem.Text = "输出地图（300 dpi）";
            // 
            // 地图控制ToolStripMenuItem
            // 
            this.地图控制ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.放大地图ToolStripMenuItem,
            this.缩小地图ToolStripMenuItem,
            this.平移ToolStripMenuItem,
            this.全图显示ToolStripMenuItem,
            this.上一视图ToolStripMenuItem,
            this.下一视图ToolStripMenuItem,
            this.toolStripSeparatorMap1,
            this.要素识别ToolStripMenuItem,
            this.距离量测ToolStripMenuItem,
            this.面积量测ToolStripMenuItem,
            this.清楚所选要素ToolStripMenuItem,
            this.toolStripSeparatorMap2,
            this.移动图层ToolStripMenuItem,
            this.移除图层ToolStripMenuItem});
            this.地图控制ToolStripMenuItem.Name = "地图控制ToolStripMenuItem";
            this.地图控制ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.地图控制ToolStripMenuItem.Text = "地图控制";
            // 
            // 放大地图ToolStripMenuItem
            // 
            this.放大地图ToolStripMenuItem.Name = "放大地图ToolStripMenuItem";
            this.放大地图ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.放大地图ToolStripMenuItem.Text = "放大";
            // 
            // 缩小地图ToolStripMenuItem
            // 
            this.缩小地图ToolStripMenuItem.Name = "缩小地图ToolStripMenuItem";
            this.缩小地图ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.缩小地图ToolStripMenuItem.Text = "缩小";
            // 
            // 平移ToolStripMenuItem
            // 
            this.平移ToolStripMenuItem.Name = "平移ToolStripMenuItem";
            this.平移ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.平移ToolStripMenuItem.Text = "平移";
            // 
            // 全图显示ToolStripMenuItem
            // 
            this.全图显示ToolStripMenuItem.Name = "全图显示ToolStripMenuItem";
            this.全图显示ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.全图显示ToolStripMenuItem.Text = "全图显示";
            // 
            // 上一视图ToolStripMenuItem
            // 
            this.上一视图ToolStripMenuItem.Name = "上一视图ToolStripMenuItem";
            this.上一视图ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.上一视图ToolStripMenuItem.Text = "上一视图";
            // 
            // 下一视图ToolStripMenuItem
            // 
            this.下一视图ToolStripMenuItem.Name = "下一视图ToolStripMenuItem";
            this.下一视图ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.下一视图ToolStripMenuItem.Text = "下一视图";
            // 
            // toolStripSeparatorMap1
            // 
            this.toolStripSeparatorMap1.Name = "toolStripSeparatorMap1";
            this.toolStripSeparatorMap1.Size = new System.Drawing.Size(165, 6);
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
            // toolStripSeparatorMap2
            // 
            this.toolStripSeparatorMap2.Name = "toolStripSeparatorMap2";
            this.toolStripSeparatorMap2.Size = new System.Drawing.Size(165, 6);
            // 
            // 移动图层ToolStripMenuItem
            // 
            this.移动图层ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.上移一层ToolStripMenuItem,
            this.移至顶层ToolStripMenuItem,
            this.下移一层ToolStripMenuItem,
            this.移至底层ToolStripMenuItem});
            this.移动图层ToolStripMenuItem.Name = "移动图层ToolStripMenuItem";
            this.移动图层ToolStripMenuItem.Size = new System.Drawing.Size(168, 24);
            this.移动图层ToolStripMenuItem.Text = "移动图层";
            // 
            // 图层渲染ToolStripMenuItem
            // 
            this.图层渲染ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.唯一值渲染ToolStripMenuItem,
            this.分级色彩ToolStripMenuItem,
            this.点密度渲染ToolStripMenuItem,
            this.栅格灰度拉伸ToolStripMenuItem});
            this.图层渲染ToolStripMenuItem.Name = "图层渲染ToolStripMenuItem";
            this.图层渲染ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.图层渲染ToolStripMenuItem.Text = "图层渲染";
            // 
            // 唯一值渲染ToolStripMenuItem
            // 
            this.唯一值渲染ToolStripMenuItem.Name = "唯一值渲染ToolStripMenuItem";
            this.唯一值渲染ToolStripMenuItem.Size = new System.Drawing.Size(180, 24);
            this.唯一值渲染ToolStripMenuItem.Text = "唯一值渲染...";
            // 
            // 分级色彩ToolStripMenuItem
            // 
            this.分级色彩ToolStripMenuItem.Name = "分级色彩ToolStripMenuItem";
            this.分级色彩ToolStripMenuItem.Size = new System.Drawing.Size(180, 24);
            this.分级色彩ToolStripMenuItem.Text = "分级色彩...";
            // 
            // 点密度渲染ToolStripMenuItem
            // 
            this.点密度渲染ToolStripMenuItem.Name = "点密度渲染ToolStripMenuItem";
            this.点密度渲染ToolStripMenuItem.Size = new System.Drawing.Size(180, 24);
            this.点密度渲染ToolStripMenuItem.Text = "点密度渲染...";
            // 
            // 栅格灰度拉伸ToolStripMenuItem
            // 
            this.栅格灰度拉伸ToolStripMenuItem.Name = "栅格灰度拉伸ToolStripMenuItem";
            this.栅格灰度拉伸ToolStripMenuItem.Size = new System.Drawing.Size(180, 24);
            this.栅格灰度拉伸ToolStripMenuItem.Text = "栅格灰度拉伸...";
            // 
            // 数据编辑ToolStripMenuItem
            // 
            this.数据编辑ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.开始编辑ToolStripMenuItem,
            this.选择要素ToolStripMenuItem,
            this.新增要素ToolStripMenuItem,
            this.编辑节点ToolStripMenuItem,
            this.合并选中要素ToolStripMenuItem,
            this.删除选中要素ToolStripMenuItem,
            this.编辑属性ToolStripMenuItem,
            this.toolStripSeparatorEdit1,
            this.撤销ToolStripMenuItem,
            this.恢复ToolStripMenuItem,
            this.toolStripSeparatorEdit2,
            this.保存编辑ToolStripMenuItem,
            this.结束编辑ToolStripMenuItem});
            this.数据编辑ToolStripMenuItem.Name = "数据编辑ToolStripMenuItem";
            this.数据编辑ToolStripMenuItem.Size = new System.Drawing.Size(81, 24);
            this.数据编辑ToolStripMenuItem.Text = "数据编辑";
            // 
            // 开始编辑ToolStripMenuItem
            // 
            this.开始编辑ToolStripMenuItem.Name = "开始编辑ToolStripMenuItem";
            this.开始编辑ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.开始编辑ToolStripMenuItem.Text = "开始编辑";
            // 
            // 选择要素ToolStripMenuItem
            // 
            this.选择要素ToolStripMenuItem.Name = "选择要素ToolStripMenuItem";
            this.选择要素ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.选择要素ToolStripMenuItem.Text = "选择要素";
            // 
            // 新增要素ToolStripMenuItem
            // 
            this.新增要素ToolStripMenuItem.Name = "新增要素ToolStripMenuItem";
            this.新增要素ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.新增要素ToolStripMenuItem.Text = "新增要素";
            // 
            // 编辑节点ToolStripMenuItem
            // 
            this.编辑节点ToolStripMenuItem.Name = "编辑节点ToolStripMenuItem";
            this.编辑节点ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.编辑节点ToolStripMenuItem.Text = "编辑节点（修改边界）";
            // 
            // 合并选中要素ToolStripMenuItem
            // 
            this.合并选中要素ToolStripMenuItem.Name = "合并选中要素ToolStripMenuItem";
            this.合并选中要素ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.合并选中要素ToolStripMenuItem.Text = "合并选中要素";
            // 
            // 删除选中要素ToolStripMenuItem
            // 
            this.删除选中要素ToolStripMenuItem.Name = "删除选中要素ToolStripMenuItem";
            this.删除选中要素ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.删除选中要素ToolStripMenuItem.Text = "删除选中要素";
            // 
            // 编辑属性ToolStripMenuItem
            // 
            this.编辑属性ToolStripMenuItem.Name = "编辑属性ToolStripMenuItem";
            this.编辑属性ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.编辑属性ToolStripMenuItem.Text = "编辑属性...";
            // 
            // toolStripSeparatorEdit1
            // 
            this.toolStripSeparatorEdit1.Name = "toolStripSeparatorEdit1";
            this.toolStripSeparatorEdit1.Size = new System.Drawing.Size(213, 6);
            // 
            // 撤销ToolStripMenuItem
            // 
            this.撤销ToolStripMenuItem.Name = "撤销ToolStripMenuItem";
            this.撤销ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.撤销ToolStripMenuItem.Text = "撤销";
            // 
            // 恢复ToolStripMenuItem
            // 
            this.恢复ToolStripMenuItem.Name = "恢复ToolStripMenuItem";
            this.恢复ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.恢复ToolStripMenuItem.Text = "恢复";
            // 
            // toolStripSeparatorEdit2
            // 
            this.toolStripSeparatorEdit2.Name = "toolStripSeparatorEdit2";
            this.toolStripSeparatorEdit2.Size = new System.Drawing.Size(213, 6);
            // 
            // 保存编辑ToolStripMenuItem
            // 
            this.保存编辑ToolStripMenuItem.Name = "保存编辑ToolStripMenuItem";
            this.保存编辑ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.保存编辑ToolStripMenuItem.Text = "保存编辑";
            // 
            // 结束编辑ToolStripMenuItem
            // 
            this.结束编辑ToolStripMenuItem.Name = "结束编辑ToolStripMenuItem";
            this.结束编辑ToolStripMenuItem.Size = new System.Drawing.Size(216, 24);
            this.结束编辑ToolStripMenuItem.Text = "结束编辑";
            // 
            // 查询与统计ToolStripMenuItem
            // 
            this.查询与统计ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.SQL属性查询ToolStripMenuItem,
            this.分类统计与柱状图ToolStripMenuItem,
            this.数据质量与拓扑检查ToolStripMenuItem});
            this.查询与统计ToolStripMenuItem.Name = "查询与统计ToolStripMenuItem";
            this.查询与统计ToolStripMenuItem.Size = new System.Drawing.Size(96, 24);
            this.查询与统计ToolStripMenuItem.Text = "查询与统计";
            // 
            // SQL属性查询ToolStripMenuItem
            // 
            this.SQL属性查询ToolStripMenuItem.Name = "SQL属性查询ToolStripMenuItem";
            this.SQL属性查询ToolStripMenuItem.Size = new System.Drawing.Size(270, 24);
            this.SQL属性查询ToolStripMenuItem.Text = "SQL 属性查询...";
            // 
            // 分类统计与柱状图ToolStripMenuItem
            // 
            this.分类统计与柱状图ToolStripMenuItem.Name = "分类统计与柱状图ToolStripMenuItem";
            this.分类统计与柱状图ToolStripMenuItem.Size = new System.Drawing.Size(270, 24);
            this.分类统计与柱状图ToolStripMenuItem.Text = "分类统计与柱状图...";
            // 
            // 数据质量与拓扑检查ToolStripMenuItem
            // 
            this.数据质量与拓扑检查ToolStripMenuItem.Name = "数据质量与拓扑检查ToolStripMenuItem";
            this.数据质量与拓扑检查ToolStripMenuItem.Size = new System.Drawing.Size(270, 24);
            this.数据质量与拓扑检查ToolStripMenuItem.Text = "数据质量与拓扑检查（高阶）...";
            // 
            // 生态敏感性分析ToolStripMenuItem
            // 
            this.生态敏感性分析ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.生态因子图像裁剪ToolStripMenuItem,
            this.生态因子重分类ToolStripMenuItem,
            this.生态因子加权评价ToolStripMenuItem,
            this.综合结果重分类与成图ToolStripMenuItem,
            this.toolStripSeparatorEco1,
            this.中国五因子自动化工作台ToolStripMenuItem,
            this.遥感与地形预处理工作台ToolStripMenuItem,
            this.数据源与缓存设置ToolStripMenuItem,
            this.检查Python扩展环境ToolStripMenuItem});
            this.生态敏感性分析ToolStripMenuItem.Name = "生态敏感性分析ToolStripMenuItem";
            this.生态敏感性分析ToolStripMenuItem.Size = new System.Drawing.Size(126, 24);
            this.生态敏感性分析ToolStripMenuItem.Text = "生态敏感性评价";
            // 
            // 生态因子图像裁剪ToolStripMenuItem
            // 
            this.生态因子图像裁剪ToolStripMenuItem.Name = "生态因子图像裁剪ToolStripMenuItem";
            this.生态因子图像裁剪ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.生态因子图像裁剪ToolStripMenuItem.Text = "1. 生态因子图像裁剪...";
            // 
            // 生态因子重分类ToolStripMenuItem
            // 
            this.生态因子重分类ToolStripMenuItem.Name = "生态因子重分类ToolStripMenuItem";
            this.生态因子重分类ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.生态因子重分类ToolStripMenuItem.Text = "2. 生态因子重分类（5级自定义）...";
            // 
            // 生态因子加权评价ToolStripMenuItem
            // 
            this.生态因子加权评价ToolStripMenuItem.Name = "生态因子加权评价ToolStripMenuItem";
            this.生态因子加权评价ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.生态因子加权评价ToolStripMenuItem.Text = "3. 生态因子加权评价（权重和=1）...";
            // 
            // 综合结果重分类与成图ToolStripMenuItem
            // 
            this.综合结果重分类与成图ToolStripMenuItem.Name = "综合结果重分类与成图ToolStripMenuItem";
            this.综合结果重分类与成图ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.综合结果重分类与成图ToolStripMenuItem.Text = "4. 综合结果重分类与成图...";
            // 
            // toolStripSeparatorEco1
            // 
            this.toolStripSeparatorEco1.Name = "toolStripSeparatorEco1";
            this.toolStripSeparatorEco1.Size = new System.Drawing.Size(343, 6);
            // 
            // 中国五因子自动化工作台ToolStripMenuItem
            // 
            this.中国五因子自动化工作台ToolStripMenuItem.Name = "中国五因子自动化工作台ToolStripMenuItem";
            this.中国五因子自动化工作台ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.中国五因子自动化工作台ToolStripMenuItem.Text = "中国五因子自动化工作台（全国双尺度/AHP）...";
            // 
            // 遥感与地形预处理工作台ToolStripMenuItem
            // 
            this.遥感与地形预处理工作台ToolStripMenuItem.Name = "遥感与地形预处理工作台ToolStripMenuItem";
            this.遥感与地形预处理工作台ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.遥感与地形预处理工作台ToolStripMenuItem.Text = "遥感与地形预处理工作台（手动批处理）...";
            // 
            // 数据源与缓存设置ToolStripMenuItem
            // 
            this.数据源与缓存设置ToolStripMenuItem.Name = "数据源与缓存设置ToolStripMenuItem";
            this.数据源与缓存设置ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.数据源与缓存设置ToolStripMenuItem.Text = "数据源与缓存设置（离线/云端 COS）...";
            // 
            // 检查Python扩展环境ToolStripMenuItem
            // 
            this.检查Python扩展环境ToolStripMenuItem.Name = "检查Python扩展环境ToolStripMenuItem";
            this.检查Python扩展环境ToolStripMenuItem.Size = new System.Drawing.Size(346, 24);
            this.检查Python扩展环境ToolStripMenuItem.Text = "检查 Python 扩展环境...";
            // 
            // 帮助ToolStripMenuItem
            // 
            this.帮助ToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.操作说明ToolStripMenuItem,
            this.关于ToolStripMenuItem});
            this.帮助ToolStripMenuItem.Name = "帮助ToolStripMenuItem";
            this.帮助ToolStripMenuItem.Size = new System.Drawing.Size(51, 24);
            this.帮助ToolStripMenuItem.Text = "帮助";
            // 
            // 操作说明ToolStripMenuItem
            // 
            this.操作说明ToolStripMenuItem.Name = "操作说明ToolStripMenuItem";
            this.操作说明ToolStripMenuItem.Size = new System.Drawing.Size(144, 24);
            this.操作说明ToolStripMenuItem.Text = "操作说明";
            // 
            // 关于ToolStripMenuItem
            // 
            this.关于ToolStripMenuItem.Name = "关于ToolStripMenuItem";
            this.关于ToolStripMenuItem.Size = new System.Drawing.Size(144, 24);
            this.关于ToolStripMenuItem.Text = "关于";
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
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorFile1;
        private System.Windows.Forms.ToolStripMenuItem 平移ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 全图显示ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 上一视图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 下一视图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorMap1;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorMap2;
        private System.Windows.Forms.ToolStripMenuItem 图层渲染ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 唯一值渲染ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 分级色彩ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 点密度渲染ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 栅格灰度拉伸ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 数据编辑ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 开始编辑ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 选择要素ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 新增要素ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 编辑节点ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 合并选中要素ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 删除选中要素ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 编辑属性ToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorEdit1;
        private System.Windows.Forms.ToolStripMenuItem 撤销ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 恢复ToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorEdit2;
        private System.Windows.Forms.ToolStripMenuItem 保存编辑ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 结束编辑ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 查询与统计ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem SQL属性查询ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 分类统计与柱状图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 数据质量与拓扑检查ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 生态因子图像裁剪ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 生态因子重分类ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 生态因子加权评价ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 综合结果重分类与成图ToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparatorEco1;
        private System.Windows.Forms.ToolStripMenuItem 中国五因子自动化工作台ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 遥感与地形预处理工作台ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 数据源与缓存设置ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 检查Python扩展环境ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 帮助ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 操作说明ToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem 关于ToolStripMenuItem;
    }
}

