/* ============================================================================
 * 文件名：Form1.cs
 * 【所属模块与职责】桌面端主窗体（业务入口与事件中枢），负责地图文档/矢量/栅格/表格加载、
 *   浏览量测、主图与鹰眼联动、图层目录右键菜单、顶部 7 组菜单事件绑定，以及各子功能窗体调度。
 *   注：axToolbarControl1 内部 ArcGIS 工具图标受 ArcObjects 机制约束须在 Form1_Load 中调用 RemoveAll() + AddItem() 动态加载。
 * 【上游谁调用本文件】由 Program.cs 的 RunDesktop() 启动并显示（也可携带演示启动参数调用 ApplyDemoStartup）。
 * 【本文件向下调用谁】
 *   - 渲染/统计/质检/表格：LayerRendererDialog、CategoryStatistics、DataQualityCheckDialog、ProjectDialogs；
 *   - 矢量编辑：Editing\EngineEditService；
 *   - 桌面生态四步：Eco\EcoClipDialog、EcoReclassDialog、EcoWeightedOverlayDialog → EcoRasterService；
 *   - Python 自动化工作台：Workflow\ChinaEcoWorkbenchForm、WorkflowWorkbenchForm、DataSourceSettingsDialog、RasterAutoLoader。
 * 【核心运行流程】1.绑定 ArcGIS 运行时并 InitializeComponent() → 2.Form1_Load 联动目录/工具栏并绑定 7 组菜单事件
 *   → 3.尝试自动加载 World.mxd 示例图 → 4.响应菜单或右键点击，调用对应对话框/服务并用 RasterAutoLoader 回图。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Controls;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.Geodatabase;
using ESRI.ArcGIS.Geometry;
using ESRI.ArcGIS.Output;
using ESRI.ArcGIS.SystemUI;
using IOPath = System.IO.Path;
using GeoAutoWorkflowGIS.Workflow;
using GeoAutoWorkflowGIS.Editing;
using GeoAutoWorkflowGIS.Eco;

namespace GeoAutoWorkflowGIS
{
    /// <summary>
    /// 主窗体，集中完成地图加载、浏览、图层控制、鹰眼、查询、统计和编辑入口。
    /// </summary>
    public partial class Form1 : Form
    {
        private WorkflowWorkbenchForm workflowWorkbench;
        private ChinaEcoWorkbenchForm chinaEcoWorkbench;
        private ILayer contextLayer; // 保存目录中选中的图层。
        private ContextMenuStrip layerContextMenu; // 保存图层右键菜单。
        private bool synchronizingOverview; // 防止主地图与鹰眼刷新事件互相递归调用。

        /// <summary>
        /// 初始化窗体，并在任何 ArcObjects 控件创建前绑定运行时。
        /// </summary>
        public Form1()
        {
            if (!ESRI.ArcGIS.RuntimeManager.Bind(ESRI.ArcGIS.ProductCode.EngineOrDesktop))
            {
                throw new InvalidOperationException("无法绑定 ArcGIS Engine 或 Desktop 运行时。");
            }

            InitializeComponent(); // 创建窗体中的全部 Windows Forms 与 ArcObjects 控件。
        }

        /// <summary>
        /// 窗体加载时完成所有控件联动、工具栏配置和扩展菜单创建。
        /// </summary>
        private void Form1_Load(object sender, EventArgs e)
        {
            Text = "GeoAutoWorkflowGIS - 遥感与GIS自动化处理桌面系统"; // 设置用户可识别的窗口标题。

            axTOCControl1.SetBuddyControl(axMapControl1); // 让目录控件显示主地图中的图层。
            axTOCControl1.Update(); // 立即刷新目录控件。
            axToolbarControl1.SetBuddyControl(axMapControl1); // 让工具栏工具默认作用于主地图。

            ConfigureToolbar(); // 重新配置工具栏，避免沿用模板中不确定的按钮组合。
            BuildLayerContextMenu(); // 创建目录图层右键菜单。
            ConfigureEditing(); // 绑定设计器“数据编辑”菜单项与撤销/恢复状态逻辑。
            WireMenuCommands(); // 为设计器中全部 7 组顶部菜单项绑定实际点击与展开事件。

            axMapControl1.OnExtentUpdated += axMapControl1_OnExtentUpdated; // 主地图范围变化时同步鹰眼矩形。
            axMapControl2.OnMouseDown += axMapControl2_OnMouseDown;
            axMapControl2.OnMouseMove += axMapControl2_OnMouseMove;

            axTOCControl1.Update(); // 绑定完成后再次刷新目录。
            TryLoadSampleMap(); // 若随程序提供了测试数据，则自动加载 World 示例地图。
        }

        /// <summary>
        /// 尝试从程序输出目录加载随项目提供的 World.mxd 示例数据。
        /// </summary>
        private void TryLoadSampleMap()
        {
            string samplePath = WorkflowRuntimeSettings.FindTestFile(@"basic_gis\World\World.mxd");
            if (samplePath.Length == 0)
                samplePath = WorkflowRuntimeSettings.FindTestFile(@"World\World.mxd");
            if (samplePath.Length > 0) LoadMapDocument(samplePath);
        }

        /// <summary>
        /// 配置工具栏中的导航、识别、量测和数据编辑命令。
        /// </summary>
        private void ConfigureToolbar()
        {
            axToolbarControl1.RemoveAll(); // 清空模板自带的工具栏项，确保功能顺序固定。

            AddToolbarItem("esriControls.ControlsMapZoomInTool", true); // 添加地图放大工具。
            AddToolbarItem("esriControls.ControlsMapZoomOutTool", false); // 添加地图缩小工具。
            AddToolbarItem("esriControls.ControlsMapPanTool", false); // 添加地图平移工具。
            AddToolbarItem("esriControls.ControlsMapFullExtentCommand", false); // 添加全图显示命令。
            AddToolbarItem("esriControls.ControlsMapZoomToLastExtentBackCommand", false); // 添加上一视图。
            AddToolbarItem("esriControls.ControlsMapZoomToLastExtentForwardCommand", false); // 添加下一视图。
            AddToolbarItem("esriControls.ControlsMapIdentifyTool", false); // 添加要素识别工具。
            AddToolbarItem("esriControls.ControlsMapMeasureTool", false); // 添加距离与面积量测工具。

            AddToolbarItem("esriControls.ControlsEditingEditorMenu", true); // 添加编辑开始、保存、结束菜单。
            AddToolbarItem("esriControls.ControlsEditingEditTool", false); // 添加选择并编辑要素工具。
            AddToolbarItem("esriControls.ControlsEditingSketchTool", false); // 添加新增或修改草图工具。
            AddToolbarItem("esriControls.ControlsEditingTargetToolControl", false); // 添加编辑目标图层选择器。
            AddToolbarItem("esriControls.ControlsEditingTaskToolControl", false); // 添加编辑任务选择器。
            AddToolbarItem("esriControls.ControlsEditingAttributeCommand", false); // 添加属性编辑命令。
            AddToolbarItem("esriControls.ControlsEditingClearCommand", false); // 添加删除选中要素命令。
            undoCommand = AddToolbarItem("esriControls.ControlsUndoCommand", false); // 添加撤销命令。
            redoCommand = AddToolbarItem("esriControls.ControlsRedoCommand", false); // 添加恢复命令。
        }

        /// <summary>
        /// 安全地向工具栏添加一个 ArcObjects 标准命令。
        /// </summary>
        private ICommand AddToolbarItem(string progId, bool beginGroup)
        {
            try
            {
                int index = axToolbarControl1.AddItem(
                    progId, // ArcObjects 标准命令的 ProgID。
                    -1, // 默认插入到工具栏末尾。
                    -1, // 使用命令自身的默认分组。
                    false, // 初始状态下不默认选中该命令。
                    0, // 使用默认分组间距。
                    esriCommandStyles.esriCommandStyleIconOnly); // 使用图标模式节省空间。
                return axToolbarControl1.GetItem(index).Command;
            }
            catch
            {
                // 某些编辑命令可能受扩展许可限制；缺失时忽略，不能阻止主程序启动。
                return null;
            }
        }

        /// <summary>
        /// 为 Form1.Designer.cs 中声明的全部顶部菜单项绑定点击与下拉展开事件（不动态增删菜单，避免重复）。
        /// </summary>
        private void WireMenuCommands()
        {
            放大地图ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapZoomInTool", true); };
            缩小地图ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapZoomOutTool", true); };
            平移ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapPanTool", true); };
            全图显示ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapFullExtentCommand", false); };
            上一视图ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapZoomToLastExtentBackCommand", false); };
            下一视图ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapZoomToLastExtentForwardCommand", false); };
            地图控制ToolStripMenuItem.DropDownOpening += delegate
            {
                移动图层ToolStripMenuItem.Enabled = 移除图层ToolStripMenuItem.Enabled = contextLayer != null;
            };
            保存地图ToolStripMenuItem.Click += SaveMapCopy;
            输出地图ToolStripMenuItem.Click += ExportMap;
            要素识别ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapIdentifyTool", true); };
            距离量测ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapMeasureTool", true); };
            面积量测ToolStripMenuItem.Click += delegate { ActivateCommand("esriControls.ControlsMapMeasureTool", true); };
            清楚所选要素ToolStripMenuItem.Click += ClearSelection;

            上移一层ToolStripMenuItem.Click += delegate { MoveLayerByOffset(-1); };
            下移一层ToolStripMenuItem.Click += delegate { MoveLayerByOffset(1); };
            移至顶层ToolStripMenuItem.Click += delegate { MoveLayerToBoundary(true); };
            移至底层ToolStripMenuItem.Click += delegate { MoveLayerToBoundary(false); };
            移除图层ToolStripMenuItem.Click += RemoveContextLayer;

            唯一值渲染ToolStripMenuItem.Click += delegate { OpenLayerRenderer(LayerRenderMode.UniqueValue); };
            分级色彩ToolStripMenuItem.Click += delegate { OpenLayerRenderer(LayerRenderMode.GraduatedColor); };
            点密度渲染ToolStripMenuItem.Click += delegate { OpenLayerRenderer(LayerRenderMode.DotDensity); };
            栅格灰度拉伸ToolStripMenuItem.Click += delegate { OpenLayerRenderer(LayerRenderMode.GrayscaleStretch); };

            SQL属性查询ToolStripMenuItem.Click += RunSqlQuery;
            分类统计与柱状图ToolStripMenuItem.Click += RunCategoryStatistics;
            数据质量与拓扑检查ToolStripMenuItem.Click += RunDataQualityCheck;

            生态因子图像裁剪ToolStripMenuItem.Click += delegate { RunEco(new EcoClipDialog(axMapControl1.Map)); };
            生态因子重分类ToolStripMenuItem.Click += delegate { RunEco(new EcoReclassDialog(axMapControl1.Map)); };
            生态因子加权评价ToolStripMenuItem.Click += delegate { RunEco(new EcoWeightedOverlayDialog(axMapControl1.Map)); };
            综合结果重分类与成图ToolStripMenuItem.Click += delegate { RunEco(new EcoReclassDialog(axMapControl1.Map, null, true)); };
            中国五因子自动化工作台ToolStripMenuItem.Click += delegate { OpenChinaEcoWorkbench(); };
            遥感与地形预处理工作台ToolStripMenuItem.Click += delegate { OpenWorkflowWorkbench(false); };
            数据源与缓存设置ToolStripMenuItem.Click += delegate { OpenDataSourceSettings(); };
            检查Python扩展环境ToolStripMenuItem.Click += delegate { OpenWorkflowWorkbench(true); };

            操作说明ToolStripMenuItem.Click += ShowQuickHelp;
            关于ToolStripMenuItem.Click += ShowAbout;
        }

        /// <summary>
        /// 统一弹出生态敏感性桌面步骤对话框；执行成功后自动将生成的 TIFF 加载回主地图。
        /// </summary>
        private void RunEco(EcoDialog dialog)
        {
            using (dialog)
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                LoadEcoResult(dialog.OutputPath, dialog.RenderHint, dialog.ClassLabels);
            }
        }

        /// <summary>
        /// 复用 Workflow 模块的 RasterAutoLoader 将生态分析结果按渲染提示（连续/分类）自动加载并同步鹰眼。
        /// </summary>
        private void LoadEcoResult(string path, string hint, string[] labels)
        {
            var item = new WorkflowLayerOutput { Path = path, RenderHint = hint, ClassLabels = labels,
                Role = hint == "categorical" ? "sensitivity_class" : null };
            var loader = new RasterAutoLoader(axMapControl1, axTOCControl1, SyncWorkflowOverview);
            RasterLoadResult result = loader.LoadWorkflowLayers(new[] { item }, false);
            if (result.Warnings.Count > 0)
                MessageBox.Show(this, String.Join("\n", result.Warnings), "结果已保存，请检查图层显示");
        }

        private EngineEditService edits;
        private ICommand undoCommand, redoCommand;

        /// <summary>
        /// 为“数据编辑”下拉项绑定统一异常捕获与地图刷新包装逻辑。
        /// </summary>
        private void BindEditAction(ToolStripItem item, Action action)
        {
            string title = item.Text;
            item.Click += delegate
            {
                try
                {
                    action();
                    RefreshMapAndToc();
                }
                catch (Exception error) { MessageBox.Show(this, error.Message, title); }
            };
        }

        /// <summary>
        /// 初始化 EngineEditService，绑定设计器“数据编辑”菜单项、状态联动与关闭前保存提示。
        /// </summary>
        private void ConfigureEditing()
        {
            edits = new EngineEditService();
            BindEditAction(开始编辑ToolStripMenuItem, delegate { edits.Start(axMapControl1.Map, contextLayer); });
            BindEditAction(选择要素ToolStripMenuItem, delegate { ActivateCommand("esriControls.ControlsEditingEditTool", true); });
            BindEditAction(新增要素ToolStripMenuItem, delegate
            {
                edits.SetSketchTask(false);
                ActivateCommand("esriControls.ControlsEditingSketchTool", true);
            });
            BindEditAction(编辑节点ToolStripMenuItem, delegate
            {
                edits.SetSketchTask(true);
                ActivateCommand("esriControls.ControlsEditingEditTool", true);
            });
            BindEditAction(合并选中要素ToolStripMenuItem, edits.Merge);
            BindEditAction(删除选中要素ToolStripMenuItem, edits.Delete);
            BindEditAction(编辑属性ToolStripMenuItem, delegate { edits.Attributes(this); });
            BindEditAction(撤销ToolStripMenuItem, delegate { undoCommand.OnClick(); });
            BindEditAction(恢复ToolStripMenuItem, delegate { redoCommand.OnClick(); });
            BindEditAction(保存编辑ToolStripMenuItem, edits.Save);
            BindEditAction(结束编辑ToolStripMenuItem, delegate { edits.End(this); });
            数据编辑ToolStripMenuItem.DropDownOpening += delegate
            {
                bool editing = edits.Editing;
                foreach (ToolStripItem item in 数据编辑ToolStripMenuItem.DropDownItems) item.Enabled = editing;
                开始编辑ToolStripMenuItem.Enabled = edits.CanStart;
                撤销ToolStripMenuItem.Enabled = editing && undoCommand != null && undoCommand.Enabled;
                恢复ToolStripMenuItem.Enabled = editing && redoCommand != null && redoCommand.Enabled;
            };
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                try { if (!edits.End(this)) args.Cancel = true; }
                catch (Exception error) { args.Cancel = true; MessageBox.Show(this, error.Message, "结束编辑"); }
            };
        }

        /// <summary>
        /// 创建目录图层右键菜单。
        /// </summary>
        private void BuildLayerContextMenu()
        {
            layerContextMenu = new ContextMenuStrip(); // 创建新的右键菜单。

            ToolStripMenuItem moveMenu = new ToolStripMenuItem("移动图层"); // 创建图层移动二级菜单。
            moveMenu.DropDownItems.Add("上移一层", null, delegate { MoveLayerByOffset(-1); }); // 上移一层。
            moveMenu.DropDownItems.Add("移至顶层", null, delegate { MoveLayerToBoundary(true); }); // 移至顶层。
            moveMenu.DropDownItems.Add("下移一层", null, delegate { MoveLayerByOffset(1); }); // 下移一层。
            moveMenu.DropDownItems.Add("移至底层", null, delegate { MoveLayerToBoundary(false); }); // 移至底层。

            ToolStripMenuItem removeMenu = new ToolStripMenuItem("移除图层", null, RemoveContextLayer); // 创建移除图层菜单。
            ToolStripMenuItem tableMenu = new ToolStripMenuItem("打开属性表", null, OpenAttributeTable); // 创建属性表菜单。
            ToolStripMenuItem exportMenu = new ToolStripMenuItem("导出数据", null, ExportContextLayer); // 创建导出数据菜单。

            ToolStripMenuItem renderMenu = new ToolStripMenuItem("渲染"); // 创建渲染二级菜单。
            ToolStripItem unique = renderMenu.DropDownItems.Add("唯一值渲染", null, delegate { OpenLayerRenderer(LayerRenderMode.UniqueValue, contextLayer); });
            ToolStripItem graduated = renderMenu.DropDownItems.Add("分级色彩", null, delegate { OpenLayerRenderer(LayerRenderMode.GraduatedColor, contextLayer); });
            ToolStripItem dots = renderMenu.DropDownItems.Add("点密度渲染", null, delegate { OpenLayerRenderer(LayerRenderMode.DotDensity, contextLayer); });
            ToolStripItem stretch = renderMenu.DropDownItems.Add("灰度拉伸", null, delegate { OpenLayerRenderer(LayerRenderMode.GrayscaleStretch, contextLayer); });

            layerContextMenu.Items.Add(moveMenu); // 添加移动菜单。
            layerContextMenu.Items.Add(removeMenu); // 添加移除菜单。
            layerContextMenu.Items.Add(tableMenu); // 添加属性表菜单。
            layerContextMenu.Items.Add(exportMenu); // 添加导出菜单。
            layerContextMenu.Items.Add(renderMenu); // 添加渲染菜单。
            ToolStripItem reclass = layerContextMenu.Items.Add("重分类...", null, delegate
            {
                RunEco(new EcoReclassDialog(axMapControl1.Map, contextLayer));
            });
            layerContextMenu.Opening += delegate
            {
                bool isFeatureLayer = contextLayer is IFeatureLayer; // 判断当前右键对象是否为矢量图层。
                tableMenu.Enabled = isFeatureLayer; // 只有矢量图层能够打开属性表。
                exportMenu.Enabled = contextLayer is IFeatureLayer || contextLayer is IRasterLayer; // 矢量和栅格都允许导出。
                renderMenu.Enabled = graduated.Enabled = LayerRendererDialog.Supports(contextLayer, LayerRenderMode.GraduatedColor);
                unique.Enabled = LayerRendererDialog.Supports(contextLayer, LayerRenderMode.UniqueValue);
                dots.Enabled = LayerRendererDialog.Supports(contextLayer, LayerRenderMode.DotDensity);
                reclass.Enabled = contextLayer is IRasterLayer;
                stretch.Enabled = LayerRendererDialog.Supports(contextLayer, LayerRenderMode.GrayscaleStretch);
            };
        }

        /// <summary>
        /// 打开统一图层渲染配置窗口，支持矢量与栅格四种符号化方式。
        /// </summary>
        private void OpenLayerRenderer(LayerRenderMode mode, ILayer preselected = null)
        {
            try
            {
                using (LayerRendererDialog dialog = new LayerRendererDialog(axMapControl1.Map, mode, RefreshMapAndToc, preselected))
                {
                    dialog.ShowDialog(this);
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "图层渲染");
            }
        }

        /// <summary>
        /// 打开（或激活已打开的）V2 中国地区五因子生态敏感性自动化评价工作台。
        /// </summary>
        private void OpenChinaEcoWorkbench()
        {
            try
            {
                if (chinaEcoWorkbench == null || chinaEcoWorkbench.IsDisposed)
                {
                    string path = WorkflowRuntimeSettings.SettingsPath();
                    RasterAutoLoader loader = new RasterAutoLoader(axMapControl1, axTOCControl1, SyncWorkflowOverview);
                    chinaEcoWorkbench = new ChinaEcoWorkbenchForm(WorkflowRuntimeSettings.LoadOrDefault(path),
                        path, loader.LoadWorkflowLayers, delegate { ExportMap(this, EventArgs.Empty); });
                    chinaEcoWorkbench.FormClosed += delegate { chinaEcoWorkbench = null; };
                    chinaEcoWorkbench.Show(this);
                }
                if (chinaEcoWorkbench.WindowState == FormWindowState.Minimized)
                    chinaEcoWorkbench.WindowState = FormWindowState.Normal;
                chinaEcoWorkbench.Activate();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "中国五因子生态敏感性自动化工作台");
            }
        }

        /// <summary>
        /// 打开数据源与本地切片缓存设置对话框（切换离线包/公开 URL/私有 COS）。
        /// </summary>
        private void OpenDataSourceSettings()
        {
            try
            {
                string path = WorkflowRuntimeSettings.SettingsPath();
                WorkflowRuntimeSettings runtime = WorkflowRuntimeSettings.LoadOrDefault(path);
                using (DataSourceSettingsDialog dialog = new DataSourceSettingsDialog(runtime, path))
                {
                    dialog.ShowDialog(this);
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "数据源与缓存设置");
            }
        }

        /// <summary>
        /// 打开（或激活）通用自动化批处理工作台，可选启动时立即检查 Python 环境。
        /// </summary>
        private void OpenWorkflowWorkbench(bool checkEnvironment)
        {
            try
            {
                if (workflowWorkbench == null || workflowWorkbench.IsDisposed)
                {
                    string path = WorkflowRuntimeSettings.SettingsPath();
                    RasterAutoLoader loader = new RasterAutoLoader(axMapControl1, axTOCControl1, SyncWorkflowOverview);
                    workflowWorkbench = new WorkflowWorkbenchForm(WorkflowRuntimeSettings.LoadOrDefault(path),
                        path, loader.LoadWorkflowLayers, delegate { ExportMap(this, EventArgs.Empty); });
                    workflowWorkbench.FormClosed += delegate { workflowWorkbench = null; };
                    workflowWorkbench.Show(this);
                }
                if (workflowWorkbench.WindowState == FormWindowState.Minimized)
                    workflowWorkbench.WindowState = FormWindowState.Normal;
                workflowWorkbench.Activate();
                if (checkEnvironment) workflowWorkbench.CheckEnvironment(true);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "自动化处理工作台");
            }
        }

        internal void ApplyDemoStartup(string resultPath, bool openWorkbench, int preset)
        {
            try
            {
                WorkflowRunResult result = null;
                RasterLoadResult loaded = null;
                if (resultPath != null)
                {
                    result = WorkflowRunResult.Load(resultPath);
                    loaded = new RasterAutoLoader(axMapControl1, axTOCControl1, SyncWorkflowOverview)
                        .LoadWorkflowLayers(result.Layers, false);
                }
                if (openWorkbench)
                {
                    OpenWorkflowWorkbench(false);
                    if (workflowWorkbench != null) workflowWorkbench.ShowStartupResult(preset, result, loaded);
                }
                else if (loaded != null && loaded.LoadedLayers.Count == 0)
                    MessageBox.Show(this, "未加载任何图层。\n" + String.Join("\n", new List<string>(loaded.Warnings).ToArray()), "工作流结果");
            }
            catch (Exception error) { MessageBox.Show(this, error.Message, "加载演示数据"); }
        }

        /// <summary>
        /// 将主地图当前全部图层逆序同步到鹰眼地图，确保工作流新加载图层在鹰眼中同步显示。
        /// </summary>
        private void SyncWorkflowOverview()
        {
            IMap main = axMapControl1.Map;
            IMap overview = axMapControl2.Map;
            if (!System.Object.ReferenceEquals(main, overview))
            {
                synchronizingOverview = true;
                try
                {
                    overview.ClearLayers();
                    overview.SpatialReference = main.SpatialReference;
                    for (int i = main.LayerCount - 1; i >= 0; i--)
                        overview.AddLayer(main.get_Layer(i));
                }
                finally { synchronizingOverview = false; }
            }
            if (overview.LayerCount > 0) RefreshMapAndToc();
            else axMapControl2.ActiveView.Refresh();
        }

        /// <summary>
        /// 通过 ProgID 激活 ArcObjects 标准命令或工具。
        /// </summary>
        private void ActivateCommand(string progId, bool isTool)
        {
            try
            {
                Type commandType = Type.GetTypeFromProgID(progId); // 根据 ProgID 获取 COM 命令类型。
                if (commandType == null)
                {
                    return; // 当前安装环境不存在该命令时直接返回。
                }

                ICommand command = Activator.CreateInstance(commandType) as ICommand; // 创建命令对象。
                if (command == null)
                {
                    return; // 创建失败时不继续。
                }

                command.OnCreate(axMapControl1.Object); // 将命令连接到主地图控件。
                command.OnClick(); // 执行普通命令；工具类命令同时切换 CurrentTool。

                ITool tool = command as ITool; // 尝试将命令转换为地图工具。
                if (isTool && tool != null)
                {
                    axMapControl1.CurrentTool = tool; // 设置当前地图工具。
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "工具启动失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 打开 MXD 地图文档，并同步 TOC 和鹰眼地图。
        /// </summary>
        private void 打开文件ToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog(); // 创建文件选择对话框。
            dialog.Title = "打开地图文档"; // 设置标题。
            dialog.Filter = "地图文档 (*.mxd)|*.mxd"; // 限制为 MXD 文件。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时直接返回。
            }

            LoadMapDocument(dialog.FileName); // 调用统一的 MXD 加载流程。
        }

        /// <summary>
        /// 执行 MXD 加载、控件绑定、鹰眼初始化和全图显示。
        /// </summary>
        private void LoadMapDocument(string fileName)
        {
            try
            {
                axMapControl1.LoadMxFile(fileName); // 将 MXD 加载到主地图控件。
                contextLayer = null; // 原图层已不属于当前地图。
                axTOCControl1.SetBuddyControl(axMapControl1); // 确保目录始终绑定主地图。
                axToolbarControl1.SetBuddyControl(axMapControl1); // 确保工具栏始终作用于主地图。

                axMapControl2.LoadMxFile(fileName); // 将同一 MXD 加载到鹰眼地图。
                axMapControl2.Extent = axMapControl2.FullExtent; // 鹰眼地图始终显示全图范围。

                axTOCControl1.Update(); // 刷新图层目录。
                axMapControl1.ActiveView.Refresh(); // 刷新主地图。
                DrawOverviewRectangle(); // 绘制主地图范围矩形。
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "MXD 加载失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 加载 SHP 文件，并同时加入主地图和鹰眼地图。
        /// </summary>
        private void 打开shpToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog(); // 创建文件选择框。
            dialog.Title = "添加矢量数据"; // 设置标题。
            dialog.Filter = "Shapefile (*.shp)|*.shp"; // 限制为 SHP。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                string directory = IOPath.GetDirectoryName(dialog.FileName); // 提取 SHP 所在目录。
                string fileName = IOPath.GetFileName(dialog.FileName); // 提取 SHP 文件名。
                axMapControl1.AddShapeFile(directory, fileName); // 加入主地图。
                axMapControl2.AddShapeFile(directory, fileName); // 加入鹰眼地图。
                axTOCControl1.Update(); // 更新目录。
                axMapControl1.ActiveView.Refresh(); // 刷新主地图。
                axMapControl2.Extent = axMapControl2.FullExtent; // 鹰眼显示全图。
                DrawOverviewRectangle(); // 重画主图范围框。
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "SHP 加载失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 加载 GeoTIFF、IMG、JPG 等栅格数据。
        /// </summary>
        private void 打开tifToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog(); // 创建文件选择框。
            dialog.Title = "添加栅格数据"; // 设置标题。
            dialog.Filter = "栅格数据 (*.tif;*.tiff;*.img;*.jpg;*.jpeg;*.png;*.bmp)|*.tif;*.tiff;*.img;*.jpg;*.jpeg;*.png;*.bmp|所有文件 (*.*)|*.*"; // 支持常用栅格格式。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                IRasterLayer mainRasterLayer = new RasterLayerClass(); // 创建主地图栅格图层。
                mainRasterLayer.CreateFromFilePath(dialog.FileName); // 根据文件路径初始化图层。
                mainRasterLayer.Name = IOPath.GetFileNameWithoutExtension(dialog.FileName); // 使用文件名作为图层名。
                axMapControl1.AddLayer(mainRasterLayer); // 将栅格加入主地图。

                IRasterLayer overviewRasterLayer = new RasterLayerClass(); // 创建鹰眼地图栅格图层。
                overviewRasterLayer.CreateFromFilePath(dialog.FileName); // 根据同一路径初始化鹰眼图层。
                axMapControl2.AddLayer(overviewRasterLayer); // 将栅格加入鹰眼地图。

                axTOCControl1.Update(); // 更新图层目录。
                axMapControl1.ActiveView.Refresh(); // 刷新主地图。
                axMapControl2.Extent = axMapControl2.FullExtent; // 鹰眼显示全图。
                DrawOverviewRectangle(); // 更新鹰眼范围框。
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "栅格数据加载失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 打开当前上下文图层的属性表。
        /// </summary>
        private void OpenAttributeTable(object sender, EventArgs e)
        {
            IFeatureLayer featureLayer = contextLayer as IFeatureLayer; // 将右键图层转换为要素图层。
            if (featureLayer == null)
            {
                MessageBox.Show(this, "请先在目录中右键一个矢量图层。", "提示");
                return;
            }

            try
            {
                DataTable table = BuildAttributeTable(featureLayer, null, 5000); // 最多读取 5000 条记录，保证基本演示流畅。
                TableViewDialog dialog = new TableViewDialog(featureLayer.Name + " 属性表", table); // 创建通用表格窗口。
                dialog.ShowDialog(this); // 模态显示属性表。
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "属性表读取失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 将要素类属性读取为 DataTable。
        /// </summary>
        private DataTable BuildAttributeTable(IFeatureLayer featureLayer, IQueryFilter queryFilter, int maximumRows)
        {
            IFeatureClass featureClass = featureLayer.FeatureClass; // 获取要素类。
            IFields fields = featureClass.Fields; // 获取字段集合。
            DataTable table = new DataTable(featureLayer.Name); // 创建保存属性结果的数据表。

            for (int fieldIndex = 0; fieldIndex < fields.FieldCount; fieldIndex++)
            {
                IField field = fields.get_Field(fieldIndex); // 获取当前字段定义。
                if (!FieldSelectionDialog.IsVisibleField(field))
                {
                    continue; // 不显示几何、Blob 和栅格字段。
                }

                string columnName = field.Name; // 使用真实字段名。
                int suffix = 1; // 为重复列名准备后缀。
                while (table.Columns.Contains(columnName))
                {
                    columnName = field.Name + "_" + suffix; // 避免 DataTable 列名冲突。
                    suffix++;
                }
                table.Columns.Add(columnName, typeof(string)); // 为简化显示，所有单元格统一按文本保存。
            }

            IFeatureCursor cursor = featureClass.Search(queryFilter, false); // 执行非回收查询。
            try
            {
                IFeature feature = null; // 保存当前要素。
                int rowCount = 0; // 记录已读取行数。
                while ((feature = cursor.NextFeature()) != null && rowCount < maximumRows)
                {
                    DataRow row = table.NewRow(); // 创建新数据行。
                    int columnIndex = 0; // 记录 DataTable 当前列。

                    for (int fieldIndex = 0; fieldIndex < fields.FieldCount; fieldIndex++)
                    {
                        IField field = fields.get_Field(fieldIndex); // 读取字段定义。
                        if (!FieldSelectionDialog.IsVisibleField(field))
                        {
                            continue; // 与建立列时保持同样过滤规则。
                        }

                        object value = feature.get_Value(fieldIndex); // 读取字段值。
                        row[columnIndex] = value == null || value == DBNull.Value ? string.Empty : Convert.ToString(value); // 空值显示为空白。
                        columnIndex++;
                    }

                    table.Rows.Add(row); // 加入数据表。
                    rowCount++;
                }
            }
            finally
            {
                if (cursor != null)
                {
                    Marshal.FinalReleaseComObject(cursor); // 及时释放 COM 游标。
                }
            }

            return table; // 返回表格数据。
        }

        /// <summary>
        /// 根据右键图层类型导出 Shapefile 或栅格文件。
        /// </summary>
        private void ExportContextLayer(object sender, EventArgs e)
        {
            if (contextLayer is IFeatureLayer)
            {
                ExportShapefile((IFeatureLayer)contextLayer); // 导出矢量数据。
            }
            else if (contextLayer is IRasterLayer)
            {
                ExportRaster((IRasterLayer)contextLayer); // 导出栅格数据。
            }
        }

        /// <summary>
        /// 通过复制 Shapefile 组成文件实现基础导出。
        /// </summary>
        private void ExportShapefile(IFeatureLayer featureLayer)
        {
            IDataset dataset = featureLayer.FeatureClass as IDataset; // 获取要素类数据集。
            if (dataset == null || dataset.Workspace == null)
            {
                MessageBox.Show(this, "当前矢量图层不支持文件级导出。", "提示");
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog(); // 创建保存对话框。
            dialog.Title = "导出 Shapefile"; // 设置标题。
            dialog.Filter = "Shapefile (*.shp)|*.shp"; // 限制输出格式。
            dialog.FileName = featureLayer.Name + ".shp"; // 提供默认文件名。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                string sourceBase = IOPath.Combine(dataset.Workspace.PathName, dataset.Name); // 组合源数据路径。
                if (!sourceBase.EndsWith(".shp", StringComparison.OrdinalIgnoreCase))
                {
                    sourceBase += ".shp"; // 确保源路径带 SHP 扩展名。
                }

                string targetBase = IOPath.Combine(
                    IOPath.GetDirectoryName(dialog.FileName),
                    IOPath.GetFileNameWithoutExtension(dialog.FileName)); // 构造目标文件基础路径。

                string[] sidecarExtensions = new string[] { ".shp", ".shx", ".dbf", ".prj", ".sbn", ".sbx", ".cpg", ".xml" }; // 列出 Shapefile 常见组成文件。
                foreach (string extension in sidecarExtensions)
                {
                    string sourceFile = IOPath.ChangeExtension(sourceBase, extension); // 得到某个组成文件路径。
                    if (File.Exists(sourceFile))
                    {
                        File.Copy(sourceFile, targetBase + extension, true); // 复制存在的组成文件。
                    }
                }

                MessageBox.Show(this, "Shapefile 导出完成。\n" + dialog.FileName, "完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "导出失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 通过复制栅格源文件实现基础导出。
        /// </summary>
        private void ExportRaster(IRasterLayer rasterLayer)
        {
            if (string.IsNullOrEmpty(rasterLayer.FilePath) || !File.Exists(rasterLayer.FilePath))
            {
                MessageBox.Show(this, "当前栅格图层不是可复制的文件型栅格。", "提示");
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog(); // 创建保存对话框。
            dialog.Title = "导出栅格数据"; // 设置标题。
            dialog.Filter = "TIFF 图像 (*.tif)|*.tif|所有文件 (*.*)|*.*"; // 默认导出为 TIFF 文件。
            dialog.FileName = IOPath.GetFileName(rasterLayer.FilePath); // 使用原文件名作为默认值。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                File.Copy(rasterLayer.FilePath, dialog.FileName, true); // 复制栅格源文件。
                MessageBox.Show(this, "栅格数据导出完成。\n" + dialog.FileName, "完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "栅格导出失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 通过简单调色盘生成可重复的基础图层颜色。
        /// </summary>
        private IColor CreateColor(int index)
        {
            int[][] palette = new int[][]
            {
                new int[] { 70, 130, 180 }, // 钢蓝色。
                new int[] { 60, 179, 113 }, // 海洋绿色。
                new int[] { 244, 164, 96 }, // 沙棕色。
                new int[] { 205, 92, 92 }, // 砖红色。
                new int[] { 147, 112, 219 }, // 紫色。
                new int[] { 218, 165, 32 }, // 金黄色。
                new int[] { 46, 139, 87 }, // 深绿色。
                new int[] { 255, 127, 80 }, // 珊瑚色。
                new int[] { 95, 158, 160 }, // 蓝绿色。
                new int[] { 80, 80, 80 } // 深灰色，用于边框。
            };

            int[] rgb = palette[Math.Abs(index) % palette.Length]; // 循环选择调色盘颜色。
            IRgbColor color = new RgbColorClass(); // 创建 ArcObjects RGB 颜色。
            color.Red = rgb[0]; // 设置红色分量。
            color.Green = rgb[1]; // 设置绿色分量。
            color.Blue = rgb[2]; // 设置蓝色分量。
            return color; // 返回颜色对象。
        }

        /// <summary>
        /// 执行用户输入的 SQL 属性查询并高亮结果。
        /// </summary>
        private void RunSqlQuery(object sender, EventArgs e)
        {
            QueryDialog dialog = new QueryDialog(axMapControl1.Map); // 创建查询参数对话框。
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                IFeatureLayer featureLayer = dialog.SelectedLayer as IFeatureLayer; // 获取用户选择的要素图层。
                IFeatureSelection featureSelection = featureLayer as IFeatureSelection; // 获取要素选择接口。
                IQueryFilter queryFilter = new QueryFilterClass(); // 创建属性查询过滤器。
                queryFilter.WhereClause = dialog.WhereClause; // 设置用户输入的 SQL 条件。
                featureSelection.SelectFeatures(
                    queryFilter,
                    esriSelectionResultEnum.esriSelectionResultNew,
                    false); // 选中满足条件的要素。
                axMapControl1.ActiveView.PartialRefresh(
                    esriViewDrawPhase.esriViewGeoSelection,
                    null,
                    null); // 仅刷新选择集显示。

                MessageBox.Show(
                    this,
                    "查询完成，共选中 " + featureSelection.SelectionSet.Count + " 个要素。",
                    "查询结果");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "SQL 查询失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 按分类字段统计要素数量，并可选对数值字段求和。
        /// </summary>
        private void RunCategoryStatistics(object sender, EventArgs e)
        {
            try
            {
                using (StatisticsDialog dialog = new StatisticsDialog(axMapControl1.Map))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    IRasterLayer raster = dialog.SelectedLayer as IRasterLayer;
                    DataTable table = raster != null ? CategoryStatistics.Raster(raster.Raster)
                        : CategoryStatistics.Vector(((IFeatureLayer)dialog.SelectedLayer).FeatureClass,
                            dialog.GroupFieldName, dialog.ValueFieldName);
                    using (TableViewDialog result = new TableViewDialog("分类统计结果", table, true))
                        result.ShowDialog(this);
                }
            }
            catch (Exception ex) { MessageBox.Show(this, "分类统计失败：" + ex.Message, "错误"); }
        }

        /// <summary>
        /// 弹出数据质量与拓扑检查对话框，检查空几何、自相交、面重叠、重复编号和数值越界。
        /// </summary>
        private void RunDataQualityCheck(object sender, EventArgs e)
        {
            using (DataQualityCheckDialog dialog = new DataQualityCheckDialog(axMapControl1.Map, RefreshMapAndToc))
                dialog.ShowDialog(this);
        }

        /// <summary>
        /// 清除主地图中的选择集。
        /// </summary>
        private void ClearSelection(object sender, EventArgs e)
        {
            axMapControl1.ActiveView.FocusMap.ClearSelection(); // 清除全部图层选择。
            axMapControl1.ActiveView.Refresh(); // 刷新地图。
        }

        /// <summary>
        /// 将当前上下文图层上移或下移指定层数。
        /// </summary>
        private void MoveLayerByOffset(int offset)
        {
            if (contextLayer == null)
            {
                return; // 没有右键图层时不执行。
            }

            IMap map = axMapControl1.Map; // 获取主地图。
            int currentIndex = FindLayerIndex(map, contextLayer); // 获取图层当前位置。
            int targetIndex = currentIndex + offset; // 计算目标位置。
            if (targetIndex < 0 || targetIndex >= map.LayerCount || targetIndex == currentIndex)
            {
                return; // 越界或位置未改变时不执行。
            }

            map.MoveLayer(contextLayer, targetIndex); // 移动图层。
            RefreshMapAndToc(); // 刷新地图和目录。
        }

        /// <summary>
        /// 通过 COM 对象身份或图层名称查找图层在当前地图中的索引。
        /// </summary>
        private int FindLayerIndex(IMap map, ILayer targetLayer)
        {
            for (int layerIndex = 0; layerIndex < map.LayerCount; layerIndex++)
            {
                ILayer layer = map.get_Layer(layerIndex); // 读取当前索引处的图层。
                if (ReferenceEquals(layer, targetLayer)
                    || (layer != null && targetLayer != null && layer.Name == targetLayer.Name))
                {
                    return layerIndex; // 返回匹配到的图层索引。
                }
            }
            return -1; // 没有找到时返回 -1。
        }

        /// <summary>
        /// 将当前上下文图层移动到最上层或最下层。
        /// </summary>
        private void MoveLayerToBoundary(bool moveToTop)
        {
            if (contextLayer == null)
            {
                return; // 没有右键图层时不执行。
            }

            IMap map = axMapControl1.Map; // 获取地图。
            int targetIndex = moveToTop ? 0 : map.LayerCount - 1; // 计算顶部或底部索引。
            map.MoveLayer(contextLayer, targetIndex); // 移动图层。
            RefreshMapAndToc(); // 刷新显示。
        }

        /// <summary>
        /// 从主地图与鹰眼地图中移除当前上下文图层。
        /// </summary>
        private void RemoveContextLayer(object sender, EventArgs e)
        {
            if (contextLayer == null)
            {
                return; // 没有右键图层时返回。
            }

            if (MessageBox.Show(this, "确定移除图层“" + contextLayer.Name + "”吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return; // 用户取消时返回。
            }

            axMapControl1.Map.DeleteLayer(contextLayer); // 从主地图中删除图层。
            RemoveLayerFromOverview(contextLayer.Name); // 尝试从鹰眼地图中移除同名图层。
            contextLayer = null; // 清空所选图层引用。
            RefreshMapAndToc(); // 刷新地图和目录。
        }

        /// <summary>
        /// 根据名称从鹰眼地图中移除图层。
        /// </summary>
        private void RemoveLayerFromOverview(string layerName)
        {
            IMap overviewMap = axMapControl2.Map; // 获取鹰眼地图。
            for (int layerIndex = overviewMap.LayerCount - 1; layerIndex >= 0; layerIndex--)
            {
                ILayer layer = overviewMap.get_Layer(layerIndex); // 逐个读取鹰眼图层。
                if (layer.Name == layerName)
                {
                    overviewMap.DeleteLayer(layer); // 删除同名图层。
                }
            }
            axMapControl2.ActiveView.Refresh(); // 刷新鹰眼地图。
        }

        /// <summary>
        /// 保存当前 MXD 文件的文件级备份。
        /// </summary>
        private void SaveMapCopy(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(axMapControl1.DocumentFilename) || !File.Exists(axMapControl1.DocumentFilename))
            {
                MessageBox.Show(this, "请先打开一个 MXD 文件。", "提示");
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog(); // 创建保存对话框。
            dialog.Title = "保存地图备份"; // 设置标题。
            dialog.Filter = "地图文档 (*.mxd)|*.mxd"; // 限制为 MXD。
            dialog.FileName = IOPath.GetFileName(axMapControl1.DocumentFilename); // 使用当前文件名作为默认值。

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消时返回。
            }

            try
            {
                File.Copy(axMapControl1.DocumentFilename, dialog.FileName, true); // 复制当前 MXD 文件。
                MessageBox.Show(this, "地图文档备份已保存。\n" + dialog.FileName, "完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存地图失败：" + ex.Message, "错误");
            }
        }

        /// <summary>
        /// 将当前地图视图按 300 dpi 导出为 BMP、PNG 或 JPEG。
        /// </summary>
        private void ExportMap(object sender, EventArgs e)
        {
            using (var dialog = new SaveFileDialog { Title = "输出地图（300 dpi）", FileName = "地图输出",
                Filter = "BMP (*.bmp)|*.bmp|PNG (*.png)|*.png|JPEG (*.jpg)|*.jpg" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ExportMapFile(dialog.FileName);
                    MessageBox.Show(this, "地图已按 300 dpi 输出。\n" + dialog.FileName, "完成");
                }
                catch (Exception ex) { MessageBox.Show(this, "地图输出失败：" + ex.Message, "错误"); }
            }
        }

        private void ExportMapFile(string path)
        {
            IExport export;
            switch (IOPath.GetExtension(path).ToLowerInvariant())
            {
                case ".bmp": export = new ExportBMPClass(); break;
                case ".png": export = new ExportPNGClass(); break;
                case ".jpg": export = new ExportJPEGClass(); break;
                default: throw new ArgumentException("请选择 BMP、PNG 或 JPG 格式。");
            }
            IPrintAndExport printer = new PrintAndExportClass();
            try
            {
                export.ExportFileName = path;
                export.Resolution = 300;
                printer.Export(axMapControl1.ActiveView, export, 300, false, null);
            }
            finally
            {
                Marshal.ReleaseComObject(printer);
                Marshal.ReleaseComObject(export);
            }
        }

        /// <summary>
        /// 单击目录选择图层，右键同时打开图层操作菜单。
        /// </summary>
        private void axTOCControl1_OnMouseDown(object sender, ITOCControlEvents_OnMouseDownEvent e)
        {
            if (e.button != 1 && e.button != 2)
            {
                return;
            }

            esriTOCControlItem itemType = esriTOCControlItem.esriTOCControlItemNone; // 保存命中项目类型。
            IBasicMap basicMap = null; // 保存命中的地图。
            ILayer layer = null; // 保存命中的图层。
            object legendGroup = null; // 保存图例组。
            object index = null; // 保存图例索引。
            axTOCControl1.HitTest(
                e.x,
                e.y,
                ref itemType,
                ref basicMap,
                ref layer,
                ref legendGroup,
                ref index); // 对目录控件执行命中测试。

            if (itemType != esriTOCControlItem.esriTOCControlItemLayer || layer == null)
            {
                return; // 只有实际命中图层时才显示菜单。
            }

            contextLayer = layer; // 保存当前选中图层。
            if (e.button == 2) layerContextMenu.Show(System.Windows.Forms.Cursor.Position); // 在鼠标位置显示右键菜单。
        }

        /// <summary>
        /// 主地图范围变化后，在鹰眼图上绘制红色范围框。
        /// </summary>
        private void axMapControl1_OnExtentUpdated(object sender, IMapControlEvents2_OnExtentUpdatedEvent e)
        {
            if (synchronizingOverview)
            {
                return; // 避免同步过程中重复触发。
            }

            DrawOverviewRectangle(); // 更新鹰眼范围框。
        }

        /// <summary>
        /// 在鹰眼图中单击或按住左键拖动，移动主地图中心。
        /// </summary>
        private void axMapControl2_OnMouseDown(object sender, IMapControlEvents2_OnMouseDownEvent e)
        {
            if (e.button == 1) CenterFromOverview(e.x, e.y);
        }

        private void axMapControl2_OnMouseMove(object sender, IMapControlEvents2_OnMouseMoveEvent e)
        {
            if (e.button == 1) CenterFromOverview(e.x, e.y);
        }

        private void CenterFromOverview(int x, int y)
        {
            if (synchronizingOverview || axMapControl1.LayerCount == 0 || axMapControl2.LayerCount == 0)
            {
                return; // 只处理左键，且主地图必须已加载数据。
            }

            try
            {
                IPoint clickPoint = axMapControl2.ActiveView.ScreenDisplay.DisplayTransformation.ToMapPoint(x, y); // 将鹰眼点击坐标转换为地图坐标。
                IEnvelope targetExtent = axMapControl1.Extent; // 复制主地图当前范围。
                targetExtent.CenterAt(clickPoint); // 将范围中心移动至点击点。
                axMapControl1.Extent = targetExtent; // 更新主地图范围。
                axMapControl1.ActiveView.Refresh(); // 刷新主地图。
            }
            catch
            {
                // 当鹰眼尚未初始化时忽略点击，避免影响主程序运行。
            }
        }

        /// <summary>
        /// 在鹰眼地图中绘制主地图当前范围的红色空心矩形。
        /// </summary>
        private void DrawOverviewRectangle()
        {
            if (axMapControl1.LayerCount == 0 || axMapControl2.LayerCount == 0)
            {
                return; // 任一地图没有图层时不绘制范围框。
            }

            try
            {
                synchronizingOverview = true; // 标记正在同步，避免事件递归。
                axMapControl2.Extent = axMapControl2.FullExtent; // 鹰眼始终保持全图范围。
                axMapControl2.ActiveView.Refresh(); // 清除鹰眼中旧的范围框。

                IDisplay display = axMapControl2.ActiveView.ScreenDisplay; // 获取鹰眼地图显示对象。
                display.StartDrawing(display.hDC, (short)esriScreenCache.esriNoScreenCache); // 开始直接绘制。

                ISimpleLineSymbol outline = new SimpleLineSymbolClass(); // 创建红色边框线符号。
                outline.Color = CreateColor(3); // 使用调色盘中的砖红色。
                outline.Width = 1.8; // 设置边框宽度。

                ISimpleFillSymbol fill = new SimpleFillSymbolClass(); // 创建空心填充符号。
                fill.Style = esriSimpleFillStyle.esriSFSHollow; // 设置空心，避免遮挡鹰眼底图。
                fill.Outline = outline; // 设置红色边框。

                display.SetSymbol(fill as ISymbol); // 设置当前绘图符号。
                display.DrawRectangle(axMapControl1.Extent); // 绘制主地图范围矩形。
                display.FinishDrawing(); // 结束绘制并提交到屏幕。
            }
            catch
            {
                // 鹰眼绘制失败不影响主地图浏览。
            }
            finally
            {
                synchronizingOverview = false; // 恢复事件同步状态。
            }
        }

        /// <summary>
        /// 刷新主地图、目录和鹰眼范围框。
        /// </summary>
        private void RefreshMapAndToc()
        {
            axMapControl1.ActiveView.ContentsChanged(); // 通知地图内容已经变化。
            axMapControl1.ActiveView.Refresh(); // 刷新主地图。
            axTOCControl1.Update(); // 刷新目录。
            axMapControl2.Extent = axMapControl2.FullExtent; // 鹰眼回到全图。
            DrawOverviewRectangle(); // 更新鹰眼框。
        }

        /// <summary>
        /// 打开简易操作帮助。
        /// </summary>
        private void ShowQuickHelp(object sender, EventArgs e)
        {
            MessageBox.Show(
                this,
                "1. 在“文件操作”中打开 MXD、SHP、栅格或 CSV/DBF 表格。表格可导出为 CSV。\n"
                + "2. 用“地图控制”切换视图、识别和量测。单击或按住左键拖动鹰眼图可定位主图。\n"
                + "3. 先单击目录中的图层，再移动或移除。右键可查看属性表、导出和渲染。\n"
                + "4. 右键或顶部菜单可分级渲染，栅格可灰度拉伸。浮点栅格不能用唯一值，点密度仅限面。\n"
                + "5. 先运行数据质量检查，可高亮异常并导出 CSV。矢量和整型栅格分类统计可切换柱状图。\n"
                + "6. 选中矢量层后开始编辑。新增或选中后修改节点，双击完成草图。合并保留首个要素属性。\n"
                + "7. 菜单与工具栏共用撤销、恢复。保存后继续编辑，结束时可选择是否保存。\n"
                + "8. 按面边界裁剪因子，右键栅格重分类，勾选因子并归一化权重，再对综合得分分级成图。\n"
                + "9. 输出地图支持 300 dpi BMP、PNG 和 JPG。生态菜单下方可启动工作台，默认使用本地离线包。",
                "操作说明");
        }

        /// <summary>
        /// 显示项目基本信息。
        /// </summary>
        private void ShowAbout(object sender, EventArgs e)
        {
            MessageBox.Show(
                this,
                "GeoAutoWorkflowGIS - 遥感与GIS自动化处理桌面系统\n"
                + "版本 " + Application.ProductVersion + "\n"
                + "ArcGIS Engine 10.2 · C# WinForms · Python GIS\n"
                + "MIT 开源许可 · GeoAutoWorkflowGIS Contributors",
                "关于");
        }

        private void splitContainer1_Panel1_Paint(object sender, PaintEventArgs e)
        {
        }

        private void splitContainer2_Panel1_Paint(object sender, PaintEventArgs e)
        {
        }

        private void splitContainer1_Panel2_Paint(object sender, PaintEventArgs e)
        {
        }

        private void axMapControl1_OnMouseDown(object sender, IMapControlEvents2_OnMouseDownEvent e)
        {
            // 主地图鼠标事件预留给后续扩展，当前浏览工具由工具栏负责。
        }

        private void 打开数据表ToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "打开数据表";
                dialog.Filter = "数据表 (*.csv;*.dbf)|*.csv;*.dbf|CSV (*.csv)|*.csv|DBF (*.dbf)|*.dbf";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    DataTable table = TableFileReader.Read(dialog.FileName);
                    using (TableViewDialog view = new TableViewDialog(table.TableName, table))
                        view.ShowDialog(this);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "数据表读取失败：" + ex.Message, "打开数据表");
                }
            }
        }
    }
}
