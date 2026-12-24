/* ============================================================================
 * 文件名：Workflow\WorkflowContracts.cs
 * 【所属模块与职责】工作流运行时配置与跨语言 JSON 契约定义中心，统一包含引擎路径探测（优先内置便携引擎）、
 *   测试数据查找、workflow_settings.json 读写，以及任务结果、网格校验、AHP 权重、缓存状态的解析模型与原子序列化器。
 * 【上游谁调用本文件】被 Form1、Program、Eco\* 无关外的几乎全部 Workflow\* 类以及中国/手动两个工作台广泛引用。
 * 【本文件向下调用谁】仅依赖 .NET 4.0 基础库与 System.Web.Script.Serialization.JavaScriptSerializer（不直接调 ArcObjects 或 Python）。
 * 【核心运行流程】1.WorkflowRuntimeSettings 自动定位便携引擎/Python、PROJ 与本地离线包 → 2.各界面构造字典并通过
 *   WorkflowJson.SerializeJobJson() 原子写入 job.json → 3.Python 返回结果后由 WorkflowRunResult/AhpResult/GridValidationResult 反序列化消费。
 * ============================================================================ */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GeoAutoWorkflowGIS.Workflow
{
    /// <summary>
    /// 全局运行时配置模型（负责自动探测内置便携引擎、Conda Python、PROJ 库与本地离线数据包）。
    /// </summary>
    public sealed class WorkflowRuntimeSettings
    {
        private const string PortableName = "geo_workflow_engine.exe";
        private string detectedPython;
        private string configuredPython;
        public string PythonExePath { get; set; }
        public bool IsPortableEngine
        {
            get { return String.Equals(Path.GetFileName(PythonExePath), PortableName, StringComparison.OrdinalIgnoreCase); }
        }
        public string EngineSourceLabel
        {
            get
            {
                if (IsPortableEngine) return "内置便携引擎";
                return PythonExePath == detectedPython ? "系统/Conda Python" : "用户配置 Python";
            }
        }
        public string CosPublicBaseUrl { get; set; }
        public string ProjLibDir { get; set; }
        public string EngineScriptPath { get; set; }
        public string EcoEngineDir { get; set; }
        public string OutputRootDir { get; set; }

        // V2 China 5-factor dual-mode data source & cache settings
        public string DataSourceMode { get; set; }
        public string LocalBundleDir { get; set; }
        public string RemoteManifestUrl { get; set; }
        public string CosCredFile { get; set; }
        public string CosPrefix { get; set; }
        public string CacheDir { get; set; }

        public WorkflowRuntimeSettings()
        {
            EngineScriptPath = FindEngineScript();
            string projectRoot = FindProjectRoot(EngineScriptPath);
            SelectEngine(projectRoot, null);
            EcoEngineDir = AutoDetectLegacyEcoDir(projectRoot);
            OutputRootDir = Path.Combine(projectRoot, "output", "runs");

            DataSourceMode = "local";
            LocalBundleDir = AutoDetectLocalBundle();
            CosPublicBaseUrl = "";
            RemoteManifestUrl = "";
            CosCredFile = "";
            CosPrefix = "china/china-dual-scale-2021-v1";
            CacheDir = Path.Combine(projectRoot, "output", "cache");
        }

        private static string FindEngineScript()
        {
            DirectoryInfo current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (current != null)
            {
                string candidate = Path.Combine(current.FullName, "engine", "workflow_cli.py");
                if (File.Exists(candidate) || File.Exists(Path.Combine(current.FullName, "engine_bin", PortableName)))
                {
                    return candidate;
                }
                current = current.Parent;
            }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine", "workflow_cli.py");
        }

        private static string FindProjectRoot(string engineScript)
        {
            string engineDir = Path.GetDirectoryName(engineScript);
            if (!String.IsNullOrEmpty(engineDir))
            {
                string parent = Path.GetDirectoryName(engineDir);
                if (!String.IsNullOrEmpty(parent))
                {
                    return parent;
                }
            }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        public static string SettingsPath()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "workflow_settings.json");
            if (File.Exists(path)) return path;
            return Path.Combine(FindProjectRoot(FindEngineScript()), "workflow_settings.json");
        }

        public string EngineResource(string folder, string name)
        {
            string path = Path.Combine(Path.GetDirectoryName(EngineScriptPath), folder, name);
            if (File.Exists(path)) return path;
            string bin = IsPortableEngine ? Path.GetDirectoryName(PythonExePath)
                : Path.Combine(FindProjectRoot(EngineScriptPath), "engine_bin");
            return Path.Combine(Path.Combine(bin, "_internal", "engine"), folder, name);
        }

        private void SelectEngine(string root, string configured)
        {
            configuredPython = configured;
            string envPython = (Environment.GetEnvironmentVariable("GEOAUTO_PYTHON") ?? "").Trim();
            foreach (string file in new[] {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine_bin", PortableName),
                Path.Combine(root, "engine_bin", PortableName), configured, envPython })
            {
                if (!File.Exists(file)) continue;
                PythonExePath = Path.GetFullPath(file);
                detectedPython = null;
                ProjLibDir = IsPortableEngine ? "" : AutoDetectProjDir(PythonExePath);
                return;
            }
            detectedPython = PythonExePath = AutoDetectPython();
            ProjLibDir = AutoDetectProjDir(PythonExePath);
        }

        private static string AutoDetectPython()
        {
            List<string> candidates = new List<string>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!String.IsNullOrWhiteSpace(userProfile))
            {
                candidates.Add(Path.Combine(userProfile, ".conda", "envs", "gis", "python.exe"));
                candidates.Add(Path.Combine(userProfile, "miniconda3", "envs", "gis", "python.exe"));
                candidates.Add(Path.Combine(userProfile, "anaconda3", "envs", "gis", "python.exe"));
            }
            string condaPrefix = Environment.GetEnvironmentVariable("CONDA_PREFIX");
            if (!String.IsNullOrWhiteSpace(condaPrefix))
            {
                candidates.Add(Path.Combine(condaPrefix.Trim(), "python.exe"));
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(Path.PathSeparator))
            {
                if (!String.IsNullOrWhiteSpace(dir))
                {
                    candidates.Add(Path.Combine(dir.Trim(), "python.exe"));
                }
            }
            // First pass: prefer a GIS-capable interpreter (has rasterio package + proj.db)
            string fallbackExisting = null;
            foreach (string candidate in candidates)
            {
                try
                {
                    if (String.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
                    {
                        continue;
                    }
                    string full = Path.GetFullPath(candidate);
                    if (fallbackExisting == null)
                    {
                        fallbackExisting = full;
                    }
                    string pyDir = Path.GetDirectoryName(full);
                    bool hasRasterio = Directory.Exists(Path.Combine(pyDir, "Lib", "site-packages", "rasterio"));
                    bool hasProj = !String.IsNullOrEmpty(AutoDetectProjDir(full));
                    if (hasRasterio && hasProj)
                    {
                        return full;
                    }
                }
                catch (Exception)
                {
                }
            }
            return fallbackExisting ?? "python.exe";
        }

        public static string AutoDetectProjDir(string pythonExe)
        {
            if (!String.IsNullOrWhiteSpace(pythonExe))
            {
                try
                {
                    string pyDir = Path.GetDirectoryName(Path.GetFullPath(pythonExe));
                    if (!String.IsNullOrEmpty(pyDir))
                    {
                        string[] rels = {
                            Path.Combine(pyDir, "Library", "share", "proj"),
                            Path.Combine(pyDir, "share", "proj"),
                            Path.Combine(pyDir, @"Lib\site-packages\pyproj\proj_dir\share\proj")
                        };
                        foreach (string dir in rels)
                        {
                            if (File.Exists(Path.Combine(dir, "proj.db")))
                            {
                                return dir;
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }
            string envProj = Environment.GetEnvironmentVariable("PROJ_DATA")
                ?? Environment.GetEnvironmentVariable("PROJ_LIB") ?? "";
            if (!String.IsNullOrWhiteSpace(envProj)
                && envProj.IndexOf("postgis", StringComparison.OrdinalIgnoreCase) < 0
                && File.Exists(Path.Combine(envProj, "proj.db")))
            {
                return envProj;
            }
            return "";
        }

        private static string AutoDetectLegacyEcoDir(string projectRoot)
        {
            string envDir = Environment.GetEnvironmentVariable("GEOAUTO_ECO_ENGINE_DIR");
            if (!String.IsNullOrWhiteSpace(envDir) && Directory.Exists(envDir))
            {
                return Path.GetFullPath(envDir);
            }
            string local = Path.Combine(projectRoot, "eco_factors");
            return Directory.Exists(local) ? local : "";
        }

        internal static string FindTestFile(string relativePath)
        {
            DirectoryInfo current = new DirectoryInfo(System.Windows.Forms.Application.StartupPath);
            for (int level = 0; level <= 4 && current != null; level++, current = current.Parent)
            {
                string file = FindInDataFolders(current, relativePath);
                if (file.Length > 0) return file;
                if (level == 4 && current.Parent != null && Directory.Exists(Path.Combine(current.FullName, "src")))
                    return FindInDataFolders(current.Parent, relativePath); // 开发时数据与仓库并列。
            }
            return "";
        }

        private static string FindInDataFolders(DirectoryInfo root, string relativePath)
        {
            foreach (string folder in new[] { "sample_data", "test_data", "测试数据", "2_测试数据" })
            {
                string path = Path.Combine(root.FullName, folder, relativePath);
                if (File.Exists(path)) return path;
            }
            return "";
        }

        private static string AutoDetectLocalBundle()
        {
            string manifest = FindTestFile(@"eco_luding\china_pilot_bundle\manifest.json");
            if (manifest.Length == 0) manifest = FindTestFile(@"china_pilot_bundle\manifest.json");
            return manifest.Length > 0 ? Path.GetDirectoryName(manifest) : "";
        }

        public static WorkflowRuntimeSettings LoadOrDefault(string path)
        {
            WorkflowRuntimeSettings settings = new WorkflowRuntimeSettings();
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return settings;
            }
            IDictionary<string, object> data = WorkflowJson.ReadObject(path);
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(path));

            string configuredPy = ReadPath(data, "PythonExePath", baseDir, null);
            settings.SelectEngine(FindProjectRoot(settings.EngineScriptPath), configuredPy);
            string configuredProj = ReadPath(data, "ProjLibDir", baseDir, null);
            if (!settings.IsPortableEngine && !String.IsNullOrWhiteSpace(configuredProj) && File.Exists(Path.Combine(configuredProj, "proj.db")))
            {
                settings.ProjLibDir = configuredProj;
            }
            string configuredEngine = ReadPath(data, "EngineScriptPath", baseDir, null);
            if (!String.IsNullOrWhiteSpace(configuredEngine) && File.Exists(configuredEngine))
            {
                settings.EngineScriptPath = configuredEngine;
            }
            string configuredEco = ReadPath(data, "EcoEngineDir", baseDir, null);
            if (!String.IsNullOrWhiteSpace(configuredEco) && Directory.Exists(configuredEco))
            {
                settings.EcoEngineDir = configuredEco;
            }
            settings.OutputRootDir = ReadPath(data, "OutputRootDir", baseDir, settings.OutputRootDir);

            string mode = WorkflowJson.Text(data, "DataSourceMode");
            if (!String.IsNullOrWhiteSpace(mode))
            {
                settings.DataSourceMode = mode;
            }
            settings.LocalBundleDir = ReadPath(data, "LocalBundleDir", baseDir, settings.LocalBundleDir);
            settings.CosPublicBaseUrl = WorkflowJson.Text(data, "CosPublicBaseUrl") ?? "";
            string remoteUrl = WorkflowJson.Text(data, "RemoteManifestUrl");
            if (remoteUrl != null)
            {
                settings.RemoteManifestUrl = remoteUrl;
            }
            string cosCred = ReadPath(data, "CosCredFile", baseDir, null);
            if (!String.IsNullOrWhiteSpace(cosCred))
            {
                settings.CosCredFile = cosCred;
            }
            string cosPrefix = WorkflowJson.Text(data, "CosPrefix");
            if (cosPrefix != null)
            {
                settings.CosPrefix = cosPrefix;
            }
            settings.CacheDir = ReadPath(data, "CacheDir", baseDir, settings.CacheDir);
            return settings;
        }

        private static string ReadPath(IDictionary<string, object> data, string key, string baseDir, string fallback)
        {
            string value = WorkflowJson.Text(data, key);
            if (String.IsNullOrWhiteSpace(value))
            {
                return fallback;
            }
            return Path.GetFullPath(Path.Combine(baseDir, value));
        }

        public void Save(string path)
        {
            WorkflowJson.SerializeJobJson(new Dictionary<string, object>
            {
                { "PythonExePath", (IsPortableEngine || PythonExePath == detectedPython ? configuredPython : PythonExePath) ?? "" },
                { "ProjLibDir", ProjLibDir ?? "" },
                { "EngineScriptPath", EngineScriptPath ?? "" },
                { "EcoEngineDir", EcoEngineDir ?? "" },
                { "OutputRootDir", OutputRootDir ?? "" },
                { "DataSourceMode", DataSourceMode ?? "local" },
                { "LocalBundleDir", LocalBundleDir ?? "" },
                { "CosPublicBaseUrl", CosPublicBaseUrl ?? "" },
                { "RemoteManifestUrl", RemoteManifestUrl ?? "" },
                { "CosCredFile", CosCredFile ?? "" },
                { "CosPrefix", CosPrefix ?? "" },
                { "CacheDir", CacheDir ?? "" }
            }, path);
        }
    }

    public sealed class ChinaCacheInfo
    {
        public string Action { get; private set; }
        public string CacheDir { get; private set; }
        public int EntryCount { get; private set; }
        public int RemovedEntries { get; private set; }
        public double TotalMb { get; private set; }
        public string Summary { get; private set; }

        public static ChinaCacheInfo Parse(string json)
        {
            IDictionary<string, object> data = WorkflowJson.ParseObject(json);
            return new ChinaCacheInfo
            {
                Action = WorkflowJson.Text(data, "action"),
                CacheDir = WorkflowJson.Text(data, "cache_dir"),
                EntryCount = WorkflowJson.Int(data, "entry_count", 0),
                RemovedEntries = WorkflowJson.Int(data, "removed_entries", 0),
                TotalMb = WorkflowJson.Number(data, "total_mb", 0),
                Summary = WorkflowJson.Text(data, "summary")
            };
        }
    }

    public sealed class WorkflowLayerOutput
    {
        public string Name { get; set; }
        public string Role { get; set; }
        public string Path { get; set; }
        public string RenderHint { get; set; }
        public string NoDataText { get; set; }
        internal string[] ClassLabels { get; set; }

        internal static WorkflowLayerOutput FromJson(IDictionary<string, object> data)
        {
            return new WorkflowLayerOutput
            {
                Name = WorkflowJson.Text(data, "name"),
                Role = WorkflowJson.Text(data, "role"),
                Path = WorkflowJson.Text(data, "path"),
                RenderHint = WorkflowJson.Text(data, "render_hint"),
                NoDataText = WorkflowJson.Text(data, "nodata")
            };
        }
    }

    public sealed class WorkflowMetricItem
    {
        public string Group { get; set; }
        public string Label { get; set; }
        public string ValueText { get; set; }
        public string Unit { get; set; }

        internal static WorkflowMetricItem FromJson(IDictionary<string, object> data)
        {
            return new WorkflowMetricItem
            {
                Group = WorkflowJson.Text(data, "group"),
                Label = WorkflowJson.Text(data, "label"),
                ValueText = WorkflowJson.Text(data, "value"),
                Unit = WorkflowJson.Text(data, "unit")
            };
        }
    }

    /// <summary>
    /// 引擎输出的 workflow_result.json 强类型契约模型（含图层列表、统计指标、报告路径与警告/错误）。
    /// </summary>
    public sealed class WorkflowRunResult
    {
        public string SchemaVersion { get; private set; }
        public string Pipeline { get; private set; }
        public string RunId { get; private set; }
        public string RunDir { get; private set; }
        public string Status { get; private set; }
        public int ExitCode { get; private set; }
        public string Summary { get; private set; }
        public IList<WorkflowLayerOutput> Layers { get; private set; }
        public IList<WorkflowMetricItem> Metrics { get; private set; }
        public string StatsCsv { get; private set; }
        public string ManifestJson { get; private set; }
        public string ReportJson { get; private set; }
        public IList<string> Warnings { get; private set; }
        public IList<string> Errors { get; private set; }

        public static WorkflowRunResult Load(string path)
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public static WorkflowRunResult Parse(string json)
        {
            IDictionary<string, object> data = WorkflowJson.ParseObject(json);
            List<WorkflowLayerOutput> layers = new List<WorkflowLayerOutput>();
            foreach (object item in WorkflowJson.Items(data, "layers"))
            {
                layers.Add(WorkflowLayerOutput.FromJson(WorkflowJson.AsObject(item)));
            }
            List<WorkflowMetricItem> metrics = new List<WorkflowMetricItem>();
            foreach (object item in WorkflowJson.Items(data, "metrics"))
            {
                metrics.Add(WorkflowMetricItem.FromJson(WorkflowJson.AsObject(item)));
            }
            return new WorkflowRunResult
            {
                SchemaVersion = WorkflowJson.Text(data, "schema_version"),
                Pipeline = WorkflowJson.Text(data, "pipeline"),
                RunId = WorkflowJson.Text(data, "run_id"),
                RunDir = WorkflowJson.Text(data, "run_dir"),
                Status = WorkflowJson.Text(data, "status"),
                ExitCode = WorkflowJson.Int(data, "exit_code", -1),
                Summary = WorkflowJson.Text(data, "summary"),
                Layers = layers.AsReadOnly(),
                Metrics = metrics.AsReadOnly(),
                StatsCsv = WorkflowJson.Text(data, "stats_csv"),
                ManifestJson = WorkflowJson.Text(data, "manifest_json"),
                ReportJson = WorkflowJson.Text(data, "report_json"),
                Warnings = ReadMessages(data, "warnings"),
                Errors = ReadMessages(data, "errors")
            };
        }

        private static IList<string> ReadMessages(IDictionary<string, object> data, string key)
        {
            List<string> messages = new List<string>();
            foreach (object item in WorkflowJson.Items(data, key))
            {
                messages.Add(WorkflowJson.DisplayText(item));
            }
            return messages.AsReadOnly();
        }
    }

    public sealed class GridValidationResult
    {
        public string Status { get; private set; }
        public int ExitCode { get; private set; }
        public string TargetCrs { get; private set; }
        public double ResolutionM { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public double AreaKm2 { get; private set; }
        public IList<double> Bounds { get; private set; }
        public string Summary { get; private set; }

        public static GridValidationResult Parse(string json, double configuredResolutionM)
        {
            IDictionary<string, object> data = WorkflowJson.ParseObject(json);
            List<double> bounds = new List<double>();
            foreach (object value in WorkflowJson.Items(data, "bounds"))
            {
                bounds.Add(Convert.ToDouble(value, CultureInfo.InvariantCulture));
            }
            return new GridValidationResult
            {
                Status = WorkflowJson.Text(data, "status"),
                ExitCode = WorkflowJson.Int(data, "exit_code", -1),
                TargetCrs = WorkflowJson.Text(data, "target_crs") ?? WorkflowJson.Text(data, "crs"),
                ResolutionM = WorkflowJson.Number(data, "resolution_m", configuredResolutionM),
                Width = WorkflowJson.Int(data, "width", 0),
                Height = WorkflowJson.Int(data, "height", 0),
                AreaKm2 = WorkflowJson.Number(data, "area_km2", 0),
                Bounds = bounds.AsReadOnly(),
                Summary = WorkflowJson.Text(data, "summary")
            };
        }
    }

    public sealed class AhpResult
    {
        public string Status { get; private set; }
        public int ExitCode { get; private set; }
        public IDictionary<string, double> Weights { get; private set; }
        public double LambdaMax { get; private set; }
        public double Ci { get; private set; }
        public double Ri { get; private set; }
        public double Cr { get; private set; }
        public bool Consistent { get; private set; }
        public string Summary { get; private set; }

        public static AhpResult Parse(string json)
        {
            IDictionary<string, object> data = WorkflowJson.ParseObject(json);
            IDictionary<string, double> weights = new Dictionary<string, double>(StringComparer.Ordinal);
            object rawWeights = WorkflowJson.Value(data, "weights");
            if (rawWeights != null)
            {
                foreach (KeyValuePair<string, object> entry in WorkflowJson.AsObject(rawWeights))
                {
                    weights.Add(entry.Key, Convert.ToDouble(entry.Value, CultureInfo.InvariantCulture));
                }
            }
            return new AhpResult
            {
                Status = WorkflowJson.Text(data, "status"),
                ExitCode = WorkflowJson.Int(data, "exit_code", -1),
                Weights = weights,
                LambdaMax = WorkflowJson.Number(data, "lambda_max", 0),
                Ci = WorkflowJson.Number(data, "ci", 0),
                Ri = WorkflowJson.Number(data, "ri", 0),
                Cr = WorkflowJson.Number(data, "cr", 0),
                Consistent = Object.Equals(WorkflowJson.Value(data, "consistent"), true),
                Summary = WorkflowJson.Text(data, "summary")
            };
        }
    }

    /// <summary>
    /// 基于 .NET 4.0 JavaScriptSerializer 的轻量 JSON 读写与临时文件原子落盘工具。
    /// </summary>
    public static class WorkflowJson
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        private static JavaScriptSerializer CreateSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        }

        public static string Serialize(object value)
        {
            return CreateSerializer().Serialize(value);
        }

        public static void SerializeJobJson(Dictionary<string, object> payload, string targetPath)
        {
            string target = Path.GetFullPath(targetPath);
            string directory = Path.GetDirectoryName(target);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temporary, Serialize(payload) + "\n", Utf8);
                if (File.Exists(target))
                {
                    File.Replace(temporary, target, null);
                }
                else
                {
                    File.Move(temporary, target);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        internal static Dictionary<string, object> ParseObject(string json)
        {
            return AsObject(CreateSerializer().DeserializeObject(json));
        }

        internal static Dictionary<string, object> ReadObject(string path)
        {
            return ParseObject(File.ReadAllText(path, Encoding.UTF8));
        }

        internal static Dictionary<string, object> AsObject(object item)
        {
            Dictionary<string, object> map = item as Dictionary<string, object>;
            if (map == null)
            {
                throw new InvalidDataException("Expected a JSON object.");
            }
            return map;
        }

        internal static object Value(IDictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value : null;
        }

        internal static string DisplayText(object value)
        {
            if (value == null)
            {
                return null;
            }
            if (value is string)
            {
                return (string)value;
            }
            if (value is IEnumerable || value is bool)
            {
                return Serialize(value);
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        internal static string Text(IDictionary<string, object> data, string key)
        {
            return DisplayText(Value(data, key));
        }

        internal static int Int(IDictionary<string, object> data, string key, int fallback)
        {
            object value = Value(data, key);
            return value == null ? fallback : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        internal static double Number(IDictionary<string, object> data, string key, double fallback)
        {
            object value = Value(data, key);
            return value == null ? fallback : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }

        internal static IEnumerable Items(IDictionary<string, object> data, string key)
        {
            object value = Value(data, key);
            if (value == null)
            {
                return new object[0];
            }
            IEnumerable items = value as IEnumerable;
            if (items == null || value is string || value is IDictionary)
            {
                throw new InvalidDataException("Expected a JSON array for " + key + ".");
            }
            return items;
        }
    }
}
