/* ============================================================================
 * 文件名：Workflow\WorkflowWorkbenchForm.Jobs.cs
 * 【所属模块与职责】WorkflowWorkbenchForm 的任务编排与后台执行部分，负责离线示例预设加载、
 *   job.json 参数构建、BackgroundWorker 异步调用 PythonWorkflowRunner、取消控制、日志/指标回填与 CSV 导出。
 * 【上游谁调用本文件】由同 Partial 类 WorkflowWorkbenchForm.cs 的按钮与定时器事件调用；
 *   ShowStartupResult() 由 Form1.ApplyDemoStartup() 调用，VerifyPresetsAndAhp() 由 Program.SelfTestWorkbench() 调用。
 * 【本文件向下调用谁】调用 WorkflowJson.SerializeJobJson() 落盘任务文件 → PythonWorkflowRunner 调起
 *   engine\workflow_cli.py（rs-preprocess / terrain-reclass / eco-evaluate / ahp / validate-grid / check-env）
 *   → 完成后通过委托调用 RasterAutoLoader.LoadWorkflowLayers() 把结果加载回主地图。
 * 【核心运行流程】1.BuildJob 组装当前流水线参数并生成独立运行目录 → 2.Background 后台线程写 job.json 并调用引擎
 *   → 3.Present 解析退出码(0/1/2)、统计指标与图层列表 → 4.按需自动回图或导出 UTF-8 BOM 统计 CSV。
 * ============================================================================ */

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GeoAutoWorkflowGIS.Workflow
{
    public sealed partial class WorkflowWorkbenchForm
    {
        private static string Required(string value, string label)
        {
            if (String.IsNullOrWhiteSpace(value)) throw new ArgumentException("请填写" + label + "。");
            return value.Trim();
        }

        private void ReadSettings()
        {
            settings.PythonExePath = Path.GetFullPath(Required(python.Text, "Python 解释器"));
            if (!settings.IsPortableEngine) settings.ProjLibDir = Path.GetFullPath(Required(proj.Text, "PROJ_LIB 目录"));
            settings.OutputRootDir = Path.GetFullPath(Required(output.Text, "输出根目录"));
        }

        private void SaveSettings()
        {
            ReadSettings();
            settings.Save(settingsFile);
            status.Text = "配置已保存";
        }

        /// <summary>
        /// 从 engine\configs\ 载入三条流水线之一的离线示例 JSON 并回填到界面控件。
        /// </summary>
        private void LoadPreset(int index)
        {
            string name = "sample_" + Pipelines[index].Replace('-', '_') + ".json";
            string folder = Path.Combine(Path.GetDirectoryName(settings.EngineScriptPath), "configs");
            Dictionary<string, object> job = WorkflowJson.ReadObject(Path.Combine(folder, name));
            if (WorkflowJson.Text(job, "pipeline") != Pipelines[index]) throw new InvalidDataException("示例流程标识不匹配。");
            if (index == 0)
            {
                inputs.Items.Clear();
                foreach (object path in WorkflowJson.Items(job, "input_paths"))
                    inputs.Items.Add(Path.GetFullPath(Path.Combine(folder, (string)path)));
                Dictionary<string, object> aoi = WorkflowJson.AsObject(job["aoi"]);
                rsAoi.SetFile(Path.GetFullPath(Path.Combine(folder, (string)aoi["path"])));
                crs.Text = WorkflowJson.Text(job, "target_crs");
                res.Value = Convert.ToDecimal(job["resolution_m"], CultureInfo.InvariantCulture);
                mask.Text = WorkflowJson.Text(job, "mask_mode");
                scale.Text = WorkflowJson.Text(job, "scale_mode");
                ndvi.Checked = Object.Equals(job["compute_ndvi"], true);
                skip.Checked = Object.Equals(job["skip_existing"], true);
                gee.Checked = Object.Equals(job["enable_gee_export"], true);
                recursive.Checked = Object.Equals(WorkflowJson.Value(job, "recursive"), true);
            }
            else if (index == 1)
            {
                dem.Text = Path.GetFullPath(Path.Combine(folder, (string)job["dem_path"]));
                cover.Text = Path.GetFullPath(Path.Combine(folder, (string)job["landcover_path"]));
                table.Text = Path.GetFullPath(Path.Combine(folder, (string)job["class_table_path"]));
                elevationMethod.Text = WorkflowJson.Text(job, "dem_reclass_method");
                minEnabled.Checked = job["dem_min_valid"] != null;
                if (minEnabled.Checked) minimum.Value = Convert.ToDecimal(job["dem_min_valid"], CultureInfo.InvariantCulture);
            }
            else
            {
                action.Text = WorkflowJson.Text(job, "action");
                processed.Text = Path.GetFullPath(Path.Combine(folder, (string)job["processed_dir"]));
                settings.EcoEngineDir = Path.GetFullPath(Path.Combine(folder, (string)job["eco_engine_dir"]));
                Dictionary<string, object> options = WorkflowJson.AsObject(job["evaluation"]);
                evaluation.Text = WorkflowJson.Text(options, "mode");
                finalMethod.Text = WorkflowJson.Text(options, "final_method");
                strict.Checked = Object.Equals(options["strict_nodata"], true);
                ecoAoi.SetDefaultBounds();
                // The sample uses the engine's default matrix. Do not silently apply a previous edit.
                useMatrix.Checked = false;
            }
            pipelines.SelectedIndex = index;
            preset.SelectedIndex = index;
            status.Text = "已载入示例：" + preset.Text;
        }

        private double[][] ReadMatrix()
        {
            if (!matrix.EndEdit()) throw new ArgumentException("请先修正判断矩阵中的无效值。");
            double[][] values = new double[5][];
            for (int row = 0; row < 5; row++)
            {
                values[row] = new double[5];
                for (int col = 0; col < 5; col++)
                {
                    if (!PositiveRatio(matrix[col, row].Value, out values[row][col]))
                        throw new ArgumentException("判断矩阵需要有效的正数。");
                }
            }
            return values;
        }

        private Dictionary<string, object> BuildJob(int index)
        {
            Dictionary<string, object> job = new Dictionary<string, object> { { "pipeline", Pipelines[index] } };
            if (index == 0)
            {
                List<string> sources = new List<string>();
                foreach (object item in inputs.Items) sources.Add((string)item);
                job["input_paths"] = sources;
                job["recursive"] = recursive.Checked;
                job["aoi"] = rsAoi.Read();
                job["target_crs"] = Required(crs.Text, "目标 CRS");
                job["resolution_m"] = res.Value;
                job["mask_mode"] = mask.Text;
                job["scale_mode"] = scale.Text;
                job["compute_ndvi"] = ndvi.Checked;
                job["skip_existing"] = skip.Checked;
                job["enable_gee_export"] = gee.Checked;
                if (gee.Checked)
                    job["gee"] = new Dictionary<string, object> { { "project", Required(rsProject.Text, "GEE 项目") },
                        { "start", IsoDate(rsStart) }, { "end", IsoDate(rsEnd) } };
            }
            else if (index == 1)
            {
                job["dem_path"] = Required(dem.Text, "DEM 文件");
                if (cover.Text.Trim().Length > 0) job["landcover_path"] = cover.Text.Trim();
                if (table.Text.Trim().Length > 0) job["class_table_path"] = table.Text.Trim();
                job["dem_reclass_method"] = elevationMethod.Text;
                job["dem_min_valid"] = minEnabled.Checked ? (object)minimum.Value : null;
            }
            else
            {
                job["action"] = action.Text;
                job["eco_engine_dir"] = settings.EcoEngineDir;
                job["resolution_m"] = ecoResolution.Value;
                Dictionary<string, object> options = new Dictionary<string, object>
                {
                    { "mode", evaluation.Text }, { "final_method", finalMethod.Text }, { "strict_nodata", strict.Checked }
                };
                if (useMatrix.Checked) options["ahp_matrix"] = ReadMatrix();
                job["evaluation"] = options;
                if (action.Text == "evaluate")
                {
                    if (evaluation.Text == "data_only") throw new ArgumentException("离线评价请选择 auto 或 custom 模式。");
                    job["processed_dir"] = Required(processed.Text, "已对齐五因子目录");
                }
                else
                {
                    job["aoi"] = ecoAoi.Read();
                    job["population"] = new Dictionary<string, object> { { "year", year.Value } };
                    job["date_range"] = new Dictionary<string, object> { { "start", IsoDate(ecoStart) }, { "end", IsoDate(ecoEnd) } };
                    if (ecoStart.Value.Date >= ecoEnd.Value.Date) throw new ArgumentException("结束日期须晚于开始日期。");
                    if (action.Text == "align") job["input_dir"] = Required(processed.Text, "待对齐原始因子目录");
                    if (action.Text == "probe" || action.Text == "fetch")
                    {
                        job["enable_gee_export"] = true;
                        job["ee_project"] = Required(ecoProject.Text, "GEE 项目");
                    }
                }
            }
            return job;
        }

        private static string IsoDate(DateTimePicker control)
        {
            return control.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static void ExpandImageFolders(Dictionary<string, object> job)
        {
            List<string> files = new List<string>();
            SearchOption scan = (bool)job["recursive"] ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            foreach (string path in (List<string>)job["input_paths"])
            {
                if (!Directory.Exists(path)) { files.Add(path); continue; }
                foreach (string child in Directory.EnumerateFiles(path, "*", scan))
                {
                    string ext = Path.GetExtension(child).ToLowerInvariant();
                    if (ext == ".tif" || ext == ".tiff" || ext == ".vrt") files.Add(child);
                }
            }
            if (files.Count == 0 && !(bool)job["enable_gee_export"]) throw new ArgumentException("请选择至少一幅影像或含有栅格的目录。");
            job["input_paths"] = files;
        }

        /// <summary>
        /// 使用 BackgroundWorker 在后台线程安全执行引擎调用，避免阻塞 WinForms UI 消息循环。
        /// </summary>
        private void Background<T>(string title, Func<PythonWorkflowRunner, T> execute, Action<T> completed)
        {
            if (active != null) throw new InvalidOperationException("请等待当前操作完成。");
            ReadSettings();
            PythonWorkflowRunner runner = new PythonWorkflowRunner(settings);
            active = runner;
            debounce.Stop();
            foreach (Control control in busyControls) control.Enabled = false;
            cancelButton.Enabled = true;
            status.Text = title;
            progress.Style = ProgressBarStyle.Marquee;
            BackgroundWorker worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs args) { args.Result = execute(runner); };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs args)
            {
                bool canceled = cancelTimer.Enabled;
                cancelTimer.Stop();
                active = null;
                progress.Style = ProgressBarStyle.Blocks;
                cancelButton.Enabled = false;
                foreach (Control control in busyControls) control.Enabled = true;
                worker.Dispose();
                if (closing) { Close(); return; }
                if (canceled) { status.Text = "操作已取消"; return; }
                if (args.Error != null) { status.Text = "操作失败"; AppendLog(args.Error.Message); return; }
                Guard(delegate { completed((T)args.Result); });
            };
            worker.RunWorkerAsync();
        }

        private void CancelActive()
        {
            if (active == null) return;
            status.Text = "正在取消…";
            cancelButton.Enabled = false;
            cancelTimer.Start();
            active.Cancel();
        }

        private void AppendLog(string message)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(AppendLog), message); }
                catch (InvalidOperationException) { }
                return;
            }
            log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
        }

        public void CheckEnvironment(bool showDialog)
        {
            Background("正在检查环境…", delegate(PythonWorkflowRunner r) { return r.CheckEnvironment(); },
                delegate(EnvironmentCheckResult check)
                {
                    environment.Text = check.Success ? "可用 · Python " + check.PythonVersion : "环境异常";
                    environment.ForeColor = check.Success ? Color.DarkGreen : Color.Firebrick;
                    string message = check.Success ? check.EngineSource + " " + check.PythonVersion + Environment.NewLine + "PROJ：" + check.ProjLib : check.Message;
                    status.Text = environment.Text;
                    AppendLog(message);
                    if (showDialog) MessageBox.Show(this, message, "Python 处理环境");
                });
        }

        private T WithJobFile<T>(string directory, Dictionary<string, object> job, Func<string, T> execute)
        {
            string path = Path.Combine(directory, "check_" + Guid.NewGuid().ToString("N") + ".json");
            try { WorkflowJson.SerializeJobJson(job, path); return execute(path); }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        private void ValidateGrid()
        {
            Dictionary<string, object> job = new Dictionary<string, object> { { "aoi", rsAoi.Read() },
                { "target_crs", Required(crs.Text, "目标 CRS") }, { "resolution_m", res.Value } };
            Background("正在校验目标网格…", delegate(PythonWorkflowRunner runner)
            {
                return WithJobFile(settings.OutputRootDir, job, delegate(string path) { return runner.ValidateGrid(path, AppendLog); });
            }, delegate(GridValidationResult grid)
            {
                status.Text = grid.ExitCode == 0 ? String.Format(CultureInfo.CurrentCulture, "{0} · {1} × {2} · {3:F2} km²",
                    grid.TargetCrs, grid.Width, grid.Height, grid.AreaKm2) : "网格校验失败：" + grid.Summary;
                AppendLog(status.Text);
            });
        }

        private AhpResult Calculate(PythonWorkflowRunner runner, double[][] values, string directory)
        {
            Dictionary<string, object> data = new Dictionary<string, object> { { "matrix", values }, { "eco_engine_dir", settings.EcoEngineDir } };
            return WithJobFile(directory, data, delegate(string path) { return runner.ComputeAhp(path, null); });
        }

        private void ComputeMatrix()
        {
            double[][] values = ReadMatrix();
            Background("正在计算 AHP…", delegate(PythonWorkflowRunner runner) { return Calculate(runner, values, settings.OutputRootDir); },
                delegate(AhpResult ahp)
                {
                    if (ahp.ExitCode != 0) { status.Text = "AHP 计算失败"; consistency.Text = ""; ahpInfo.Text = ahp.Summary; return; }
                    List<string> labels = new List<string>();
                    for (int i = 0; i < Factors.Length; i++)
                        labels.Add(FactorLabels[i] + " " + ahp.Weights[Factors[i]].ToString("F4", CultureInfo.InvariantCulture));
                    ahpInfo.Text = String.Join("  ", labels.ToArray()) + String.Format(CultureInfo.InvariantCulture, "  λmax {0:F4}  CI {1:F4}  RI {2:F4}  CR {3:F4}",
                        ahp.LambdaMax, ahp.Ci, ahp.Ri, ahp.Cr);
                    consistency.Text = ahp.Consistent ? "一致性通过 (CR < 0.10)" : "一致性不通过";
                    consistency.ForeColor = ahp.Consistent ? Color.DarkGreen : Color.Firebrick;
                    status.Text = consistency.Text;
                    AppendLog(ahpInfo.Text + "   " + consistency.Text);
                });
        }

        /// <summary>
        /// 校验输入、创建独立运行目录、序列化 job.json 并启动对应流水线后台执行。
        /// </summary>
        private void StartWorkflow()
        {
            ReadSettings();
            int index = pipelines.SelectedIndex;
            Dictionary<string, object> job = BuildJob(index);
            string id = Pipelines[index] + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string folder = Path.Combine(settings.OutputRootDir, id);
            if (Directory.Exists(folder)) { id += "_" + Guid.NewGuid().ToString("N").Substring(0, 8); folder = Path.Combine(settings.OutputRootDir, id); }
            job["run_id"] = id;
            job["output_dir"] = folder;
            lastRunDir = folder;
            lastResult = null;
            metrics.Rows.Clear();
            layers.Rows.Clear();
            results.SelectedIndex = 0;
            AppendLog("开始处理：" + folder);
            Background("正在执行自动化处理…", delegate(PythonWorkflowRunner runner)
            {
                if (index == 0) ExpandImageFolders(job);
                if (index == 2)
                {
                    Dictionary<string, object> options = WorkflowJson.AsObject(job["evaluation"]);
                    if ((string)options["mode"] == "custom" && options.ContainsKey("ahp_matrix"))
                    {
                        AhpResult ahp = Calculate(runner, (double[][])options["ahp_matrix"], folder);
                        if (ahp.ExitCode != 0 || !ahp.Consistent) throw new ArgumentException("自定义权重需要通过 AHP 一致性校验。");
                        options["weights"] = ahp.Weights;
                    }
                }
                string path = Path.Combine(folder, "job.json");
                WorkflowJson.SerializeJobJson(job, path);
                return runner.RunWorkflow(path, Path.Combine(folder, "result.json"), AppendLog);
            }, Present);
        }

        private void Present(WorkflowExecutionOutcome outcome)
        {
            Present(outcome, true);
        }

        internal void ShowStartupResult(int presetIndex, WorkflowRunResult result, RasterLoadResult loaded)
        {
            if (presetIndex >= 0) LoadPreset(presetIndex);
            else if (result != null)
            {
                int index = Array.IndexOf(Pipelines, result.Pipeline);
                if (index >= 0) pipelines.SelectedIndex = index;
            }
            if (result == null) return;
            lastRunDir = result.RunDir;
            metrics.Rows.Clear();
            layers.Rows.Clear();
            Present(new WorkflowExecutionOutcome { Result = result, ExitCode = result.ExitCode,
                Status = result.ExitCode == 0 ? WorkflowExitStatus.Success :
                    result.ExitCode == 2 ? WorkflowExitStatus.PartialSuccess : WorkflowExitStatus.Failure,
                Summary = result.Summary }, false);
            List<string> details = new List<string>();
            foreach (WorkflowMetricItem metric in result.Metrics)
            {
                if (metric.Group == "ahp_weights")
                {
                    int index = Array.IndexOf(Factors, metric.Label);
                    details.Add((index < 0 ? metric.Label : FactorLabels[index]) + " " + FormatAhpValue(metric.ValueText));
                }
                if (metric.Group != "ahp") continue;
                if (metric.Label == "consistent")
                {
                    bool pass;
                    if (Boolean.TryParse(metric.ValueText, out pass))
                    {
                        consistency.Text = pass ? "一致性通过 (CR < 0.10)" : "一致性不通过";
                        consistency.ForeColor = pass ? Color.DarkGreen : Color.Firebrick;
                    }
                }
                else details.Add((metric.Label == "lambda_max" ? "λmax" : metric.Label.ToUpperInvariant()) + " " + FormatAhpValue(metric.ValueText));
            }
            if (details.Count > 0)
            {
                ahpInfo.Text = "本次结果：" + String.Join("  ", details.ToArray());
                AppendLog(ahpInfo.Text);
            }
            if (loaded != null)
            {
                AppendLog("已加载图层：" + loaded.LoadedLayers.Count);
                foreach (string warning in loaded.Warnings) AppendLog(warning);
            }
            results.SelectedIndex = metrics.Rows.Count > 0 ? 1 : 0;
        }

        private static string FormatAhpValue(string text)
        {
            double value;
            return Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value.ToString("F4", CultureInfo.InvariantCulture) : text;
        }

        private void Present(WorkflowExecutionOutcome outcome, bool allowAutoLoad)
        {
            string meaning;
            switch (outcome.Status)
            {
                case WorkflowExitStatus.Success: meaning = "成功"; break;
                case WorkflowExitStatus.PartialSuccess: meaning = "部分成功"; break;
                case WorkflowExitStatus.Canceled: meaning = "已取消"; break;
                case WorkflowExitStatus.Failure: meaning = "失败"; break;
                default: meaning = "异常退出"; break;
            }
            status.Text = "退出码 " + outcome.ExitCode + "：" + meaning;
            AppendLog(status.Text + "  " + outcome.Summary);
            lastResult = outcome.Result;
            if (lastResult == null) return;
            foreach (WorkflowMetricItem m in lastResult.Metrics) metrics.Rows.Add(m.Group, m.Label, m.ValueText, m.Unit);
            foreach (WorkflowLayerOutput layer in lastResult.Layers)
            {
                int row = layers.Rows.Add(true, layer.Name, layer.Role, layer.RenderHint, layer.NoDataText, layer.Path);
                layers.Rows[row].Tag = layer;
            }
            foreach (string warning in lastResult.Warnings) AppendLog("提示：" + warning);
            foreach (string error in lastResult.Errors) AppendLog("错误：" + error);
            if (allowAutoLoad && autoLoad.Checked && layers.Rows.Count > 0 && (outcome.ExitCode == 0 || outcome.ExitCode == 2)) LoadSelected();
        }

        private void LoadSelected()
        {
            if (loadLayers == null) return;
            layers.EndEdit();
            List<WorkflowLayerOutput> selected = new List<WorkflowLayerOutput>();
            foreach (DataGridViewRow row in layers.Rows)
                if (Object.Equals(row.Cells[0].Value, true)) selected.Add((WorkflowLayerOutput)row.Tag);
            if (selected.Count == 0) { AppendLog("请先勾选需要加载的图层。"); return; }
            RasterLoadResult loaded = loadLayers(selected, clearMap.Checked);
            AppendLog("已加载图层：" + loaded.LoadedLayers.Count);
            foreach (string warning in loaded.Warnings) AppendLog(warning);
        }

        private void ExportStats()
        {
            if (lastResult == null) throw new InvalidOperationException("请先运行流程以生成统计结果。");
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = "统计结果.csv" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string text;
                if (File.Exists(lastResult.StatsCsv)) text = File.ReadAllText(lastResult.StatsCsv, Encoding.UTF8);
                else
                {
                    StringBuilder csv = new StringBuilder("分组,指标/类别,数值,单位\r\n");
                    foreach (WorkflowMetricItem m in lastResult.Metrics)
                    {
                        string[] fields = { m.Group, m.Label, m.ValueText, m.Unit };
                        for (int i = 0; i < fields.Length; i++) fields[i] = "\"" + (fields[i] ?? "").Replace("\"", "\"\"") + "\"";
                        csv.AppendLine(String.Join(",", fields));
                    }
                    text = csv.ToString();
                }
                File.WriteAllText(dialog.FileName, text, new UTF8Encoding(true));
                AppendLog("已导出统计：" + dialog.FileName);
            }
        }

        private void OpenOutput()
        {
            string folder = lastRunDir ?? output.Text;
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("输出目录尚未生成。");
            Process.Start("explorer.exe", "\"" + Path.GetFullPath(folder) + "\"");
        }

        internal Dictionary<string, object> VerifyPresetsAndAhp(string scratch)
        {
            List<string> verified = new List<string>();
            for (int i = 0; i < Pipelines.Length; i++)
            {
                LoadPreset(i);
                Dictionary<string, object> job = BuildJob(i);
                if (pipelines.SelectedIndex != i || (string)job["pipeline"] != Pipelines[i])
                    throw new InvalidDataException("流程示例加载失败。");
                if (i == 0 && (inputs.Items.Count == 0 || !File.Exists((string)inputs.Items[0]) || res.Value != 300
                    || !File.Exists((string)WorkflowJson.AsObject(job["aoi"])["path"]))) throw new InvalidDataException("遥感示例参数错误。");
                if (i == 1 && (!File.Exists(dem.Text) || !File.Exists(cover.Text) || !File.Exists(table.Text)))
                    throw new InvalidDataException("地形示例参数错误。");
                if (i == 2 && (action.Text != "evaluate" || !Directory.Exists(processed.Text)))
                    throw new InvalidDataException("生态示例参数错误。");
                verified.Add(Pipelines[i]);
            }
            if (matrix.RowCount != 5 || matrix.ColumnCount != 5) throw new InvalidDataException("AHP 矩阵尺寸错误。");
            AhpResult result = Calculate(new PythonWorkflowRunner(settings), ReadMatrix(), scratch);
            if (result.ExitCode != 0 || !result.Consistent || result.Cr >= 0.10 || result.Weights.Count != 5)
                throw new InvalidDataException("AHP 自测失败：" + result.Summary);
            return new Dictionary<string, object> { { "status", "success" }, { "exit_code", 0 }, { "presets", verified },
                { "preset_count", verified.Count }, { "weights", result.Weights }, { "cr", result.Cr }, { "consistent", result.Consistent } };
        }
    }
}
