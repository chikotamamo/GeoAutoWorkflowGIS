/* ============================================================================
 * 文件名：Program.cs
 * 【所属模块与职责】程序唯一入口点（STA 线程），负责区分桌面 GUI 启动与三种无头命令行自检模式，
 *   并在缺少 ArcGIS Engine 10.2 运行时或 .NET 4.0 环境时给出友好中文提示。
 * 【上游谁调用本文件】操作系统/用户双击“GeoAutoWorkflowGIS.exe”，或测试脚本带参数启动。
 * 【本文件向下调用谁】
 *   - 桌面模式：绑定 ArcObjects 运行时 → 创建并运行 Form1（可附带 --open-workbench / --load-result / --preset）；
 *   - 自检模式：调用 ChinaEcoWorkbenchForm.RunHeadlessSelfTest()、WorkflowWorkbenchForm.VerifyPresetsAndAhp()
 *     或 PythonWorkflowRunner → engine\workflow_cli.py 验证端到端 JSON 契约。
 * 【核心运行流程】1.解析命令行参数 → 2.命中自检分支则无头执行并向 stdout/文件输出 JSON 结果
 *   → 3.常规启动则绑定 ArcGIS 运行时 → 4.启动 WinForms 消息循环打开主窗体 Form1。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using GeoAutoWorkflowGIS.Workflow;

namespace GeoAutoWorkflowGIS
{
    /// <summary>
    /// 应用程序入口类，封装桌面启动与命令行自检逻辑。
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// 程序主入口：分发无头自检参数或启动 WinForms 主窗体。
        /// </summary>
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--self-test-china")
            {
                return SelfTestChina();
            }
            if (args.Length > 0 && args[0] == "--self-test-workbench")
            {
                return SelfTestWorkbench(args);
            }
            if (args.Length > 0 && args[0] == "--self-test-runner")
            {
                return SelfTestRunner(args);
            }
            try { return RunDesktop(args); }
            catch (FileNotFoundException) { return RuntimeHelp(); }
            catch (FileLoadException) { return RuntimeHelp(); }
            catch (TypeLoadException) { return RuntimeHelp(); }
            catch (BadImageFormatException) { return RuntimeHelp(); }
            catch (TypeInitializationException) { return RuntimeHelp(); }
            catch (COMException) { return RuntimeHelp(); }
        }

        /// <summary>
        /// 缺少 ArcGIS 桌面组件或运行时绑定失败时的友好安装提示弹窗。
        /// </summary>
        private static int RuntimeHelp()
        {
            MessageBox.Show("无法初始化 ArcGIS 桌面组件。\n请安装 ArcGIS Desktop 10.2 或 ArcGIS Engine 10.2 Runtime（x86），"
                + "并确认已安装 .NET Framework 4.0。\n请在 ArcGIS Administrator 中检查产品选择与许可状态。"
                + "\n便携引擎 CLI 可独立运行，可执行 engine_bin\\geo_workflow_engine.exe check-env 进行自检。",
                "GeoAutoWorkflowGIS 启动检查", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }

        /// <summary>
        /// 无头自检（--self-test-china）：验证中国五因子工作台可正常加载全国行政区树并生成任务 JSON。
        /// </summary>
        private static int SelfTestChina()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                ChinaEcoWorkbenchForm.RunHeadlessSelfTest(new WorkflowRuntimeSettings());
                WriteToStdout(WorkflowJson.Serialize(new Dictionary<string, object> {
                    { "status", "success" }, { "exit_code", 0 }, { "summary", "China V2 workbench self-test passed." } }));
                return 0;
            }
            catch (Exception error)
            {
                WriteToStdout(WorkflowJson.Serialize(new Dictionary<string, object> {
                    { "status", "failed" }, { "exit_code", 1 }, { "summary", error.Message } }));
                return 1;
            }
        }

        /// <summary>
        /// 无头自检（--self-test-workbench）：验证三条手动流水线预设与 AHP 矩阵校验。
        /// </summary>
        private static int SelfTestWorkbench(string[] args)
        {
            string report = null;
            Dictionary<string, object> summary;
            try
            {
                if (args.Length != 3 || args[1] != "--out")
                    throw new ArgumentException("Usage: --self-test-workbench --out <json>");
                report = Path.GetFullPath(args[2]);
                string directory = Path.GetDirectoryName(report);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (WorkflowWorkbenchForm form = new WorkflowWorkbenchForm(new WorkflowRuntimeSettings(),
                    Path.Combine(directory, "workflow_settings.json"), null, null))
                {
                    form.CreateControl();
                    summary = form.VerifyPresetsAndAhp(directory);
                }
            }
            catch (Exception error)
            {
                summary = new Dictionary<string, object> { { "status", "failed" }, { "exit_code", 1 }, { "summary", error.Message } };
            }
            try
            {
                if (report != null) WorkflowJson.SerializeJobJson(summary, report);
                else WriteToStdout(WorkflowJson.Serialize(summary));
            }
            catch (Exception error)
            {
                WriteToStdout(WorkflowJson.Serialize(new Dictionary<string, object> {
                    { "status", "failed" }, { "exit_code", 1 }, { "summary", error.Message } }));
                return 1;
            }
            return (int)summary["exit_code"];
        }

        /// <summary>
        /// 启动桌面 GUI 主窗体（支持可选演示参数自动打开工作台并加载结果图层）。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunDesktop(string[] args)
        {
            string resultPath = null;
            bool openWorkbench = false;
            int preset = -1;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string option = args[i];
                    if (option == "--open-workbench") openWorkbench = true;
                    else if (option == "--load-result" && resultPath == null && i + 1 < args.Length)
                    {
                        resultPath = Path.GetFullPath(args[++i]);
                        if (!File.Exists(resultPath)) throw new FileNotFoundException("找不到工作流结果文件。", resultPath);
                    }
                    else if (option == "--preset" && preset == -1 && i + 1 < args.Length)
                    {
                        if (!Int32.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out preset)
                            || preset < 0 || preset > 2) throw new ArgumentException("--preset 取值为 0、1 或 2。");
                    }
                    else throw new ArgumentException("未知、重复或缺少值的启动选项：" + option);
                }
                if (preset >= 0 && !openWorkbench) throw new ArgumentException("--preset 需与 --open-workbench 一起使用。");
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "启动参数");
                return 1;
            }
            if (!ESRI.ArcGIS.RuntimeManager.Bind(ESRI.ArcGIS.ProductCode.EngineOrDesktop))
            {
                return RuntimeHelp();
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Form1 form = new Form1();
            if (openWorkbench || resultPath != null)
                form.Shown += delegate { form.ApplyDemoStartup(resultPath, openWorkbench, preset); };
            Application.Run(form);
            return 0;
        }

        /// <summary>
        /// 无头自检（--self-test-runner）：实跑 PythonWorkflowRunner 调起引擎并校验输出契约与生态样区指标。
        /// </summary>
        private static int SelfTestRunner(string[] args)
        {
            string outputPath = null;
            Dictionary<string, object> summary = new Dictionary<string, object>
            {
                { "status", "failed" }, { "exit_code", 1 }
            };
            try
            {
                if (args.Length != 2 && (args.Length != 4 || args[2] != "--out"))
                {
                    throw new ArgumentException("Usage: GeoAutoWorkflowGIS.exe --self-test-runner <config> [--out <json>]");
                }
                string configPath = Path.GetFullPath(args[1]);
                if (args.Length == 4)
                {
                    string requestedPath = Path.GetFullPath(args[3]);
                    if (String.Equals(requestedPath, configPath, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ArgumentException("Self-test report must not overwrite its input configuration.");
                    }
                    outputPath = requestedPath;
                }
                WorkflowRuntimeSettings settings = WorkflowRuntimeSettings.LoadOrDefault(WorkflowRuntimeSettings.SettingsPath());
                PythonWorkflowRunner runner = new PythonWorkflowRunner(settings);
                EnvironmentCheckResult environment = runner.CheckEnvironment();
                summary["engine_mode"] = environment.EngineMode;
                summary["engine_source"] = environment.EngineSource;
                summary["python_version"] = environment.PythonVersion;
                summary["python_executable"] = environment.PythonExecutable;
                summary["proj_lib"] = environment.ProjLib;
                summary["proj_data"] = environment.ProjData;
                if (!environment.Success)
                {
                    throw new InvalidOperationException(environment.Message);
                }
                string projectOutput = Path.GetDirectoryName(settings.OutputRootDir);
                string verificationDirectory = outputPath == null
                    ? Path.Combine(projectOutput, "smoke_tests", "csharp_runner")
                    : Path.GetDirectoryName(outputPath);
                string stage = Path.Combine(verificationDirectory, "runner " + Guid.NewGuid().ToString("N"));
                string job = PrepareSelfTestJob(configPath, stage, settings);
                string requestedResult = Path.Combine(stage, "python_result.json");
                WorkflowExecutionOutcome outcome = runner.RunWorkflow(job, requestedResult, null);
                summary["python_exit_code"] = outcome.ExitCode;
                summary["workflow_result_json"] = outcome.ResultJsonPath;
                if (outcome.Status != WorkflowExitStatus.Success || outcome.Result == null)
                {
                    throw new InvalidOperationException(outcome.Summary ?? "Python workflow self-test failed.");
                }
                VerifyWorkflowResult(configPath, requestedResult, outcome.Result, summary);
                summary["status"] = "success";
                summary["exit_code"] = 0;
                summary["summary"] = "Python workflow process and JSON contract verified.";
            }
            catch (Exception error)
            {
                summary["summary"] = error.Message;
            }

            try
            {
                if (outputPath != null)
                {
                    WorkflowJson.SerializeJobJson(summary, outputPath);
                }
                else
                {
                    WriteToStdout(WorkflowJson.Serialize(summary));
                }
            }
            catch (Exception error)
            {
                summary["status"] = "failed";
                summary["exit_code"] = 1;
                summary["summary"] = "Unable to publish self-test results: " + error.Message;
                WriteToStdout(WorkflowJson.Serialize(summary));
            }
            return (int)summary["exit_code"];
        }

        private static string PrepareSelfTestJob(string path, string stage, WorkflowRuntimeSettings settings)
        {
            Dictionary<string, object> job = WorkflowJson.ReadObject(path);
            string sourceDirectory = Path.GetDirectoryName(path);
            foreach (string key in new[] { "aoi_path", "input_dir", "input_path", "dem_path", "landcover_path",
                "class_table_path", "eco_engine_dir", "processed_dir" })
            {
                RebasePath(job, key, sourceDirectory);
            }
            if (WorkflowJson.Value(job, "input_paths") != null)
            {
                List<string> paths = new List<string>();
                foreach (object item in WorkflowJson.Items(job, "input_paths"))
                {
                    paths.Add(Path.GetFullPath(Path.Combine(sourceDirectory, (string)item)));
                }
                job["input_paths"] = paths;
            }
            RebaseAoi(job, sourceDirectory);
            Dictionary<string, object> ecoConfig = WorkflowJson.Value(job, "eco_config") as Dictionary<string, object>;
            if (ecoConfig != null)
            {
                RebaseAoi(ecoConfig, sourceDirectory);
            }
            if (String.IsNullOrWhiteSpace(WorkflowJson.Text(job, "eco_engine_dir")))
            {
                job["eco_engine_dir"] = settings.EcoEngineDir;
            }
            string run = Path.Combine(stage, "workflow");
            job["run_dir"] = run;
            job["output_dir"] = run;
            string stagedPath = Path.Combine(stage, "job.json");
            WorkflowJson.SerializeJobJson(job, stagedPath);
            return stagedPath;
        }

        private static void RebaseAoi(Dictionary<string, object> job, string sourceDirectory)
        {
            Dictionary<string, object> aoi = WorkflowJson.Value(job, "aoi") as Dictionary<string, object>;
            if (aoi != null)
            {
                RebasePath(aoi, "path", sourceDirectory);
            }
        }

        private static void RebasePath(Dictionary<string, object> job, string key, string sourceDirectory)
        {
            string value = WorkflowJson.Text(job, key);
            if (!String.IsNullOrWhiteSpace(value))
            {
                job[key] = Path.GetFullPath(Path.Combine(sourceDirectory, value));
            }
        }

        private static void VerifyWorkflowResult(string config, string alias, WorkflowRunResult result,
            Dictionary<string, object> summary)
        {
            WorkflowRunResult secondary = WorkflowRunResult.Load(alias);
            if (secondary.RunId != result.RunId || secondary.ExitCode != result.ExitCode
                || secondary.Layers.Count != result.Layers.Count)
            {
                throw new InvalidDataException("Canonical and requested workflow result files disagree.");
            }
            foreach (WorkflowLayerOutput layer in result.Layers)
            {
                if (!File.Exists(layer.Path))
                {
                    throw new FileNotFoundException("Workflow layer is missing.", layer.Path);
                }
            }
            HashSet<int> nonempty = new HashSet<int>();
            double? area = null;
            foreach (WorkflowMetricItem metric in result.Metrics)
            {
                if (metric.Group == "eco_class_pixels")
                {
                    int id;
                    int count;
                    if (Int32.TryParse(metric.Label, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                        && id >= 1 && id <= 5
                        && Int32.TryParse(metric.ValueText, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
                        && count > 0)
                    {
                        nonempty.Add(id);
                    }
                }
                if (metric.Group == "eco_grid" && metric.Label == "valid_area")
                {
                    area = Double.Parse(metric.ValueText, CultureInfo.InvariantCulture);
                }
            }
            summary["pipeline"] = result.Pipeline;
            summary["layer_count"] = result.Layers.Count;
            summary["nonempty_class_count"] = nonempty.Count;
            summary["valid_area_km2"] = area;
            if (String.Equals(Path.GetFileName(config), "sample_eco_evaluate.json", StringComparison.OrdinalIgnoreCase)
                && (result.Pipeline != "eco-evaluate" || result.Layers.Count != 7 || nonempty.Count != 5
                    || !area.HasValue || Math.Abs(area.Value - 78.15) > 0.000001))
            {
                throw new InvalidDataException("Ecological fixture must have seven layers, five populated classes and 78.15 km².");
            }
        }

        private static void WriteToStdout(string json)
        {
            IntPtr handle = GetStdHandle(-11);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                AttachConsole(UInt32.MaxValue);
            }
            using (Stream stdout = Console.OpenStandardOutput())
            {
                byte[] data = new UTF8Encoding(false).GetBytes(json + "\n");
                stdout.Write(data, 0, data.Length);
                stdout.Flush();
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachConsole(uint processId);
    }
}
