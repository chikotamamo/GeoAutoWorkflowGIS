/* ============================================================================
 * 文件名：Workflow\PythonWorkflowRunner.cs
 * 【所属模块与职责】C# 与 Python 地理引擎之间的唯一跨进程桥接器，负责按内置便携引擎（geo_workflow_engine.exe）
 *   或本地 Python 解释器组装安全命令行与环境变量、异步回传 stderr 日志、校验退出码与 JSON 结果契约，并支持取消强杀。
 * 【上游谁调用本文件】由 ChinaEcoWorkbenchForm、WorkflowWorkbenchForm.Jobs、DataSourceSettingsDialog 以及 Program.SelfTestRunner 调用。
 * 【本文件向下调用谁】通过 System.Diagnostics.Process 调起 engine_bin\geo_workflow_engine.exe 或 python.exe engine\workflow_cli.py，
 *   再由 workflow_cli.py 分发至 geo_workflow\rs_preprocess.py、terrain_reclass.py、eco_adapter.py 或 china_eco.py。
 * 【核心运行流程】1.BuildStartInfo 准备解释器、工作目录与 PROJ/GDAL/UTF-8 环境变量 → 2.Execute 异步读取 stdout(JSON) 与 stderr(实时日志)
 *   → 3.VerifyExitCode 校验进程退出码与 JSON 内 exit_code 一致 → 4.加载 workflow_result.json 并封装为强类型结果返回。
 * ============================================================================ */

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GeoAutoWorkflowGIS.Workflow
{
    public sealed class EnvironmentCheckResult
    {
        public bool Success { get; internal set; }
        public int ExitCode { get; internal set; }
        public string EngineMode { get; internal set; }
        public string EngineSource { get; internal set; }
        public string PythonVersion { get; internal set; }
        public string PythonExecutable { get; internal set; }
        public string ProjLib { get; internal set; }
        public string ProjData { get; internal set; }
        public string Message { get; internal set; }
    }

    public enum WorkflowExitStatus
    {
        Success, PartialSuccess, Failure, UnexpectedExit, Canceled
    }

    public sealed class WorkflowExecutionOutcome
    {
        public int ExitCode { get; internal set; }
        public WorkflowExitStatus Status { get; internal set; }
        public string Summary { get; internal set; }
        public string ResultJsonPath { get; internal set; }
        public string StandardError { get; internal set; }
        public WorkflowRunResult Result { get; internal set; }
    }

    /// <summary>
    /// Python/便携地理计算引擎子进程执行器（统一承载 check-env、validate-grid、ahp、china-cache 与 run 命令）。
    /// </summary>
    public sealed class PythonWorkflowRunner
    {
        private readonly object gate = new object();
        private readonly bool portable;
        private readonly string source;
        private readonly string pythonExe;
        private readonly string engineScript;
        private readonly string projDirectory;
        private Process activeProcess;
        private bool cancelRequested;

        public PythonWorkflowRunner(WorkflowRuntimeSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }
            pythonExe = Path.GetFullPath(settings.PythonExePath);
            portable = settings.IsPortableEngine;
            source = settings.EngineSourceLabel;
            if (!portable)
            {
                engineScript = Path.GetFullPath(settings.EngineScriptPath);
                projDirectory = String.IsNullOrWhiteSpace(settings.ProjLibDir) ? "" : Path.GetFullPath(settings.ProjLibDir);
            }
        }

        /// <summary>
        /// 调用引擎 check-env 子命令，校验解释器路径、PROJ 数据库与 Albers 坐标转换探针。
        /// </summary>
        public EnvironmentCheckResult CheckEnvironment()
        {
            EnvironmentCheckResult result = new EnvironmentCheckResult {
                ExitCode = 1, EngineMode = portable ? "portable" : "python", EngineSource = source
            };
            try
            {
                ProcessResult process = Execute(Command(new[] { "check-env" }), null, 30000);
                if (process.Canceled) throw new OperationCanceledException("引擎自检已取消。");
                if (String.IsNullOrWhiteSpace(process.Output)) throw new InvalidDataException("引擎未返回自检结果。");
                IDictionary<string, object> data = WorkflowJson.ParseObject(process.Output);
                VerifyExitCode(process, WorkflowJson.Int(data, "exit_code", -1));
                if (process.ExitCode != 0) throw new InvalidDataException(WorkflowJson.Text(data, "summary") ?? "引擎自检失败。");
                result.PythonVersion = WorkflowJson.Text(data, "python_version");
                result.PythonExecutable = WorkflowJson.Text(data, "python_executable");
                result.ProjLib = WorkflowJson.Text(data, "proj_lib");
                result.ProjData = WorkflowJson.Text(data, "proj_data");
                string expected = portable
                    ? Path.Combine(Path.GetDirectoryName(pythonExe), "_internal", "share", "proj") : projDirectory;
                bool projOk = portable
                    ? (!String.IsNullOrEmpty(result.ProjData) && SamePath(result.ProjLib, result.ProjData)
                        && (SamePath(result.ProjData, expected)
                            || result.ProjData.IndexOf("GeoAutoWorkflowGIS", StringComparison.OrdinalIgnoreCase) >= 0)
                        && File.Exists(Path.Combine(result.ProjData, "proj.db")))
                    : (SamePath(result.ProjLib, expected) && SamePath(result.ProjData, expected)
                        && File.Exists(Path.Combine(expected, "proj.db")));
                bool exeOk = SamePath(result.PythonExecutable, pythonExe)
                    || (portable && !String.IsNullOrEmpty(result.PythonExecutable)
                        && String.Equals(Path.GetFileName(result.PythonExecutable), Path.GetFileName(pythonExe), StringComparison.OrdinalIgnoreCase)
                        && result.PythonExecutable.IndexOf("GeoAutoWorkflowGIS", StringComparison.OrdinalIgnoreCase) >= 0);
                result.Success = WorkflowJson.Text(data, "status") == "success"
                    && WorkflowJson.Text(data, "engine_mode") == result.EngineMode
                    && exeOk && projOk
                    && Object.Equals(WorkflowJson.Value(data, "albers_probe_ok"), true);
                result.ExitCode = result.Success ? 0 : 1;
                result.Message = source + (result.Success ? " 自检通过。" : " 引擎路径或投影自检失败。");
            }
            catch (Exception error)
            {
                result.Message = source + "：" + error.Message;
            }
            return result;
        }

        public GridValidationResult ValidateGrid(string configPath, Action<string> onLog)
        {
            string path = Path.GetFullPath(configPath);
            ProcessResult process = ExecuteCommand(new[] { "validate-grid", "--config", path }, onLog);
            double resolution = 0;
            if (process.ExitCode == 0)
            {
                IDictionary<string, object> config = WorkflowJson.ReadObject(path);
                resolution = WorkflowJson.Number(config, "resolution_m", WorkflowJson.Number(config, "res", 30));
            }
            GridValidationResult grid = GridValidationResult.Parse(process.Output, resolution);
            VerifyExitCode(process, grid.ExitCode);
            return grid;
        }

        public AhpResult ComputeAhp(string matrixJsonPath, Action<string> onLog)
        {
            ProcessResult process = ExecuteCommand(new[] { "ahp", "--matrix", Path.GetFullPath(matrixJsonPath) }, onLog);
            AhpResult result = AhpResult.Parse(process.Output);
            VerifyExitCode(process, result.ExitCode);
            return result;
        }

        public ChinaCacheInfo ManageChinaCache(string action, string cacheDir, Action<string> onLog)
        {
            List<string> args = new List<string> { "china-cache", "--action", String.IsNullOrWhiteSpace(action) ? "inspect" : action };
            if (!String.IsNullOrWhiteSpace(cacheDir))
            {
                args.Add("--cache-dir");
                args.Add(Path.GetFullPath(cacheDir));
            }
            ProcessResult process = ExecuteCommand(args.ToArray(), onLog);
            ChinaCacheInfo info = ChinaCacheInfo.Parse(process.Output);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(info.Summary ?? process.Error.Trim());
            }
            return info;
        }

        /// <summary>
        /// 调用引擎 run --config &lt;job.json&gt; 执行任意流水线，并核验返回的 workflow_result.json 契约。
        /// </summary>
        public WorkflowExecutionOutcome RunWorkflow(string configPath, string resultOutPath, Action<string> onLog)
        {
            List<string> arguments = new List<string> { "run", "--config", Path.GetFullPath(configPath) };
            string alias = null;
            if (!String.IsNullOrWhiteSpace(resultOutPath))
            {
                alias = Path.GetFullPath(resultOutPath);
                arguments.Add("--result-out");
                arguments.Add(alias);
            }
            ProcessResult process = ExecuteCommand(arguments.ToArray(), onLog);
            WorkflowExecutionOutcome outcome = new WorkflowExecutionOutcome
            {
                ExitCode = process.ExitCode,
                Status = ClassifyExit(process),
                StandardError = process.Error,
                Summary = process.Canceled ? "Workflow canceled." : process.Error.Trim()
            };
            if (outcome.Status == WorkflowExitStatus.Canceled || outcome.Status == WorkflowExitStatus.UnexpectedExit)
            {
                return outcome;
            }
            try
            {
                IDictionary<string, object> pointer = WorkflowJson.ParseObject(process.Output);
                VerifyExitCode(process, WorkflowJson.Int(pointer, "exit_code", -1));
                outcome.Summary = WorkflowJson.Text(pointer, "summary");
                string path = WorkflowJson.Text(pointer, "result_json");
                if (String.IsNullOrEmpty(path) && outcome.Status == WorkflowExitStatus.Failure)
                {
                    return outcome;
                }
                if (String.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                {
                    throw new InvalidDataException("Python did not provide an absolute workflow result path.");
                }
                WorkflowRunResult result = WorkflowRunResult.Load(path);
                if (String.IsNullOrEmpty(result.SchemaVersion) || String.IsNullOrEmpty(result.RunId)
                    || result.ExitCode != process.ExitCode || result.Status != WorkflowJson.Text(pointer, "status"))
                {
                    throw new InvalidDataException("Workflow result disagrees with the process result.");
                }
                if (alias != null && process.ExitCode != 1 && !File.Exists(alias))
                {
                    throw new FileNotFoundException("Python did not write the requested result file.", alias);
                }
                outcome.ResultJsonPath = path;
                outcome.Result = result;
            }
            catch (Exception error)
            {
                outcome.Status = WorkflowExitStatus.Failure;
                outcome.Summary = "Invalid Python workflow result: " + error.Message;
            }
            return outcome;
        }

        public void Cancel()
        {
            lock (gate)
            {
                if (activeProcess != null && TryKill(activeProcess))
                {
                    cancelRequested = true;
                }
            }
        }

        private static WorkflowExitStatus ClassifyExit(ProcessResult process)
        {
            if (process.Canceled)
            {
                return WorkflowExitStatus.Canceled;
            }
            switch (process.ExitCode)
            {
                case 0: return WorkflowExitStatus.Success;
                case 1: return WorkflowExitStatus.Failure;
                case 2: return WorkflowExitStatus.PartialSuccess;
                default: return WorkflowExitStatus.UnexpectedExit;
            }
        }

        private static void VerifyExitCode(ProcessResult process, int publishedCode)
        {
            if (process.Canceled)
            {
                throw new OperationCanceledException("Python command canceled.");
            }
            if (publishedCode != process.ExitCode)
            {
                throw new InvalidDataException("Python JSON exit code disagrees with its process exit code.");
            }
        }

        private static bool SamePath(string actual, string expected)
        {
            return !String.IsNullOrEmpty(actual) && String.Equals(Path.GetFullPath(actual), expected,
                StringComparison.OrdinalIgnoreCase);
        }

        private string[] Command(string[] arguments)
        {
            if (portable) return arguments;
            List<string> command = new List<string> { "-B", engineScript };
            command.AddRange(arguments);
            return command.ToArray();
        }

        private ProcessResult ExecuteCommand(string[] arguments, Action<string> onLog)
        {
            if (onLog != null) onLog("当前引擎来源：" + source);
            return Execute(Command(arguments), onLog, Timeout.Infinite);
        }

        private static bool IsAsciiPath(string value)
        {
            if (String.IsNullOrEmpty(value)) return true;
            foreach (char ch in value)
            {
                if (ch > 127) return false;
            }
            return true;
        }

        private static string EnsureAsciiPortableExe(string exePath)
        {
            if (IsAsciiPath(exePath)) return exePath;
            string srcDir = Path.GetDirectoryName(exePath);
            string exeName = Path.GetFileName(exePath);
            FileInfo info = new FileInfo(exePath);
            string stamp = info.Length.ToString() + "_" + info.LastWriteTimeUtc.Ticks.ToString();
            string tag = "engine_bin_cs_" + Math.Abs(stamp.GetHashCode()).ToString("x8");
            string[] bases = {
                Environment.GetEnvironmentVariable("ProgramData") ?? @"C:\ProgramData",
                Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public",
                Path.GetTempPath(),
                @"C:\"
            };
            foreach (string b in bases)
            {
                if (String.IsNullOrWhiteSpace(b) || !IsAsciiPath(b)) continue;
                try
                {
                    string root = Path.Combine(b, b.Length <= 3 ? "GeoAutoWorkflowGIS_rt" : "GeoAutoWorkflowGIS");
                    string dstDir = Path.Combine(root, tag);
                    string marker = Path.Combine(dstDir, ".gaw_stamp");
                    string dstExe = Path.Combine(dstDir, exeName);
                    if (File.Exists(marker) && File.ReadAllText(marker).Trim() == stamp && File.Exists(dstExe))
                    {
                        return dstExe;
                    }
                    Directory.CreateDirectory(root);
                    string stage = Path.Combine(root, ".stage_" + Guid.NewGuid().ToString("N"));
                    CopyDirectory(srcDir, stage);
                    File.WriteAllText(Path.Combine(stage, ".gaw_stamp"), stamp);
                    if (!Directory.Exists(dstDir))
                    {
                        Directory.Move(stage, dstDir);
                    }
                    else
                    {
                        Directory.Delete(stage, true);
                    }
                    if (File.Exists(dstExe)) return dstExe;
                }
                catch (Exception)
                {
                }
            }
            return exePath;
        }

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
            }
            foreach (string dir in Directory.GetDirectories(sourceDir))
            {
                CopyDirectory(dir, Path.Combine(targetDir, Path.GetFileName(dir)));
            }
        }

        private ProcessStartInfo BuildStartInfo(string[] arguments)
        {
            if (!File.Exists(pythonExe))
            {
                throw new FileNotFoundException("Python interpreter was not found.", pythonExe);
            }
            if (!portable && !File.Exists(engineScript))
            {
                throw new FileNotFoundException("Workflow entry point was not found.", engineScript);
            }
            if (!portable && !File.Exists(Path.Combine(projDirectory, "proj.db")))
            {
                throw new DirectoryNotFoundException("PROJ database was not found in " + projDirectory);
            }
            string runExe = portable ? EnsureAsciiPortableExe(pythonExe) : pythonExe;
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = runExe,
                Arguments = String.Join(" ", Array.ConvertAll(arguments, QuoteArgument)),
                WorkingDirectory = Path.GetDirectoryName(portable ? runExe : engineScript),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["PYTHONUTF8"] = "1";
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            if (portable)
            {
                // 隔离宿主机的 PostGIS/OSGeo4W/Conda 环境变量，同时保留系统代理变量
                foreach (string key in new[] {
                    "PROJ_LIB", "PROJ_DATA", "GDAL_DATA", "GDAL_DRIVER_PATH", "GDAL_CONFIG_FILE",
                    "PROJ_NETWORK", "CURL_CA_BUNDLE", "REQUESTS_CA_BUNDLE", "SSL_CERT_FILE",
                    "PYTHONHOME", "PYTHONPATH", "PYTHONUSERBASE" })
                {
                    info.EnvironmentVariables.Remove(key);
                }
                return info;
            }
            info.EnvironmentVariables["PROJ_LIB"] = projDirectory;
            info.EnvironmentVariables["PROJ_DATA"] = projDirectory;
            info.EnvironmentVariables["GDAL_PAM_ENABLED"] = "NO";
            string pyDir = Path.GetDirectoryName(pythonExe);
            string gdalData = Path.Combine(pyDir, "Library", "share", "gdal");
            if (Directory.Exists(gdalData))
            {
                info.EnvironmentVariables["GDAL_DATA"] = gdalData;
            }
            else
            {
                info.EnvironmentVariables.Remove("GDAL_DATA");
            }
            string caBundle = Path.Combine(pyDir, "Lib", "site-packages", "certifi", "cacert.pem");
            if (File.Exists(caBundle))
            {
                info.EnvironmentVariables["CURL_CA_BUNDLE"] = caBundle;
            }
            return info;
        }

        private ProcessResult Execute(string[] arguments, Action<string> onLog, int timeout)
        {
            using (Process process = new Process { StartInfo = BuildStartInfo(arguments) })
            {
                StringBuilder output = new StringBuilder();
                StringBuilder error = new StringBuilder();
                BlockingCollection<string> logs = null;
                if (onLog != null)
                {
                    logs = new BlockingCollection<string>();
                }
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs line)
                {
                    if (line.Data != null)
                    {
                        output.AppendLine(line.Data);
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs line)
                {
                    if (line.Data != null)
                    {
                        error.AppendLine(line.Data);
                        if (logs != null)
                        {
                            logs.Add(line.Data);
                        }
                    }
                };
                bool drained = false;
                try
                {
                    lock (gate)
                    {
                        if (activeProcess != null)
                        {
                            throw new InvalidOperationException("A Python command is already running.");
                        }
                        if (!process.Start())
                        {
                            throw new InvalidOperationException("Unable to start the configured Python process.");
                        }
                        activeProcess = process;
                        cancelRequested = false;
                    }
                    if (logs != null)
                    {
                        StartLogDelivery(logs, onLog);
                    }
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (timeout != Timeout.Infinite && !process.WaitForExit(timeout))
                    {
                        TryKill(process);
                        throw new TimeoutException("Python environment check timed out.");
                    }
                    process.WaitForExit(); // Also waits for both asynchronous readers to reach EOF.
                    drained = true;
                    lock (gate)
                    {
                        return new ProcessResult
                        {
                            ExitCode = process.ExitCode, Canceled = cancelRequested,
                            Output = output.ToString().Trim(), Error = error.ToString()
                        };
                    }
                }
                finally
                {
                    lock (gate)
                    {
                        if (activeProcess == process)
                        {
                            try
                            {
                                if (!drained)
                                {
                                    TryKill(process);
                                    process.CancelErrorRead();
                                }
                            }
                            catch (InvalidOperationException)
                            {
                                // The asynchronous reader might not have started.
                            }
                            finally
                            {
                                activeProcess = null;
                            }
                        }
                    }
                    if (logs != null)
                    {
                        logs.CompleteAdding();
                    }
                }
            }
        }

        private static void StartLogDelivery(BlockingCollection<string> lines, Action<string> onLog)
        {
            // Keep UI callbacks independent of the pipe readers, even when a callback blocks.
            Thread worker = new Thread(delegate()
            {
                foreach (string line in lines.GetConsumingEnumerable())
                {
                    try
                    {
                        onLog(line);
                    }
                    catch (Exception)
                    {
                        // A caller's logging failure must not interrupt the Python process.
                    }
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private static bool TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    return true;
                }
            }
            catch (InvalidOperationException)
            {
                // The process already exited.
            }
            return false;
        }

        internal static string QuoteArgument(string argument)
        {
            StringBuilder quoted = new StringBuilder();
            quoted.Append('"');
            int slashes = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    slashes++;
                    continue;
                }
                if (character == '"')
                {
                    quoted.Append('\\', 2 * slashes + 1);
                }
                else
                {
                    quoted.Append('\\', slashes);
                }
                slashes = 0;
                quoted.Append(character);
            }
            quoted.Append('\\', 2 * slashes);
            quoted.Append('"');
            return quoted.ToString();
        }

        private sealed class ProcessResult
        {
            public int ExitCode;
            public bool Canceled;
            public string Output;
            public string Error;
        }
    }
}
