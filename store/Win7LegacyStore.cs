using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Win7LegacyStore
{
    public class StoreCatalog
    {
        public int schemaVersion { get; set; }
        public string updatedAt { get; set; }
        public string storeName { get; set; }
        public List<AppEntry> apps { get; set; }
    }

    public class AppEntry
    {
        public string id { get; set; }
        public string name { get; set; }
        public string category { get; set; }
        public string arch { get; set; }
        public string summary { get; set; }
        public string description { get; set; }
        public string homepage { get; set; }
        public string githubRepo { get; set; }
        public string assetFilterX86 { get; set; }
        public string assetFilterX64 { get; set; }
        public string directUrl { get; set; }
        public string notes { get; set; }
        public bool preinstalled { get; set; }
    }

    public class GitHubAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public long size { get; set; }
    }

    public class GitHubRelease
    {
        public string tag_name { get; set; }
        public string html_url { get; set; }
        public List<GitHubAsset> assets { get; set; }
    }

    public class MainForm : Form
    {
        private const string REMOTE_CATALOG_URL = "https://raw.githubusercontent.com/Seniireeshk0/Win7LegacyStore/main/store/catalog.json";
        private readonly string _osArch;
        private readonly string _localCatalogPath;

        private List<AppEntry> _allApps = new List<AppEntry>();
        private AppEntry _selectedApp = null;
        private bool _isDownloading = false;

        private Panel _headerPanel;
        private Label _titleLabel;
        private Label _archBadge;
        private Button _refreshBtn;
        private TextBox _searchBox;
        private ListBox _categoryList;
        private ListView _appListView;
        private Panel _detailsPanel;
        private Label _detailName;
        private Label _detailMeta;
        private TextBox _detailDesc;
        private Label _detailNotes;
        private Button _installBtn;
        private Button _homepageBtn;
        private ProgressBar _progressBar;
        private Label _statusLabel;

        public MainForm()
        {
            _osArch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            _localCatalogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.json");

            InitializeUi();
            LoadCatalogAsync(true);
        }

        private void InitializeUi()
        {
            this.Text = "Win7 Legacy Store — Магазин бэкпорт-приложений для Windows 7";
            this.Size = new Size(1020, 640);
            this.MinimumSize = new Size(860, 520);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(240, 244, 249);
            this.Font = new Font("Segoe UI", 9f, FontStyle.Regular);

            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = 56;
            _headerPanel.BackColor = Color.FromArgb(30, 98, 176);

            _titleLabel = new Label();
            _titleLabel.Text = "Win7 Legacy Store";
            _titleLabel.ForeColor = Color.White;
            _titleLabel.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            _titleLabel.AutoSize = true;
            _titleLabel.Location = new Point(16, 13);

            _archBadge = new Label();
            _archBadge.Text = string.Format("ОС: Windows {0}  |  Архитектура: {1}", Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor, _osArch);
            _archBadge.ForeColor = Color.FromArgb(215, 234, 255);
            _archBadge.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            _archBadge.AutoSize = true;
            _archBadge.Location = new Point(225, 21);

            _searchBox = new TextBox();
            _searchBox.Width = 220;
            _searchBox.Location = new Point(620, 17);
            _searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _searchBox.TextChanged += delegate { ApplyFilter(); };

            Label searchLbl = new Label();
            searchLbl.Text = "Поиск:";
            searchLbl.ForeColor = Color.White;
            searchLbl.AutoSize = true;
            searchLbl.Location = new Point(570, 20);
            searchLbl.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _refreshBtn = new Button();
            _refreshBtn.Text = "Обновить каталог";
            _refreshBtn.Size = new Size(135, 30);
            _refreshBtn.Location = new Point(855, 13);
            _refreshBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _refreshBtn.BackColor = Color.FromArgb(43, 124, 211);
            _refreshBtn.ForeColor = Color.White;
            _refreshBtn.FlatStyle = FlatStyle.Flat;
            _refreshBtn.FlatAppearance.BorderColor = Color.FromArgb(145, 195, 245);
            _refreshBtn.Click += delegate { LoadCatalogAsync(true); };

            _headerPanel.Controls.Add(_titleLabel);
            _headerPanel.Controls.Add(_archBadge);
            _headerPanel.Controls.Add(searchLbl);
            _headerPanel.Controls.Add(_searchBox);
            _headerPanel.Controls.Add(_refreshBtn);

            Panel bottomPanel = new Panel();
            bottomPanel.Dock = DockStyle.Bottom;
            bottomPanel.Height = 38;
            bottomPanel.BackColor = Color.FromArgb(225, 233, 243);

            _statusLabel = new Label();
            _statusLabel.Text = "Готово.";
            _statusLabel.Location = new Point(14, 11);
            _statusLabel.Size = new Size(640, 20);
            _statusLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(670, 9);
            _progressBar.Size = new Size(320, 20);
            _progressBar.Anchor = AnchorStyles.Right | AnchorStyles.Top;

            bottomPanel.Controls.Add(_statusLabel);
            bottomPanel.Controls.Add(_progressBar);

            Panel leftPanel = new Panel();
            leftPanel.Dock = DockStyle.Left;
            leftPanel.Width = 195;
            leftPanel.Padding = new Padding(8);
            leftPanel.BackColor = Color.FromArgb(230, 237, 246);

            Label catLbl = new Label();
            catLbl.Text = "Категории";
            catLbl.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            catLbl.ForeColor = Color.FromArgb(30, 70, 125);
            catLbl.Dock = DockStyle.Top;
            catLbl.Height = 24;

            _categoryList = new ListBox();
            _categoryList.Dock = DockStyle.Fill;
            _categoryList.BorderStyle = BorderStyle.FixedSingle;
            _categoryList.IntegralHeight = false;
            _categoryList.ItemHeight = 22;
            _categoryList.SelectedIndexChanged += delegate { ApplyFilter(); };

            leftPanel.Controls.Add(_categoryList);
            leftPanel.Controls.Add(catLbl);

            _detailsPanel = new Panel();
            _detailsPanel.Dock = DockStyle.Right;
            _detailsPanel.Width = 285;
            _detailsPanel.Padding = new Padding(12);
            _detailsPanel.BackColor = Color.White;

            _detailName = new Label();
            _detailName.Text = "Выберите приложение";
            _detailName.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            _detailName.ForeColor = Color.FromArgb(25, 80, 150);
            _detailName.Location = new Point(12, 12);
            _detailName.Size = new Size(260, 48);

            _detailMeta = new Label();
            _detailMeta.Text = "";
            _detailMeta.ForeColor = Color.FromArgb(90, 105, 125);
            _detailMeta.Location = new Point(12, 62);
            _detailMeta.Size = new Size(260, 40);

            _detailDesc = new TextBox();
            _detailDesc.Multiline = true;
            _detailDesc.ReadOnly = true;
            _detailDesc.ScrollBars = ScrollBars.Vertical;
            _detailDesc.BorderStyle = BorderStyle.FixedSingle;
            _detailDesc.BackColor = Color.FromArgb(248, 250, 253);
            _detailDesc.Location = new Point(12, 108);
            _detailDesc.Size = new Size(260, 220);
            _detailDesc.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            _detailNotes = new Label();
            _detailNotes.Text = "";
            _detailNotes.ForeColor = Color.FromArgb(140, 80, 20);
            _detailNotes.Location = new Point(12, 338);
            _detailNotes.Size = new Size(260, 95);
            _detailNotes.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            _installBtn = new Button();
            _installBtn.Text = "Скачать и установить";
            _installBtn.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _installBtn.BackColor = Color.FromArgb(30, 98, 176);
            _installBtn.ForeColor = Color.White;
            _installBtn.FlatStyle = FlatStyle.Flat;
            _installBtn.Size = new Size(260, 38);
            _installBtn.Location = new Point(12, 442);
            _installBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _installBtn.Enabled = false;
            _installBtn.Click += delegate { InstallSelectedApp(); };

            _homepageBtn = new Button();
            _homepageBtn.Text = "Открыть страницу / GitHub";
            _homepageBtn.Size = new Size(260, 32);
            _homepageBtn.Location = new Point(12, 488);
            _homepageBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _homepageBtn.Enabled = false;
            _homepageBtn.Click += delegate { OpenSelectedHomepage(); };

            _detailsPanel.Controls.Add(_detailName);
            _detailsPanel.Controls.Add(_detailMeta);
            _detailsPanel.Controls.Add(_detailDesc);
            _detailsPanel.Controls.Add(_detailNotes);
            _detailsPanel.Controls.Add(_installBtn);
            _detailsPanel.Controls.Add(_homepageBtn);

            Panel centerPanel = new Panel();
            centerPanel.Dock = DockStyle.Fill;
            centerPanel.Padding = new Padding(8);

            _appListView = new ListView();
            _appListView.Dock = DockStyle.Fill;
            _appListView.View = View.Details;
            _appListView.FullRowSelect = true;
            _appListView.GridLines = true;
            _appListView.MultiSelect = false;
            _appListView.HideSelection = false;
            _appListView.Columns.Add("Название", 165);
            _appListView.Columns.Add("Категория", 130);
            _appListView.Columns.Add("Арх.", 65);
            _appListView.Columns.Add("Описание", 260);
            _appListView.SelectedIndexChanged += delegate { OnSelectionChanged(); };
            _appListView.DoubleClick += delegate { InstallSelectedApp(); };

            centerPanel.Controls.Add(_appListView);

            this.Controls.Add(centerPanel);
            this.Controls.Add(_detailsPanel);
            this.Controls.Add(leftPanel);
            this.Controls.Add(bottomPanel);
            this.Controls.Add(_headerPanel);
        }

        private void SetStatus(string text, int progress)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { SetStatus(text, progress); }));
                return;
            }
            _statusLabel.Text = text;
            if (progress < 0) progress = 0;
            if (progress > 100) progress = 100;
            _progressBar.Value = progress;
        }

        private void LoadCatalogAsync(bool tryRemote)
        {
            SetStatus("Загрузка каталога...", 10);
            _refreshBtn.Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                StoreCatalog catalog = null;
                string source = "";

                if (tryRemote)
                {
                    try
                    {
                        using (WebClient wc = CreateWebClient())
                        {
                            string json = wc.DownloadString(REMOTE_CATALOG_URL);
                            catalog = ParseCatalogJson(json);
                            if (catalog != null && catalog.apps != null && catalog.apps.Count > 0)
                            {
                                source = "GitHub (онлайн)";
                                try
                                {
                                    File.WriteAllText(_localCatalogPath, json, Encoding.UTF8);
                                }
                                catch { }
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                if (catalog == null && File.Exists(_localCatalogPath))
                {
                    try
                    {
                        string localJson = File.ReadAllText(_localCatalogPath, Encoding.UTF8);
                        catalog = ParseCatalogJson(localJson);
                        source = "локальный catalog.json";
                    }
                    catch { }
                }

                if (catalog == null || catalog.apps == null || catalog.apps.Count == 0)
                {
                    catalog = CreateEmbeddedFallbackCatalog();
                    source = "встроенный резервный каталог";
                }

                this.BeginInvoke(new Action(delegate
                {
                    _allApps = catalog.apps;
                    PopulateCategories();
                    ApplyFilter();
                    _refreshBtn.Enabled = true;
                    SetStatus(string.Format("Загружено приложений: {0} (источник: {1})", _allApps.Count, source), 100);
                }));
            });
        }

        private void PopulateCategories()
        {
            string prev = _categoryList.SelectedItem as string;
            _categoryList.Items.Clear();
            _categoryList.Items.Add("Все категории");

            List<string> cats = new List<string>();
            foreach (AppEntry app in _allApps)
            {
                if (!string.IsNullOrEmpty(app.category) && !cats.Contains(app.category))
                {
                    cats.Add(app.category);
                }
            }
            cats.Sort(StringComparer.CurrentCultureIgnoreCase);
            foreach (string c in cats)
            {
                _categoryList.Items.Add(c);
            }

            if (prev != null && _categoryList.Items.Contains(prev))
                _categoryList.SelectedItem = prev;
            else
                _categoryList.SelectedIndex = 0;
        }

        private void ApplyFilter()
        {
            string selectedCat = _categoryList.SelectedItem as string;
            if (string.IsNullOrEmpty(selectedCat)) selectedCat = "Все категории";
            string query = (_searchBox.Text ?? "").Trim().ToLowerInvariant();

            _appListView.BeginUpdate();
            _appListView.Items.Clear();

            foreach (AppEntry app in _allApps)
            {
                if (selectedCat != "Все категории" && !string.Equals(app.category, selectedCat, StringComparison.CurrentCultureIgnoreCase))
                    continue;

                if (query.Length > 0)
                {
                    string haystack = string.Format("{0} {1} {2} {3}", app.name ?? "", app.category ?? "", app.summary ?? "", app.description ?? "").ToLowerInvariant();
                    if (!haystack.Contains(query))
                        continue;
                }

                ListViewItem item = new ListViewItem(app.name ?? app.id);
                item.SubItems.Add(app.category ?? "");
                item.SubItems.Add(app.arch ?? "x86/x64");
                item.SubItems.Add(app.summary ?? "");
                item.Tag = app;
                if (app.preinstalled)
                {
                    item.ForeColor = Color.FromArgb(16, 92, 160);
                }
                _appListView.Items.Add(item);
            }

            _appListView.EndUpdate();
            OnSelectionChanged();
        }

        private void OnSelectionChanged()
        {
            if (_appListView.SelectedItems.Count == 0)
            {
                _selectedApp = null;
                _detailName.Text = "Выберите приложение";
                _detailMeta.Text = "";
                _detailDesc.Text = "";
                _detailNotes.Text = "";
                _installBtn.Enabled = false;
                _homepageBtn.Enabled = false;
                return;
            }

            AppEntry app = _appListView.SelectedItems[0].Tag as AppEntry;
            _selectedApp = app;
            _detailName.Text = app.name ?? app.id;
            _detailMeta.Text = string.Format("Категория: {0}\r\nАрхитектура: {1}{2}",
                app.category ?? "-",
                app.arch ?? "x86/x64",
                app.preinstalled ? "  |  Рекомендуемое" : "");
            _detailDesc.Text = app.description ?? app.summary ?? "";
            _detailNotes.Text = string.IsNullOrEmpty(app.notes) ? "" : ("Примечание: " + app.notes);
            _installBtn.Enabled = !_isDownloading;
            _homepageBtn.Enabled = !string.IsNullOrEmpty(app.homepage) || !string.IsNullOrEmpty(app.directUrl);
        }

        private void OpenSelectedHomepage()
        {
            if (_selectedApp == null) return;
            string url = !string.IsNullOrEmpty(_selectedApp.homepage) ? _selectedApp.homepage : _selectedApp.directUrl;
            OpenUrl(url);
        }

        private void InstallSelectedApp()
        {
            if (_selectedApp == null || _isDownloading) return;
            AppEntry app = _selectedApp;

            if (string.Equals(_osArch, "x86", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(app.arch, "x64", StringComparison.OrdinalIgnoreCase))
            {
                DialogResult warn = MessageBox.Show(
                    string.Format("{0} требует 64-битную Windows (x64), а у вас запущена 32-битная (x86).\nОткрыть страницу проекта всё равно?", app.name),
                    "Несовместимая архитектура",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (warn == DialogResult.Yes)
                    OpenUrl(!string.IsNullOrEmpty(app.homepage) ? app.homepage : app.directUrl);
                return;
            }

            _isDownloading = true;
            _installBtn.Enabled = false;
            SetStatus(string.Format("Поиск релиза для {0}...", app.name), 5);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    GitHubAsset asset = null;
                    string fallbackUrl = !string.IsNullOrEmpty(app.directUrl) ? app.directUrl : app.homepage;

                    if (!string.IsNullOrEmpty(app.githubRepo))
                    {
                        GitHubRelease release = FetchLatestRelease(app.githubRepo);
                        if (release != null)
                        {
                            if (!string.IsNullOrEmpty(release.html_url))
                                fallbackUrl = release.html_url;
                            asset = SelectBestAsset(release.assets, app);
                        }
                    }

                    if (asset == null || string.IsNullOrEmpty(asset.browser_download_url))
                    {
                        this.BeginInvoke(new Action(delegate
                        {
                            SetStatus(string.Format("Открываем страницу загрузки {0}...", app.name), 100);
                            OpenUrl(fallbackUrl);
                            MessageBox.Show(
                                string.Format("Автоматический бинарный релиз для «{0}» не найден.\nОткрыта страница загрузки в браузере:\n{1}", app.name, fallbackUrl),
                                "Переход на страницу загрузки",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        }));
                        return;
                    }

                    string tempDir = Path.Combine(Path.GetTempPath(), "Win7LegacyStore");
                    Directory.CreateDirectory(tempDir);
                    string targetFile = Path.Combine(tempDir, SanitizeFileName(asset.name));

                    SetStatus(string.Format("Скачивание {0} ({1})...", app.name, asset.name), 15);
                    DownloadFileWithProgress(asset.browser_download_url, targetFile, app.name);

                    string ext = Path.GetExtension(targetFile).ToLowerInvariant();
                    if (ext == ".zip")
                    {
                        string extractDir = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Win7LegacyApps",
                            SanitizeFileName(app.id));
                        if (!Directory.Exists(extractDir))
                            Directory.CreateDirectory(extractDir);

                        SetStatus(string.Format("Распаковка {0}...", app.name), 95);
                        ExtractZipCompat(targetFile, extractDir);

                        this.BeginInvoke(new Action(delegate
                        {
                            SetStatus(string.Format("{0} распакован в {1}", app.name, extractDir), 100);
                            Process.Start("explorer.exe", "\"" + extractDir + "\"");
                        }));
                    }
                    else
                    {
                        this.BeginInvoke(new Action(delegate
                        {
                            SetStatus(string.Format("Запуск установщика {0}...", asset.name), 100);
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = targetFile;
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                        }));
                    }
                }
                catch (Exception ex)
                {
                    this.BeginInvoke(new Action(delegate
                    {
                        SetStatus("Ошибка загрузки: " + ex.Message, 0);
                        MessageBox.Show(
                            string.Format("Не удалось загрузить «{0}»:\n{1}\n\nПопробуйте открыть страницу проекта вручную.", app.name, ex.Message),
                            "Ошибка",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }));
                }
                finally
                {
                    this.BeginInvoke(new Action(delegate
                    {
                        _isDownloading = false;
                        OnSelectionChanged();
                    }));
                }
            });
        }

        private GitHubRelease FetchLatestRelease(string repo)
        {
            string url = string.Format("https://api.github.com/repos/{0}/releases/latest", repo.Trim('/'));
            using (WebClient wc = CreateWebClient())
            {
                string json = wc.DownloadString(url);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                return serializer.Deserialize<GitHubRelease>(json);
            }
        }

        private GitHubAsset SelectBestAsset(List<GitHubAsset> assets, AppEntry app)
        {
            if (assets == null || assets.Count == 0) return null;

            string pattern = (_osArch == "x64") ? app.assetFilterX64 : app.assetFilterX86;
            List<GitHubAsset> candidates = new List<GitHubAsset>();

            foreach (GitHubAsset a in assets)
            {
                if (a == null || string.IsNullOrEmpty(a.name)) continue;
                string lower = a.name.ToLowerInvariant();
                if (lower.EndsWith(".exe") || lower.EndsWith(".msi") || lower.EndsWith(".zip"))
                {
                    if (lower.Contains("linux") || lower.Contains("darwin") || lower.Contains("macos") || lower.Contains(".dmg") || lower.Contains(".deb") || lower.Contains(".appimage"))
                        continue;
                    candidates.Add(a);
                }
            }

            if (candidates.Count == 0) return null;

            if (!string.IsNullOrEmpty(pattern))
            {
                try
                {
                    Regex rx = new Regex(pattern, RegexOptions.IgnoreCase);
                    foreach (GitHubAsset c in candidates)
                    {
                        if (rx.IsMatch(c.name) && (c.name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || c.name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
                            return c;
                    }
                    foreach (GitHubAsset c in candidates)
                    {
                        if (rx.IsMatch(c.name))
                            return c;
                    }
                }
                catch { }
            }

            // Arch-aware fallback
            foreach (GitHubAsset c in candidates)
            {
                string lower = c.name.ToLowerInvariant();
                bool is64 = lower.Contains("x64") || lower.Contains("win64") || lower.Contains("64bit") || lower.Contains("amd64");
                bool is32 = lower.Contains("x86") || lower.Contains("win32") || lower.Contains("ia32") || lower.Contains("32bit");
                if (_osArch == "x64" && is64) return c;
                if (_osArch == "x86" && is32) return c;
            }

            return candidates[0];
        }

        private void DownloadFileWithProgress(string url, string destinationPath, string appName)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Win7LegacyStore/1.0";
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream input = resp.GetResponseStream())
            using (FileStream output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write))
            {
                long total = resp.ContentLength;
                byte[] buffer = new byte[16384];
                long readTotal = 0;
                int read;
                int lastPct = -1;

                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    readTotal += read;
                    if (total > 0)
                    {
                        int pct = (int)((readTotal * 100L) / total);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            double mbDone = readTotal / (1024.0 * 1024.0);
                            double mbTotal = total / (1024.0 * 1024.0);
                            SetStatus(string.Format("Скачивание {0}: {1:0.0} / {2:0.0} МБ ({3}%)", appName, mbDone, mbTotal, pct), pct);
                        }
                    }
                    else
                    {
                        double mbDone = readTotal / (1024.0 * 1024.0);
                        SetStatus(string.Format("Скачивание {0}: {1:0.0} МБ...", appName, mbDone), 50);
                    }
                }
            }
        }

        private static void ExtractZipCompat(string zipPath, string destDir)
        {
            // Uses Shell.Application COM so extraction works on bare .NET 4.0 in Windows 7 SP1.
            Type shellType = Type.GetTypeFromProgID("Shell.Application");
            object shell = Activator.CreateInstance(shellType);
            object srcFolder = shellType.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { zipPath });
            object dstFolder = shellType.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { destDir });
            if (srcFolder != null && dstFolder != null)
            {
                object items = srcFolder.GetType().InvokeMember("Items", System.Reflection.BindingFlags.InvokeMethod, null, srcFolder, null);
                // 0x14 = FOF_NOCONFIRMATION (16) | FOF_SILENT (4)
                dstFolder.GetType().InvokeMember("CopyHere", System.Reflection.BindingFlags.InvokeMethod, null, dstFolder, new object[] { items, 20 });
            }
            if (shell != null && Marshal.IsComObject(shell))
                Marshal.ReleaseComObject(shell);
        }

        private static WebClient CreateWebClient()
        {
            WebClient wc = new WebClient();
            wc.Encoding = Encoding.UTF8;
            wc.Headers[HttpRequestHeader.UserAgent] = "Win7LegacyStore/1.0";
            return wc;
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "download.bin";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name;
        }

        private static void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                Process.Start(url);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось открыть ссылку:\n" + url + "\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public static StoreCatalog ParseCatalogJson(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer.Deserialize<StoreCatalog>(json);
        }

        private static StoreCatalog CreateEmbeddedFallbackCatalog()
        {
            StoreCatalog c = new StoreCatalog();
            c.schemaVersion = 1;
            c.storeName = "Win7 Legacy Store";
            c.apps = new List<AppEntry>();

            c.apps.Add(new AppEntry { id = "blox7", name = "Blox7", category = "Игры и Лаунчеры", arch = "x64", summary = "Roblox на Windows 7", description = "Запуск Roblox на Windows 7 через слой совместимости.", homepage = "https://github.com/Zephkek/Blox7", githubRepo = "Zephkek/Blox7", directUrl = "https://github.com/Zephkek/Blox7/releases" });
            c.apps.Add(new AppEntry { id = "legcord-legacy", name = "Legcord Legacy", category = "Мессенджеры", arch = "x86/x64", summary = "Discord для Windows 7", description = "Альтернативный клиент Discord для старых ОС.", homepage = "https://github.com/Legcord/Legacy", githubRepo = "Legcord/Legacy", directUrl = "https://github.com/Legcord/Legacy/releases" });
            c.apps.Add(new AppEntry { id = "win7-steam", name = "Windows 7 Steam Fix", category = "Игры и Лаунчеры", arch = "x86/x64", summary = "Steam на Windows 7", description = "Фикс конфигурации steam.cfg для Windows 7.", homepage = "https://github.com/Wyltre/Windows7Steam", githubRepo = "Wyltre/Windows7Steam", directUrl = "https://github.com/Wyltre/Windows7Steam" });
            c.apps.Add(new AppEntry { id = "reit-lite", name = "Reit Launcher (Reit Lite)", category = "Игры и Лаунчеры", arch = "x86/x64", summary = "Лёгкий лаунчер для старых ПК", description = "Reit Lite для слабых ПК и Windows 7.", homepage = "https://reitbyree.pages.dev/uk", githubRepo = "", directUrl = "https://reitbyree.pages.dev/uk", preinstalled = true });
            c.apps.Add(new AppEntry { id = "supermium", name = "Supermium", category = "Браузеры", arch = "x86/x64", summary = "Современный Chromium для Win7", description = "Форк Chromium с поддержкой Windows 7.", homepage = "https://github.com/win32ss/supermium", githubRepo = "win32ss/supermium", directUrl = "https://github.com/win32ss/supermium/releases", preinstalled = true });
            c.apps.Add(new AppEntry { id = "vxkex-next", name = "VxKex-NEXT", category = "Система и Совместимость", arch = "x86/x64", summary = "Расширение API Win7", description = "Extended Kernel прослойка API для Windows 7.", homepage = "https://github.com/YuZhouRen86/VxKex-NEXT", githubRepo = "YuZhouRen86/VxKex-NEXT", directUrl = "https://github.com/YuZhouRen86/VxKex-NEXT/releases", preinstalled = true });

            return c;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Enable TLS 1.2 + TLS 1.1 + TLS 1.0 on .NET 4.0/4.5+ (Windows 7 SP1).
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch { }

            if (args != null && args.Length > 0 && args[0] == "--self-test")
            {
                string catalogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.json");
                if (!File.Exists(catalogPath))
                {
                    // Also check ../store/catalog.json when running from dist/
                    string alt = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\store\\catalog.json"));
                    if (File.Exists(alt)) catalogPath = alt;
                }
                if (!File.Exists(catalogPath))
                {
                    Console.Error.WriteLine("SELF-TEST FAIL: catalog.json not found");
                    return 2;
                }
                string json = File.ReadAllText(catalogPath, Encoding.UTF8);
                StoreCatalog catalog = MainForm.ParseCatalogJson(json);
                if (catalog == null || catalog.apps == null || catalog.apps.Count < 10)
                {
                    Console.Error.WriteLine("SELF-TEST FAIL: invalid catalog item count");
                    return 3;
                }
                Console.WriteLine(string.Format("SELF-TEST OK: Win7LegacyStore parsed {0} apps", catalog.apps.Count));
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
