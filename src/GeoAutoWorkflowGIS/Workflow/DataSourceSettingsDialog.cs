/* ============================================================================
 * 文件名：Workflow\DataSourceSettingsDialog.cs
 * 【所属模块与职责】V2 数据源与本地切片缓存管理对话框，用于切换 local（本地离线包）、public_url（公开 HTTPS）、
 *   cos（私有腾讯云 COS）、remote_cog（自定义清单）和 auto 五种模式，并支持查看/一键清理切片缓存。
 * 【上游谁调用本文件】由 Form1.OpenDataSourceSettings()（顶部生态菜单）及 ChinaEcoWorkbenchForm 顶部按钮模态打开。
 * 【本文件向下调用谁】读写 WorkflowRuntimeSettings 并保存到 workflow_settings.json；
 *   点击缓存按钮时通过 PythonWorkflowRunner.ManageChinaCache() → engine\workflow_cli.py china-cache → geo_workflow\china_eco.py。
 * 【核心运行流程】1.BindValues 回显当前配置 → 2.用户切换模式/路径或点击查看/清理缓存
 *   → 3.ApplyToSettings 写回配置对象 → 4.SaveAndClose 原子写入 workflow_settings.json 并返回 OK。
 * ============================================================================ */

using System;
using System.Drawing;
using System.Windows.Forms;

namespace GeoAutoWorkflowGIS.Workflow
{
    /// <summary>
    /// V2 数据源与本地切片缓存配置对话框。
    /// </summary>
    public sealed class DataSourceSettingsDialog : Form
    {
        private readonly WorkflowRuntimeSettings settings;
        private readonly string settingsPath;

        private static readonly string[] Modes = { "local", "public_url", "cos", "remote_cog", "auto" };
        private ComboBox modeCombo;
        private TextBox publicUrlBox;
        private TextBox localBundleBox;
        private TextBox cosCredBox;
        private TextBox cosPrefixBox;
        private TextBox remoteUrlBox;
        private TextBox cacheDirBox;
        private Label cacheStatusLabel;

        public DataSourceSettingsDialog(WorkflowRuntimeSettings runtimeSettings, string configFilePath)
        {
            settings = runtimeSettings;
            settingsPath = configFilePath;
            InitializeUi();
            BindValues();
        }

        private void InitializeUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(580, 415);
            Font = new Font("Microsoft YaHei UI", 9F);
            Text = "数据源与切片缓存设置";

            int y = 18;
            AddLabel("数据源模式：", 18, y + 3);
            modeCombo = new ComboBox { Left = 128, Top = y, Width = 432, DropDownStyle = ComboBoxStyle.DropDownList };
            modeCombo.Items.AddRange(new object[] {
                "local（本地离线包）", "public_url（公开只读 HTTPS URL · 零密钥）",
                "cos（腾讯云私有 COS · 需凭据）", "remote_cog（自定义清单 URL）", "auto（智能优先 / 离线回退）" });
            Controls.Add(modeCombo);
            y += 38;

            AddLabel("本地数据包：", 18, y + 3);
            localBundleBox = new TextBox { Left = 128, Top = y, Width = 355 };
            Button browseLocal = new Button { Text = "浏览...", Left = 490, Top = y - 1, Width = 70, Height = 25 };
            browseLocal.Click += delegate { BrowseFolder(localBundleBox); };
            Controls.AddRange(new Control[] { localBundleBox, browseLocal });
            y += 38;

            AddLabel("公开只读基址 URL", 12, y + 3);
            publicUrlBox = new TextBox { Left = 128, Top = y, Width = 432 };
            Controls.Add(publicUrlBox);
            y += 38;

            AddLabel("COS 凭据文件：", 18, y + 3);
            cosCredBox = new TextBox { Left = 128, Top = y, Width = 355 };
            Button browseCred = new Button { Text = "浏览...", Left = 490, Top = y - 1, Width = 70, Height = 25 };
            browseCred.Click += delegate { BrowseFile(cosCredBox, "JSON 凭据 (*.json)|*.json|所有文件 (*.*)|*.*"); };
            Controls.AddRange(new Control[] { cosCredBox, browseCred });
            y += 38;

            AddLabel("COS 对象前缀：", 18, y + 3);
            cosPrefixBox = new TextBox { Left = 128, Top = y, Width = 432 };
            Controls.Add(cosPrefixBox);
            y += 38;

            AddLabel("公网清单 URL：", 18, y + 3);
            remoteUrlBox = new TextBox { Left = 128, Top = y, Width = 432 };
            Controls.Add(remoteUrlBox);
            y += 38;

            AddLabel("本地缓存目录：", 18, y + 3);
            cacheDirBox = new TextBox { Left = 128, Top = y, Width = 355 };
            Button browseCache = new Button { Text = "浏览...", Left = 490, Top = y - 1, Width = 70, Height = 25 };
            browseCache.Click += delegate { BrowseFolder(cacheDirBox); };
            Controls.AddRange(new Control[] { cacheDirBox, browseCache });
            y += 40;

            Button inspectBtn = new Button { Text = "查看缓存占用", Left = 128, Top = y, Width = 110, Height = 28 };
            inspectBtn.Click += delegate { RunCacheAction("inspect"); };
            Button clearBtn = new Button { Text = "一键清理缓存", Left = 246, Top = y, Width = 110, Height = 28 };
            clearBtn.Click += delegate { RunCacheAction("clear"); };
            cacheStatusLabel = new Label { Left = 366, Top = y + 5, Width = 195, ForeColor = Color.DimGray, Text = "按需查看缓存" };
            Controls.AddRange(new Control[] { inspectBtn, clearBtn, cacheStatusLabel });
            y += 46;

            AddLabel("当前引擎来源：", 18, y + 5);
            Controls.Add(new Label { Left = 128, Top = y + 5, Width = 233, Text = settings.EngineSourceLabel,
                                     ForeColor = Color.DarkSlateBlue });
            Button saveBtn = new Button { Text = "保存设置", Left = 380, Top = y, Width = 88, Height = 30 };
            saveBtn.Click += delegate { SaveAndClose(); };
            Button cancelBtn = new Button { Text = "取消", Left = 474, Top = y, Width = 86, Height = 30, DialogResult = DialogResult.Cancel };
            CancelButton = cancelBtn;
            Controls.AddRange(new Control[] { saveBtn, cancelBtn });
        }

        private void AddLabel(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, Left = x, Top = y, Width = 110 });
        }

        private void BindValues()
        {
            modeCombo.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, (settings.DataSourceMode ?? "local").ToLowerInvariant()));
            publicUrlBox.Text = settings.CosPublicBaseUrl ?? "";
            localBundleBox.Text = settings.LocalBundleDir ?? "";
            cosCredBox.Text = settings.CosCredFile ?? "";
            cosPrefixBox.Text = settings.CosPrefix ?? "";
            remoteUrlBox.Text = settings.RemoteManifestUrl ?? "";
            cacheDirBox.Text = settings.CacheDir ?? "";
        }

        private void ApplyToSettings()
        {
            settings.DataSourceMode = Modes[Math.Max(0, modeCombo.SelectedIndex)];
            settings.CosPublicBaseUrl = publicUrlBox.Text.Trim();
            settings.LocalBundleDir = localBundleBox.Text.Trim();
            settings.CosCredFile = cosCredBox.Text.Trim();
            settings.CosPrefix = cosPrefixBox.Text.Trim();
            settings.RemoteManifestUrl = remoteUrlBox.Text.Trim();
            settings.CacheDir = cacheDirBox.Text.Trim();
        }

        /// <summary>
        /// 将界面修改回写配置并调用 PythonWorkflowRunner 的 china-cache 子命令查看或清理本地缓存。
        /// </summary>
        private void RunCacheAction(string action)
        {
            try
            {
                ApplyToSettings();
                PythonWorkflowRunner runner = new PythonWorkflowRunner(settings);
                ChinaCacheInfo info = runner.ManageChinaCache(action, settings.CacheDir, null);
                cacheStatusLabel.ForeColor = Color.DarkGreen;
                cacheStatusLabel.Text = action == "clear"
                    ? "已清理 " + info.RemovedEntries + " 条缓存"
                    : info.EntryCount + " 条 / " + info.TotalMb.ToString("0.00") + " MB";
            }
            catch (Exception error)
            {
                cacheStatusLabel.ForeColor = Color.Firebrick;
                cacheStatusLabel.Text = "操作失败";
                MessageBox.Show(this, error.Message, "缓存管理", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveAndClose()
        {
            try
            {
                ApplyToSettings();
                if (!String.IsNullOrWhiteSpace(settingsPath))
                {
                    settings.Save(settingsPath);
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "保存配置失败：" + error.Message, "数据源设置");
            }
        }

        private void BrowseFolder(TextBox target)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { SelectedPath = target.Text })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.SelectedPath;
            }
        }

        private void BrowseFile(TextBox target, string filter)
        {
            using (OpenFileDialog dialog = new OpenFileDialog { Filter = filter, FileName = target.Text })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
            }
        }
    }
}
