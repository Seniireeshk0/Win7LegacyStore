using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Win7LiteLauncher
{
    public class OptionItem
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public bool DefaultChecked { get; set; }
        public bool IsSeparatorAfter { get; set; }
        public CheckBox Control { get; set; }
    }

    public class WimImageInfo
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public string DisplayText
        {
            get { return string.Format("Index : {0}", Index); }
        }
        public override string ToString()
        {
            return DisplayText;
        }
    }

    public class LauncherForm : Form
    {
        private List<OptionItem> _leftOptions = new List<OptionItem>();
        private List<OptionItem> _rightOptions = new List<OptionItem>();
        private List<WimImageInfo> _wimImages = new List<WimImageInfo>();

        private bool _winPeMode = false;
        private bool _isRunning = false;
        private volatile bool _cancelRequested = false;
        private string _targetDir = "C:\\";
        private string _selectedWimPath = "";

        private Button _infoBtn;
        private Button _modeBtn;
        private Button _partitionBtn;
        private Button _refreshBtn;
        private Button _closeBtn;

        private Panel _leftColPanel;
        private Panel _rightColPanel;

        private Button _startBtn;
        private Button _stopBtn;
        private ProgressBar _progressBar;
        private Label _bannerLabel;

        private ComboBox _wimFileCombo;
        private ComboBox _indexCombo;
        private ComboBox _editionCombo;
        private Label _footerLabel;

        public LauncherForm()
        {
            BuildOptionDefinitions();
            InitializeUi();
            DetectEnvironmentAndWims();
        }

        public int TotalOptionsCount
        {
            get { return _leftOptions.Count + _rightOptions.Count; }
        }

        private void BuildOptionDefinitions()
        {
            _leftOptions.Clear();
            _leftOptions.Add(new OptionItem { Id = "app_supermium", Label = "Установить браузер Supermium (Win7)", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "app_store", Label = "Установить Win7 Legacy Store", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "app_reit", Label = "Установить Reit Launcher (Reit Lite)", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "app_sdio", Label = "Установить Snappy Driver Installer (SDIO)", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "app_vxkex", Label = "Установить VxKex-NEXT (API Win10)", DefaultChecked = true, IsSeparatorAfter = true });

            _leftOptions.Add(new OptionItem { Id = "tweak_firstlogon", Label = "Набор твиков оптимизации (firstlogon.reg)", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "tweak_tls12", Label = "Включить TLS 1.2 (Schannel) для HTTPS", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "tweak_services", Label = "Отключить WSearch, Superfetch и ReadyBoot", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "tweak_hibernate", Label = "Отключить режим гибернации", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "tweak_telemetry", Label = "Отключить телеметрию и CEIP", DefaultChecked = true, IsSeparatorAfter = true });

            _leftOptions.Add(new OptionItem { Id = "tweak_hidden", Label = "Показать скрытые файлы, папки и расширения", DefaultChecked = true });
            _leftOptions.Add(new OptionItem { Id = "tweak_uac", Label = "Отключить контроль учётных записей (UAC)", DefaultChecked = false });

            _rightOptions.Clear();
            _rightOptions.Add(new OptionItem { Id = "tweak_nodriverauto", Label = "Отключить автоустановку драйверов", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_nofirewall", Label = "Отключить Брандмауэр Windows", DefaultChecked = false, IsSeparatorAfter = true });

            _rightOptions.Add(new OptionItem { Id = "tweak_noaero", Label = "Отключить Aero / эффекты (для Eee PC)", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_nopagefile", Label = "Отключить файл подкачки (ОЗУ >= 4 ГБ)", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_ctrlshift", Label = "Переключение раскладки Ctrl+Shift", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_highperf", Label = "Схема питания - высокая производительность", DefaultChecked = true, IsSeparatorAfter = true });

            _rightOptions.Add(new OptionItem { Id = "tweak_nomeltdown", Label = "Отключить фиксы Meltdown и Spectre", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_ctxmenu", Label = "Добавить «CMD здесь» в контекстное меню", DefaultChecked = true });
            _rightOptions.Add(new OptionItem { Id = "tweak_noupdate", Label = "Отключить Центр обновлений (после патчей)", DefaultChecked = false });
            _rightOptions.Add(new OptionItem { Id = "tweak_temproot", Label = "Перенести Temp в корень раздела (C:\\Temp)", DefaultChecked = true });
        }

        private void InitializeUi()
        {
            this.Text = "Win7LiteLauncher 1.0 (flblauncher-style)";
            this.Size = new Size(760, 520);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(22, 92, 170);
            this.Font = new Font("Segoe UI", 9f, FontStyle.Regular);

            // Top bar matching flblauncher visual layout
            _infoBtn = CreateTopButton("i", 12, 10, 32, 30);
            _infoBtn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _infoBtn.Click += delegate { ShowInfoDialog(); };

            _modeBtn = CreateTopButton("✓ Живая система (Твикер)", 50, 10, 210, 30);
            _modeBtn.Click += delegate { ToggleMode(); };

            _partitionBtn = CreateTopButton("Выбор раздела (" + _targetDir + ")", 266, 10, 404, 30);
            _partitionBtn.Click += delegate { SelectTargetPartition(); };

            _refreshBtn = CreateTopButton("↻", 676, 10, 30, 30);
            _refreshBtn.Click += delegate { DetectEnvironmentAndWims(); };

            _closeBtn = CreateTopButton("✕", 712, 10, 30, 30);
            _closeBtn.BackColor = Color.FromArgb(215, 78, 56);
            _closeBtn.ForeColor = Color.White;
            _closeBtn.Click += delegate { this.Close(); };

            // Two side-by-side blue option panels
            _leftColPanel = CreateColumnPanel(12, 48, 360, 294);
            _rightColPanel = CreateColumnPanel(380, 48, 362, 294);

            PopulateOptionColumn(_leftColPanel, _leftOptions);
            PopulateOptionColumn(_rightColPanel, _rightOptions);

            // Action row: Start | Progress | Stop
            _startBtn = CreateActionButton("▶ Старт", 12, 350, 140, 32);
            _startBtn.Click += delegate { StartExecution(); };

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(158, 350);
            _progressBar.Size = new Size(438, 32);
            _progressBar.Style = ProgressBarStyle.Continuous;

            _stopBtn = CreateActionButton("■ Стоп", 602, 350, 140, 32);
            _stopBtn.Enabled = false;
            _stopBtn.Click += delegate { _cancelRequested = true; };

            // Status banner
            _bannerLabel = new Label();
            _bannerLabel.Location = new Point(12, 392);
            _bannerLabel.Size = new Size(730, 28);
            _bannerLabel.BackColor = Color.FromArgb(30, 118, 210);
            _bannerLabel.ForeColor = Color.White;
            _bannerLabel.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _bannerLabel.TextAlign = ContentAlignment.MiddleCenter;
            _bannerLabel.Text = "Готово к работе | Выберите опции и нажмите «Старт»";

            // WIM / Index / Edition row (like flblauncher bottom bar)
            _wimFileCombo = new ComboBox();
            _wimFileCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _wimFileCombo.Location = new Point(12, 428);
            _wimFileCombo.Size = new Size(210, 26);
            _wimFileCombo.SelectedIndexChanged += delegate { OnWimFileChanged(); };

            _indexCombo = new ComboBox();
            _indexCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _indexCombo.Location = new Point(228, 428);
            _indexCombo.Size = new Size(125, 26);
            _indexCombo.SelectedIndexChanged += delegate { OnIndexChanged(); };

            _editionCombo = new ComboBox();
            _editionCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _editionCombo.Location = new Point(359, 428);
            _editionCombo.Size = new Size(383, 26);

            _footerLabel = new Label();
            _footerLabel.Location = new Point(12, 458);
            _footerLabel.Size = new Size(730, 22);
            _footerLabel.BackColor = Color.FromArgb(20, 82, 152);
            _footerLabel.ForeColor = Color.FromArgb(210, 232, 255);
            _footerLabel.TextAlign = ContentAlignment.MiddleCenter;
            _footerLabel.Text = "Win7 Lite Builder & Legacy Store  |  Inspired by flblauncher  |  github.com/Seniireeshk0/Win7LegacyStore";

            this.Controls.Add(_infoBtn);
            this.Controls.Add(_modeBtn);
            this.Controls.Add(_partitionBtn);
            this.Controls.Add(_refreshBtn);
            this.Controls.Add(_closeBtn);
            this.Controls.Add(_leftColPanel);
            this.Controls.Add(_rightColPanel);
            this.Controls.Add(_startBtn);
            this.Controls.Add(_progressBar);
            this.Controls.Add(_stopBtn);
            this.Controls.Add(_bannerLabel);
            this.Controls.Add(_wimFileCombo);
            this.Controls.Add(_indexCombo);
            this.Controls.Add(_editionCombo);
            this.Controls.Add(_footerLabel);
        }

        private Button CreateTopButton(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.BackColor = Color.FromArgb(245, 248, 252);
            b.ForeColor = Color.FromArgb(22, 45, 78);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(145, 190, 238);
            b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            return b;
        }

        private Button CreateActionButton(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.BackColor = Color.FromArgb(236, 243, 252);
            b.ForeColor = Color.FromArgb(18, 42, 74);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(155, 198, 242);
            b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            return b;
        }

        private Panel CreateColumnPanel(int x, int y, int w, int h)
        {
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);
            p.BackColor = Color.FromArgb(39, 128, 219);
            p.BorderStyle = BorderStyle.FixedSingle;
            p.AutoScroll = false;
            return p;
        }

        private void PopulateOptionColumn(Panel panel, List<OptionItem> items)
        {
            int y = 6;
            foreach (OptionItem item in items)
            {
                CheckBox cb = new CheckBox();
                cb.Text = item.Label;
                cb.Checked = item.DefaultChecked;
                cb.Location = new Point(8, y);
                cb.Size = new Size(panel.Width - 18, 21);
                cb.ForeColor = Color.White;
                cb.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                cb.BackColor = Color.FromArgb(32, 114, 200);
                cb.Tag = item;
                item.Control = cb;
                panel.Controls.Add(cb);
                y += 22;

                if (item.IsSeparatorAfter)
                {
                    Panel sep = new Panel();
                    sep.Location = new Point(6, y + 3);
                    sep.Size = new Size(panel.Width - 14, 2);
                    sep.BackColor = Color.FromArgb(115, 175, 235);
                    panel.Controls.Add(sep);
                    y += 10;
                }
            }
        }

        private void ToggleMode()
        {
            _winPeMode = !_winPeMode;
            _modeBtn.Text = _winPeMode ? "⚙ WinPE Установка" : "✓ Живая система (Твикер)";
            UpdateBanner(string.Format("Режим: {0} | Целевой раздел: {1}",
                _winPeMode ? "Установка образа Windows 7" : "Твикер и установка софта в текущую ОС",
                _targetDir));
        }

        private void SelectTargetPartition()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Выберите целевой раздел / папку для установки Windows 7 или твиков (например, C:\\):";
                fbd.SelectedPath = _targetDir;
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    _targetDir = fbd.SelectedPath;
                    _partitionBtn.Text = "Выбор раздела (" + _targetDir + ")";
                    UpdateBanner("Выбран раздел: " + _targetDir);
                }
            }
        }

        private void DetectEnvironmentAndWims()
        {
            _wimFileCombo.Items.Clear();
            _indexCombo.Items.Clear();
            _editionCombo.Items.Clear();
            _wimImages.Clear();

            string arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            bool isWinPe = File.Exists("X:\\Windows\\System32\\wpeinit.exe") || Directory.Exists("X:\\sources");
            if (isWinPe && !_winPeMode)
            {
                _winPeMode = true;
                _modeBtn.Text = "⚙ WinPE Установка";
            }

            List<string> foundWims = new List<string>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string p1 = Path.Combine(d.RootDirectory.FullName, "sources\\install.wim");
                    string p2 = Path.Combine(d.RootDirectory.FullName, "sources\\install.esd");
                    if (File.Exists(p1)) foundWims.Add(p1);
                    if (File.Exists(p2)) foundWims.Add(p2);
                }
                catch { }
            }

            string localWim = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "install.wim");
            string localEsd = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "install.esd");
            if (File.Exists(localWim)) foundWims.Add(localWim);
            if (File.Exists(localEsd)) foundWims.Add(localEsd);

            foreach (string w in foundWims)
            {
                _wimFileCombo.Items.Add(w);
            }

            if (_wimFileCombo.Items.Count > 0)
            {
                _wimFileCombo.SelectedIndex = 0;
            }
            else
            {
                _wimFileCombo.Items.Add("(образ install.wim / esd не найден)");
                _wimFileCombo.SelectedIndex = 0;
                _indexCombo.Items.Add("Index : 1");
                _indexCombo.SelectedIndex = 0;
                _editionCombo.Items.Add(string.Format("Текущая ОС: Windows {0}.{1} ({2})", Environment.OSVersion.Version.Major, Environment.OSVersion.Version.Minor, arch));
                _editionCombo.SelectedIndex = 0;
            }

            UpdateBanner(string.Format("Windows {0}.{1} | {2} | Админ: {3} | Режим: {4}",
                Environment.OSVersion.Version.Major,
                Environment.OSVersion.Version.Minor,
                arch,
                IsAdministrator() ? "Да" : "Нет",
                _winPeMode ? "WinPE" : "Живая ОС"));
        }

        private void OnWimFileChanged()
        {
            string sel = _wimFileCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(sel) || !File.Exists(sel))
            {
                _selectedWimPath = "";
                return;
            }

            _selectedWimPath = sel;
            _indexCombo.Items.Clear();
            _editionCombo.Items.Clear();
            _wimImages.Clear();

            string output = RunProcessCapture("dism.exe", string.Format("/Get-WimInfo /WimFile:\"{0}\"", sel));
            if (!string.IsNullOrEmpty(output))
            {
                MatchCollection matches = Regex.Matches(output, @"(?:Index|Индекс)\s*:\s*(\d+)\s*[\r\n]+(?:Name|Имя)\s*:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
                foreach (Match m in matches)
                {
                    int idx = 1;
                    int.TryParse(m.Groups[1].Value, out idx);
                    WimImageInfo info = new WimImageInfo();
                    info.Index = idx;
                    info.Name = m.Groups[2].Value.Trim();
                    _wimImages.Add(info);
                    _indexCombo.Items.Add(info);
                    _editionCombo.Items.Add(info.Name);
                }
            }

            if (_indexCombo.Items.Count == 0)
            {
                WimImageInfo def = new WimImageInfo { Index = 1, Name = Path.GetFileName(sel) };
                _wimImages.Add(def);
                _indexCombo.Items.Add(def);
                _editionCombo.Items.Add(def.Name);
            }
            _indexCombo.SelectedIndex = 0;
            _editionCombo.SelectedIndex = 0;
        }

        private void OnIndexChanged()
        {
            int idx = _indexCombo.SelectedIndex;
            if (idx >= 0 && idx < _editionCombo.Items.Count)
                _editionCombo.SelectedIndex = idx;
        }

        private void UpdateBanner(string text)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { UpdateBanner(text); }));
                return;
            }
            _bannerLabel.Text = text;
        }

        private void SetProgress(int pct)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { SetProgress(pct); }));
                return;
            }
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            _progressBar.Value = pct;
        }

        private void StartExecution()
        {
            if (_isRunning) return;

            if (!IsAdministrator())
            {
                DialogResult dr = MessageBox.Show(
                    "Для применения твиков служб, реестра и DISM требуются права администратора.\nПродолжить в режиме журнала/теста без ошибок прав?",
                    "Права администратора",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (dr != DialogResult.Yes) return;
            }

            List<string> selectedIds = new List<string>();
            foreach (OptionItem item in _leftOptions)
                if (item.Control != null && item.Control.Checked) selectedIds.Add(item.Id);
            foreach (OptionItem item in _rightOptions)
                if (item.Control != null && item.Control.Checked) selectedIds.Add(item.Id);

            int wimIndex = 1;
            WimImageInfo selectedImg = _indexCombo.SelectedItem as WimImageInfo;
            if (selectedImg != null) wimIndex = selectedImg.Index;

            _isRunning = true;
            _cancelRequested = false;
            _startBtn.Enabled = false;
            _stopBtn.Enabled = true;
            SetProgress(0);

            ThreadPool.QueueUserWorkItem(delegate
            {
                StringBuilder log = new StringBuilder();
                log.AppendLine(string.Format("=== Win7LiteLauncher {0} ===", DateTime.Now));
                try
                {
                    if (_winPeMode)
                    {
                        RunWinPeInstall(selectedIds, wimIndex, log);
                    }
                    else
                    {
                        RunLiveTweaksAndApps(selectedIds, log);
                    }

                    string logPath = Path.Combine(Path.GetTempPath(), "Win7LiteLauncher.log");
                    File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);

                    this.BeginInvoke(new Action(delegate
                    {
                        SetProgress(_cancelRequested ? 0 : 100);
                        UpdateBanner(_cancelRequested ? "Операция остановлена пользователем." : "Готово! Все выбранные операции выполнены.");
                        MessageBox.Show(
                            string.Format("Выполнение завершено.\nЛог сохранён: {0}", logPath),
                            "Win7LiteLauncher",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }));
                }
                catch (Exception ex)
                {
                    this.BeginInvoke(new Action(delegate
                    {
                        UpdateBanner("Ошибка: " + ex.Message);
                        MessageBox.Show("Произошла ошибка:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }));
                }
                finally
                {
                    this.BeginInvoke(new Action(delegate
                    {
                        _isRunning = false;
                        _startBtn.Enabled = true;
                        _stopBtn.Enabled = false;
                    }));
                }
            });
        }

        private void RunWinPeInstall(List<string> selectedIds, int wimIndex, StringBuilder log)
        {
            if (string.IsNullOrEmpty(_selectedWimPath) || !File.Exists(_selectedWimPath))
            {
                throw new InvalidOperationException("В режиме WinPE не найден файл install.wim / install.esd.");
            }

            UpdateBanner(string.Format("Применение образа Index:{0} в {1}...", wimIndex, _targetDir));
            log.AppendLine(string.Format("DISM Apply-Image: {0} -> {1} (Index {2})", _selectedWimPath, _targetDir, wimIndex));
            SetProgress(15);

            string applyArgs = string.Format("/Apply-Image /ImageFile:\"{0}\" /Index:{1} /ApplyDir:\"{2}\"", _selectedWimPath, wimIndex, _targetDir.TrimEnd('\\') + "\\");
            string dismOut = RunProcessCapture("dism.exe", applyArgs);
            log.AppendLine(dismOut);

            if (_cancelRequested) return;
            SetProgress(70);

            string targetWin = Path.Combine(_targetDir, "Windows");
            UpdateBanner("Настройка загрузчика (bcdboot)...");
            string bcdOut = RunProcessCapture("bcdboot.exe", string.Format("\"{0}\"", targetWin));
            log.AppendLine(bcdOut);

            SetProgress(85);
            UpdateBanner("Копирование скриптов первого запуска и Win7 Legacy Store...");
            string scriptsDir = Path.Combine(targetWin, "Setup\\Scripts");
            Directory.CreateDirectory(scriptsDir);

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string storeSrc = Path.Combine(baseDir, "Win7LegacyStore.exe");
            if (File.Exists(storeSrc)) File.Copy(storeSrc, Path.Combine(scriptsDir, "Win7LegacyStore.exe"), true);
            string catSrc = Path.Combine(baseDir, "catalog.json");
            if (File.Exists(catSrc)) File.Copy(catSrc, Path.Combine(scriptsDir, "catalog.json"), true);

            StringBuilder choices = new StringBuilder();
            foreach (string id in selectedIds) choices.AppendLine(id);
            File.WriteAllText(Path.Combine(scriptsDir, "selected_options.txt"), choices.ToString(), Encoding.UTF8);
            log.AppendLine("Staged selected_options.txt in Setup\\Scripts");
        }

        private void RunLiveTweaksAndApps(List<string> selectedIds, StringBuilder log)
        {
            int step = 0;
            int total = Math.Max(1, selectedIds.Count);
            bool isAdmin = IsAdministrator();

            foreach (string id in selectedIds)
            {
                if (_cancelRequested) break;
                step++;
                int pct = (step * 100) / total;
                SetProgress(pct);
                UpdateBanner(string.Format("Применение [{0}/{1}]: {2}...", step, total, id));
                log.AppendLine("Applying: " + id);

                if (id == "tweak_tls12" && isAdmin)
                {
                    SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols\TLS 1.2\Client", "DisabledByDefault", 0);
                    SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols\TLS 1.2\Client", "Enabled", 1);
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\WinHttp", "DefaultSecureProtocols", 0xA00);
                }
                else if (id == "tweak_services" && isAdmin)
                {
                    RunProcessCapture("sc.exe", "config WSearch start= disabled");
                    RunProcessCapture("sc.exe", "stop WSearch");
                    RunProcessCapture("sc.exe", "config SysMain start= disabled");
                    RunProcessCapture("sc.exe", "stop SysMain");
                    SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\WMI\Autologger\ReadyBoot", "Start", 0);
                }
                else if (id == "tweak_hibernate" && isAdmin)
                {
                    RunProcessCapture("powercfg.exe", "-h off");
                }
                else if (id == "tweak_telemetry" && isAdmin)
                {
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0);
                    RunProcessCapture("sc.exe", "config DiagTrack start= disabled");
                }
                else if (id == "tweak_hidden")
                {
                    SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1);
                    SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0);
                }
                else if (id == "tweak_uac" && isAdmin)
                {
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", 0);
                }
                else if (id == "tweak_nodriverauto" && isAdmin)
                {
                    SetRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 0);
                }
                else if (id == "tweak_nofirewall" && isAdmin)
                {
                    RunProcessCapture("netsh.exe", "advfirewall set allprofiles state off");
                }
                else if (id == "tweak_noaero")
                {
                    SetRegDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 2);
                    if (isAdmin) RunProcessCapture("sc.exe", "config UxSms start= disabled");
                }
                else if (id == "tweak_nopagefile" && isAdmin)
                {
                    SetRegMultiString(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles", new string[0]);
                }
                else if (id == "tweak_ctrlshift")
                {
                    SetRegString(Registry.CurrentUser, @"Keyboard Layout\Toggle", "Hotkey", "2");
                }
                else if (id == "tweak_highperf" && isAdmin)
                {
                    RunProcessCapture("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                }
                else if (id == "tweak_nomeltdown" && isAdmin)
                {
                    SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverride", 3);
                    SetRegDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverrideMask", 3);
                }
                else if (id == "tweak_ctxmenu" && isAdmin)
                {
                    SetRegString(Registry.ClassesRoot, @"Directory\Background\shell\cmd_lite", "", "Открыть командную строку здесь");
                    SetRegString(Registry.ClassesRoot, @"Directory\Background\shell\cmd_lite\command", "", "cmd.exe /s /k pushd \"%V\"");
                }
                else if (id == "tweak_noupdate" && isAdmin)
                {
                    RunProcessCapture("sc.exe", "config wuauserv start= disabled");
                    RunProcessCapture("sc.exe", "stop wuauserv");
                }
                else if (id == "tweak_temproot" && isAdmin)
                {
                    string tmp = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Temp");
                    if (!Directory.Exists(tmp)) Directory.CreateDirectory(tmp);
                    Environment.SetEnvironmentVariable("TEMP", tmp, EnvironmentVariableTarget.Machine);
                    Environment.SetEnvironmentVariable("TMP", tmp, EnvironmentVariableTarget.Machine);
                }
                else if (id == "tweak_firstlogon" && isAdmin)
                {
                    SetRegDword(Registry.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", 20);
                    RunProcessCapture("fsutil.exe", "behavior set disablelastaccess 1");
                }
                else if (id == "app_store")
                {
                    string localStore = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Win7LegacyStore.exe");
                    if (File.Exists(localStore))
                    {
                        Process.Start(localStore);
                        log.AppendLine("Launched local Win7LegacyStore.exe");
                    }
                    else
                    {
                        Process.Start("https://github.com/Seniireeshk0/Win7LegacyStore/releases/latest");
                        log.AppendLine("Opened GitHub releases for Win7LegacyStore");
                    }
                }
                else if (id == "app_reit")
                {
                    LaunchBundledOrOpenUrl("Reit", "https://reitbyree.pages.dev/uk", log);
                }
                else if (id == "app_supermium")
                {
                    LaunchBundledOrOpenUrl("supermium", "https://github.com/win32ss/supermium/releases/latest", log);
                }
                else if (id == "app_sdio")
                {
                    LaunchBundledOrOpenUrl("SDIO", "https://www.glenn.delahoy.com/snappy-driver-installer-origin/", log);
                }
                else if (id == "app_vxkex")
                {
                    LaunchBundledOrOpenUrl("VxKex", "https://github.com/YuZhouRen86/VxKex-NEXT/releases/latest", log);
                }

                Thread.Sleep(60);
            }
        }

        private static void LaunchBundledOrOpenUrl(string nameFragment, string fallbackUrl, StringBuilder log)
        {
            string appsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Apps");
            if (Directory.Exists(appsDir))
            {
                string[] files = Directory.GetFiles(appsDir, "*.exe", SearchOption.AllDirectories);
                foreach (string f in files)
                {
                    if (Path.GetFileName(f).IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Process.Start(f);
                        log.AppendLine("Launched bundled app: " + f);
                        return;
                    }
                }
            }
            Process.Start(fallbackUrl);
            log.AppendLine("Opened download URL: " + fallbackUrl);
        }

        private static void SetRegDword(RegistryKey root, string subKey, string name, int value)
        {
            try
            {
                using (RegistryKey key = root.CreateSubKey(subKey))
                {
                    if (key != null) key.SetValue(name, value, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static void SetRegString(RegistryKey root, string subKey, string name, string value)
        {
            try
            {
                using (RegistryKey key = root.CreateSubKey(subKey))
                {
                    if (key != null) key.SetValue(name, value, RegistryValueKind.String);
                }
            }
            catch { }
        }

        private static void SetRegMultiString(RegistryKey root, string subKey, string name, string[] value)
        {
            try
            {
                using (RegistryKey key = root.CreateSubKey(subKey))
                {
                    if (key != null) key.SetValue(name, value, RegistryValueKind.MultiString);
                }
            }
            catch { }
        }

        private static string RunProcessCapture(string fileName, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = args;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return stdout + stderr;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private static bool IsAdministrator()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private void ShowInfoDialog()
        {
            MessageBox.Show(
                "Win7LiteLauncher 1.0\n\n" +
                "Лёгкий установщик и твикер Windows 7 SP1 (x86 / x64)\n" +
                "для старых ПК (ASUS Eee PC, ASUS X55A и аналогов).\n\n" +
                "• Интерфейс вдохновлён flblauncher\n" +
                "• Поддержка режима WinPE (DISM + bcdboot) и живой ОС\n" +
                "• Интеграция Win7 Legacy Store, Supermium, Reit Lite, SDIO и VxKex-NEXT\n\n" +
                "GitHub: https://github.com/Seniireeshk0/Win7LegacyStore",
                "О программе",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch { }

            if (args != null && args.Length > 0 && args[0] == "--self-test")
            {
                using (LauncherForm form = new LauncherForm())
                {
                    if (form.TotalOptionsCount < 18)
                    {
                        Console.Error.WriteLine("SELF-TEST FAIL: unexpected options count " + form.TotalOptionsCount);
                        return 2;
                    }
                    Console.WriteLine(string.Format("SELF-TEST OK: Win7LiteLauncher initialized with {0} options", form.TotalOptionsCount));
                    return 0;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
            return 0;
        }
    }
}
