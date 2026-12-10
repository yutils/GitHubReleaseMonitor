using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace GitHubReleaseMonitor
{
    public sealed class MainForm : Form
    {
        public const string WindowTitle = "GitHub Release Monitor";

        private readonly AppConfig _config;
        private readonly bool _suppressAutoStart;
        private readonly bool _startMinimized;

        private readonly HeaderBar _header;
        private readonly RoundedButton _languageButton;
        private readonly GlyphButton _settingsButton;
        private readonly GlyphButton _minimizeButton;
        private readonly GlyphButton _closeButton;

        private readonly Panel _content;
        private readonly Panel _toolbar;
        private readonly Label _listTitle;
        private readonly Label _listCount;
        private readonly TextBox _searchBox;
        private readonly RoundedButton _sortButton;
        private readonly ContextMenuStrip _sortMenu;
        private readonly RoundedButton _importButton;
        private readonly RoundedButton _exportButton;
        private readonly RoundedButton _markAllReadButton;
        private readonly RoundedButton _addButton;
        private readonly Panel _listHost;
        private readonly Panel _listPanel;
        private EmptyView _emptyView;
        private Label _noResultsLabel;

        private readonly Panel _statusBar;
        private readonly Label _statusLabel;
        private readonly LinkLabel _versionLabel;
        private readonly Label _updateDot;
        private readonly Label _rateLabel;
        private readonly RoundedButton _checkButton;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayOpenItem;
        private ToolStripMenuItem _trayCheckItem;
        private ToolStripMenuItem _trayUpdateItem;
        private ToolStripMenuItem _trayPauseItem;
        private ToolStripMenuItem _trayExitItem;

        private readonly System.Windows.Forms.Timer _timer;
        private readonly ToolTip _toolTip;
        private readonly Dictionary<string, RepoCard> _cards;
        private readonly List<string> _balloonRepoIds;

        private bool _exiting;
        private bool _checking;
        private bool _paused;
        private bool _checkOnFinish;
        private bool _startupCheckAll;
        private int _checkingCount;
        private readonly Queue<CheckTarget> _checkQueue = new Queue<CheckTarget>();
        private readonly HashSet<string> _queuedRepoIds = new HashSet<string>();
        private CheckTarget _activeCheck;
        private bool _orderDirty;
        private readonly List<RepoConfig> _batchUpdates = new List<RepoConfig>();
        private readonly List<RepoConfig> _batchErrors = new List<RepoConfig>();
        private SearchFocusFilter _searchFocusFilter;
        private bool _loaded;
        private bool _layingOutCards;
        private bool _wasMinimized;
        private bool _trayShowsUnread;
        private bool _appUpdateChecking;
        private bool _appUpdateAvailable;
        private bool _appUpdateUpToDate;
        private string _appUpdateVersion = "";
        private string _appUpdateUrl = "";

        private DateTime _nextCheckAt = DateTime.MinValue;
        private DateTime _lastCheckAt = DateTime.MinValue;
        private readonly DateTime _sessionStart = DateTime.Now;
        private int _apiLimit = -1;
        private int _apiRemaining = -1;
        private long _apiResetUnix;
        private Color _statusDotColor = Theme.Green;

        public MainForm(AppConfig config, bool suppressAutoStart, bool startMinimized)
        {
            _config = config ?? new AppConfig();
            _suppressAutoStart = suppressAutoStart;
            _startMinimized = startMinimized;
            _cards = new Dictionary<string, RepoCard>();
            _balloonRepoIds = new List<string>();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            Text = WindowTitle;
            Icon = AppIcon.Large;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 620);
            BackColor = Theme.Background;
            Font = Theme.Ui(9F);
            DoubleBuffered = true;
            KeyPreview = true;

            _toolTip = new ToolTip();

            _header = new HeaderBar();
            _header.Dock = DockStyle.Top;

            _languageButton = new RoundedButton();
            _languageButton.Kind = ButtonKind.Secondary;
            _languageButton.Size = new Size(48, 28);
            _languageButton.SurfaceColor = Color.White;
            _languageButton.Font = Theme.Ui(8.5F);
            _languageButton.Click += delegate { ToggleLanguage(); };

            _settingsButton = new GlyphButton();
            _settingsButton.Glyph = "\uE713";
            _settingsButton.Click += delegate { OpenSettings(); };

            _minimizeButton = new GlyphButton();
            _minimizeButton.Glyph = "\uE921";
            _minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };

            _closeButton = new GlyphButton();
            _closeButton.Glyph = "\uE8BB";
            _closeButton.HoverBackground = Theme.Red;
            _closeButton.HoverGlyphColor = Color.White;
            _closeButton.Click += delegate { Close(); };

            _header.Controls.Add(_languageButton);
            _header.Controls.Add(_settingsButton);
            _header.Controls.Add(_minimizeButton);
            _header.Controls.Add(_closeButton);
            _header.Resize += delegate { LayoutHeaderButtons(); };

            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            _content.BackColor = Theme.Background;
            _content.Padding = new Padding(24, 14, 24, 8);

            _toolbar = new Panel();
            _toolbar.Dock = DockStyle.Top;
            _toolbar.Height = 46;
            _toolbar.BackColor = Theme.Background;

            _listTitle = new Label();
            _listTitle.Text = L10n.T("main.title");
            _listTitle.AutoSize = true;
            _listTitle.Font = Theme.Ui(10.5F, FontStyle.Bold);
            _listTitle.ForeColor = Theme.Text;
            _listTitle.Location = new Point(0, 6);

            _listCount = new Label();
            _listCount.Text = "";
            _listCount.AutoSize = true;
            _listCount.Font = Theme.Ui(8.5F);
            _listCount.ForeColor = Theme.Muted;
            _listCount.Location = new Point(0, 10);

            _searchBox = new TextBox();
            _searchBox.BorderStyle = BorderStyle.FixedSingle;
            _searchBox.AutoSize = false;
            _searchBox.Font = Theme.Ui(9F);
            _searchBox.BackColor = Color.White;
            _searchBox.ForeColor = Theme.Text;
            _searchBox.Size = new Size(120, 21);
            _searchBox.TextChanged += delegate { OnSearchTextChanged(); };
            _searchBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Escape) return;
                _searchBox.Clear();
                e.Handled = true;
                e.SuppressKeyPress = true;
            };
            _searchBox.HandleCreated += delegate
            {
                NativeMethods.CenterEditText(_searchBox.Handle);
                UpdateSearchCue();
            };
            _searchFocusFilter = new SearchFocusFilter(this, _searchBox);
            Application.AddMessageFilter(_searchFocusFilter);

            _sortButton = new RoundedButton();
            _sortButton.Text = L10n.T("main.sort");
            _sortButton.Kind = ButtonKind.Secondary;
            _sortButton.SurfaceColor = Theme.Background;
            _sortButton.Size = new Size(76, 32);
            _sortButton.Click += delegate
            {
                UpdateSortMenuChecks();
                _sortMenu.Show(_sortButton, new Point(0, _sortButton.Height));
            };

            _sortMenu = new ContextMenuStrip();
            AddSortMenuItem("updated");
            AddSortMenuItem("nameAsc");
            AddSortMenuItem("nameDesc");
            AddSortMenuItem("added");
            UpdateSortMenuTexts();

            _importButton = new RoundedButton();
            _importButton.Text = L10n.T("main.import");
            _importButton.Kind = ButtonKind.Secondary;
            _importButton.SurfaceColor = Theme.Background;
            _importButton.Size = new Size(68, 32);
            _importButton.Click += delegate { ImportRepoList(); };

            _exportButton = new RoundedButton();
            _exportButton.Text = L10n.T("main.export");
            _exportButton.Kind = ButtonKind.Secondary;
            _exportButton.SurfaceColor = Theme.Background;
            _exportButton.Size = new Size(68, 32);
            _exportButton.Click += delegate { ExportRepoList(); };

            _markAllReadButton = new RoundedButton();
            _markAllReadButton.Text = L10n.T("main.markAllRead");
            _markAllReadButton.Kind = ButtonKind.Secondary;
            _markAllReadButton.SurfaceColor = Theme.Background;
            _markAllReadButton.Size = new Size(92, 32);
            _markAllReadButton.Visible = false;
            _markAllReadButton.Click += delegate { MarkAllRead(); };

            _addButton = new RoundedButton();
            _addButton.Text = L10n.T("common.addRepo");
            _addButton.Kind = ButtonKind.Primary;
            _addButton.SurfaceColor = Theme.Background;
            _addButton.Size = new Size(112, 32);
            _addButton.Click += delegate { AddRepo(); };

            _toolbar.Controls.Add(_listTitle);
            _toolbar.Controls.Add(_listCount);
            _toolbar.Controls.Add(_searchBox);
            _toolbar.Controls.Add(_sortButton);
            _toolbar.Controls.Add(_markAllReadButton);
            _toolbar.Controls.Add(_importButton);
            _toolbar.Controls.Add(_exportButton);
            _toolbar.Controls.Add(_addButton);
            _toolbar.Resize += delegate { LayoutToolbar(); };

            _listHost = new Panel();
            _listHost.Dock = DockStyle.Fill;
            _listHost.BackColor = Theme.Background;

            _listPanel = new Panel();
            _listPanel.Dock = DockStyle.Fill;
            _listPanel.BackColor = Theme.Background;
            _listPanel.AutoScroll = true;
            _listPanel.Resize += delegate { RelayoutCards(); };

            _listHost.Controls.Add(_listPanel);

            _noResultsLabel = new Label();
            _noResultsLabel.Dock = DockStyle.Fill;
            _noResultsLabel.TextAlign = ContentAlignment.MiddleCenter;
            _noResultsLabel.Font = Theme.Ui(9F);
            _noResultsLabel.ForeColor = Theme.Muted;
            _noResultsLabel.BackColor = Theme.Background;
            _noResultsLabel.Text = L10n.T("main.noSearchResults");
            _noResultsLabel.Visible = false;
            _listHost.Controls.Add(_noResultsLabel);

            _content.Controls.Add(_listHost);
            _content.Controls.Add(_toolbar);

            _statusBar = new Panel();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = 54;
            _statusBar.BackColor = Color.White;
            _statusBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen border = new Pen(Theme.Border))
                {
                    e.Graphics.DrawLine(border, 0, 0, _statusBar.Width, 0);
                }
                if (_config.Repos.Count == 0)
                {
                    return;
                }
                using (SolidBrush brush = new SolidBrush(_statusDotColor))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillEllipse(brush, Theme.S(24), Theme.S(23), Theme.S(7), Theme.S(7));
                }
            };
            _statusBar.Resize += delegate { LayoutStatusBar(); };

            _statusLabel = new Label();
            _statusLabel.AutoSize = false;
            _statusLabel.AutoEllipsis = true;
            _statusLabel.Font = Theme.Ui(8.5F);
            _statusLabel.ForeColor = Theme.Muted;
            _statusLabel.Location = new Point(36, 17);
            _statusLabel.Size = new Size(500, 20);

            _versionLabel = new LinkLabel();
            _versionLabel.AutoSize = true;
            _versionLabel.Font = Theme.Ui(8.5F);
            _versionLabel.LinkColor = Theme.Accent;
            _versionLabel.ActiveLinkColor = Theme.AccentHover;
            _versionLabel.VisitedLinkColor = Theme.Accent;
            _versionLabel.LinkBehavior = LinkBehavior.HoverUnderline;
            _versionLabel.Cursor = Cursors.Hand;
            _versionLabel.Location = new Point(500, 17);
            _versionLabel.LinkClicked += delegate { OnVersionLabelClicked(); };

            _updateDot = new Label();
            _updateDot.AutoSize = false;
            _updateDot.Font = Theme.Ui(7F);
            _updateDot.ForeColor = Theme.Red;
            _updateDot.BackColor = Color.White;
            _updateDot.Text = "●";
            _updateDot.TextAlign = ContentAlignment.MiddleCenter;
            _updateDot.Size = new Size(12, 20);
            _updateDot.Visible = false;
            _updateDot.Cursor = Cursors.Hand;
            _updateDot.Click += delegate { OnVersionLabelClicked(); };

            _rateLabel = new Label();
            _rateLabel.AutoSize = true;
            _rateLabel.Font = Theme.Ui(8.5F);
            _rateLabel.ForeColor = Theme.Faint;
            _rateLabel.Location = new Point(600, 20);
            _rateLabel.Text = "API —";

            _checkButton = new RoundedButton();
            _checkButton.Text = L10n.T("main.checkNow");
            _checkButton.Kind = ButtonKind.Secondary;
            _checkButton.SurfaceColor = Color.White;
            _checkButton.Size = new Size(104, 32);
            _checkButton.Click += delegate { StartCheck(true); };

            _header.Controls.Add(_versionLabel);
            _header.Controls.Add(_updateDot);
            _statusBar.Controls.Add(_statusLabel);
            _statusBar.Controls.Add(_rateLabel);
            _statusBar.Controls.Add(_checkButton);

            Controls.Add(_content);
            Controls.Add(_statusBar);
            Controls.Add(_header);

            _trayMenu = BuildTrayMenu();
            _tray = new NotifyIcon();
            _tray.Icon = AppIcon.Small;
            _tray.Text = AppInfo.Name;
            _tray.Visible = true;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { ShowMainWindow(); };
            _tray.BalloonTipClicked += delegate { OnBalloonTipClicked(); };

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { OnTimerTick(); };

            EnableWindowDrag(_content);
            EnableWindowDrag(_toolbar);
            EnableWindowDrag(_listHost);
            EnableWindowDrag(_listPanel);
            EnableWindowDrag(_statusBar);

            ApplyLanguage();

            KeyDown += OnMainKeyDown;

            Load += OnMainLoad;
            Shown += OnMainShown;
            Resize += delegate { LayoutHeaderButtons(); LayoutToolbar(); LayoutStatusBar(); };
            FormClosing += OnMainFormClosing;
            FormClosed += delegate { _timer.Stop(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.TryEnableRoundedCorners(Handle);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (WindowState == FormWindowState.Minimized)
            {
                _wasMinimized = true;
                return;
            }

            if (_wasMinimized && WindowState == FormWindowState.Normal)
            {
                _wasMinimized = false;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!IsDisposed && !Disposing) ResetListScroll();
                });
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == AppMessages.ShowWindow)
            {
                ShowMainWindow();
                return;
            }
            base.WndProc(ref m);
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = Theme.Ui(9F);
            menu.ShowImageMargin = false;

            _trayOpenItem = new ToolStripMenuItem(L10n.T("main.trayOpen"));
            _trayOpenItem.Font = Theme.Ui(9F, FontStyle.Bold);
            _trayOpenItem.Click += delegate { ShowMainWindow(); };

            _trayCheckItem = new ToolStripMenuItem(L10n.T("main.trayCheck"));
            _trayCheckItem.Click += delegate { StartCheck(true); };

            _trayUpdateItem = new ToolStripMenuItem(L10n.T("main.trayUpdate"));
            _trayUpdateItem.Click += delegate { OnTrayUpdateClicked(); };

            _trayPauseItem = new ToolStripMenuItem(L10n.T("main.trayPause"));
            _trayPauseItem.Click += delegate { TogglePause(); };

            _trayExitItem = new ToolStripMenuItem(L10n.T("main.trayExit"));
            _trayExitItem.Click += delegate { ExitApplication(); };

            menu.Items.Add(_trayOpenItem);
            menu.Items.Add(_trayCheckItem);
            menu.Items.Add(_trayUpdateItem);
            menu.Items.Add(_trayPauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayExitItem);
            return menu;
        }

        private void OnMainLoad(object sender, EventArgs e)
        {
            if (Theme.ScaleFactor > 1.01f)
            {
                Scale(new SizeF(Theme.ScaleFactor, Theme.ScaleFactor));
            }
            ClampToWorkingArea();
            if (!_suppressAutoStart)
            {
                StartupManager.Apply(_config.Settings.AutoStart);
            }

            LoadLastCheckTime();
            _loaded = true;
            CreateEmptyView();
            LayoutHeaderButtons();
            LayoutToolbar();
            LayoutStatusBar();
            RebuildCards();
            _timer.Start();

            if (_config.Settings.CheckOnStartup && EnabledRepoCount() > 0 && !_paused)
            {
                _startupCheckAll = true;
                _nextCheckAt = DateTime.Now.AddSeconds(2);
            }
            else
            {
                ScheduleNext();
            }

            UpdateAllChrome();
            CheckAppUpdate();
        }

        private void OnMainShown(object sender, EventArgs e)
        {
            if (_startMinimized && _config.Repos.Count > 0)
            {
                HideToTray(false);
            }
        }

        private void ClampToWorkingArea()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int maxWidth = Math.Max(700, area.Width - 40);
            int maxHeight = Math.Max(480, area.Height - 48);
            int newWidth = Math.Min(Width, maxWidth);
            int newHeight = Math.Min(Height, maxHeight);
            if (newWidth != Width || newHeight != Height)
            {
                Size = new Size(newWidth, newHeight);
            }
            Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
            Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
        }

        private void LoadLastCheckTime()
        {
            DateTime latest = DateTime.MinValue;
            foreach (RepoConfig repo in _config.Repos)
            {
                DateTime utc;
                if (TimeText.TryParseUtc(repo.LastCheckedAt, out utc))
                {
                    DateTime local = utc.ToLocalTime();
                    if (local > latest) latest = local;
                }
            }
            _lastCheckAt = latest;
        }

        private void OnMainKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.N)
            {
                AddRepo();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if ((e.Control && e.KeyCode == Keys.R) || e.KeyCode == Keys.F5)
            {
                StartCheck(true);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.Oemcomma)
            {
                OpenSettings();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void ToggleLanguage()
        {
            L10n.SetLanguage(L10n.IsEnglish ? "zh-CN" : "en-US");
            _config.Settings.Language = L10n.Current;
            ConfigStore.Save(_config);
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            if (_languageButton == null) return;

            _languageButton.Text = L10n.IsEnglish ? "中文" : "EN";
            string languageTip = L10n.IsEnglish
                ? L10n.T("header.languageToChinese")
                : L10n.T("header.languageToEnglish");
            _languageButton.AccessibleName = languageTip;
            _toolTip.SetToolTip(_languageButton, languageTip);
            _toolTip.SetToolTip(_settingsButton, L10n.T("common.settingsTooltip"));
            _toolTip.SetToolTip(_minimizeButton, L10n.T("common.minimize"));
            _toolTip.SetToolTip(_closeButton, L10n.T("common.closeToTray"));
            _settingsButton.AccessibleName = L10n.T("common.settings");
            _minimizeButton.AccessibleName = L10n.T("common.minimize");
            _closeButton.AccessibleName = L10n.T("common.closeToTray");

            _listTitle.Text = L10n.T("main.title");
            _importButton.Text = L10n.T("main.import");
            _exportButton.Text = L10n.T("main.export");
            _markAllReadButton.Text = L10n.T("main.markAllRead");
            int markAllWidth = L10n.IsEnglish ? 112 : 92;
            _markAllReadButton.Width = _loaded ? Theme.S(markAllWidth) : markAllWidth;
            _importButton.AccessibleName = L10n.T("main.importTooltip");
            _exportButton.AccessibleName = L10n.T("main.exportTooltip");
            _markAllReadButton.AccessibleName = L10n.T("main.markAllReadTooltip");
            _toolTip.SetToolTip(_importButton, L10n.T("main.importTooltip"));
            _toolTip.SetToolTip(_exportButton, L10n.T("main.exportTooltip"));
            _toolTip.SetToolTip(_markAllReadButton, L10n.T("main.markAllReadTooltip"));
            _searchBox.AccessibleName = L10n.T("main.searchTooltip");
            _toolTip.SetToolTip(_searchBox, L10n.T("main.searchTooltip"));
            UpdateSearchCue();
            if (_noResultsLabel != null)
            {
                _noResultsLabel.Text = L10n.T("main.noSearchResults");
            }
            UpdateSortUi();
            _addButton.Text = L10n.T("common.addRepo");
            int addWidth = L10n.IsEnglish ? 122 : 112;
            _addButton.Width = _loaded ? Theme.S(addWidth) : addWidth;
            if (_emptyView != null) _emptyView.ApplyLanguage();

            foreach (RepoCard card in _cards.Values)
            {
                card.RefreshView();
            }

            _trayOpenItem.Text = L10n.T("main.trayOpen");
            _trayCheckItem.Text = L10n.T("main.trayCheck");
            _trayPauseItem.Text = _paused ? L10n.T("main.trayResume") : L10n.T("main.trayPause");
            _trayExitItem.Text = L10n.T("main.trayExit");

            UpdateAppUpdateUi();
            LayoutHeaderButtons();
            LayoutToolbar();
            UpdateAllChrome();
        }

        private void OnVersionLabelClicked()
        {
            if (_appUpdateAvailable)
            {
                OpenUrl(_appUpdateUrl);
                return;
            }
            CheckAppUpdate();
        }

        private void OnTrayUpdateClicked()
        {
            if (_appUpdateAvailable)
            {
                OpenUrl(_appUpdateUrl);
                return;
            }
            CheckAppUpdate();
        }

        private void CheckAppUpdate()
        {
            if (_appUpdateChecking) return;

            _appUpdateChecking = true;
            _appUpdateUpToDate = false;
            UpdateAppUpdateUi();
            UpdateTray();

            AppSettings settings = _config.Settings.Clone();
            string token = _config.GithubToken;

            ThreadPool.QueueUserWorkItem(delegate
            {
                AppUpdateResult result = AppUpdateChecker.Check(settings, token);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || Disposing) return;

                        _appUpdateChecking = false;
                        if (result.Status == AppUpdateStatus.Available)
                        {
                            _appUpdateAvailable = true;
                            _appUpdateVersion = result.Version;
                            _appUpdateUrl = result.Url;
                            _appUpdateUpToDate = false;
                        }
                        else if (result.Status == AppUpdateStatus.UpToDate)
                        {
                            _appUpdateAvailable = false;
                            _appUpdateUpToDate = true;
                        }
                        else if (!_appUpdateAvailable)
                        {
                            _appUpdateUpToDate = false;
                        }

                        UpdateAppUpdateUi();
                        UpdateTray();
                        UpdateStatusBar();
                    });
                }
                catch
                {
                }
            });
        }

        private void UpdateAppUpdateUi()
        {
            if (_versionLabel == null) return;

            string current = "v" + AppInfo.Version;
            if (_appUpdateAvailable)
            {
                _versionLabel.Text = current + " → v" + _appUpdateVersion;
                _versionLabel.LinkColor = Theme.Red;
                _versionLabel.ActiveLinkColor = Theme.Orange;
                _updateDot.Visible = true;
                string tip = L10n.F("main.updateReadyTooltip", _appUpdateVersion);
                _toolTip.SetToolTip(_versionLabel, tip);
                _toolTip.SetToolTip(_updateDot, tip);
            }
            else
            {
                _versionLabel.LinkColor = Theme.Accent;
                _versionLabel.ActiveLinkColor = Theme.AccentHover;
                _updateDot.Visible = false;

                if (_appUpdateChecking)
                {
                    _versionLabel.Text = current + " · " + L10n.T("main.checkingUpdateShort");
                    string tip = L10n.T("main.checkingUpdateTooltip");
                    _toolTip.SetToolTip(_versionLabel, tip);
                    _toolTip.SetToolTip(_updateDot, tip);
                }
                else if (_appUpdateUpToDate)
                {
                    _versionLabel.Text = current + " · " + L10n.T("main.upToDateShort");
                    string tip = L10n.T("main.upToDateTooltip");
                    _toolTip.SetToolTip(_versionLabel, tip);
                    _toolTip.SetToolTip(_updateDot, tip);
                }
                else
                {
                    _versionLabel.Text = current + " · " + L10n.T("main.checkUpdate");
                    string tip = L10n.F("main.checkUpdateTooltip", AppInfo.Version);
                    _toolTip.SetToolTip(_versionLabel, tip);
                    _toolTip.SetToolTip(_updateDot, tip);
                }
            }

            _versionLabel.LinkArea = new LinkArea(0, _versionLabel.Text.Length);
            if (_trayUpdateItem != null)
            {
                _trayUpdateItem.Text = _appUpdateAvailable
                    ? L10n.F("main.trayUpdateAvailable", _appUpdateVersion)
                    : L10n.T("main.trayUpdate");
                _trayUpdateItem.ForeColor = _appUpdateAvailable ? Theme.Red : SystemColors.ControlText;
            }

            // The label width changes with the check state; keep it right-aligned.
            if (_loaded) LayoutHeaderButtons();
            LayoutHeaderButtons();
        }

        private void EnableWindowDrag(Control control)
        {
            if (control == null) return;
            control.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                Form form = FindForm();
                if (form != null)
                {
                    NativeMethods.StartWindowDrag(form.Handle);
                }
            };
        }

        private void LayoutHeaderButtons()
        {
            if (!_loaded || _header == null) return;
            int right = _header.ClientSize.Width - Theme.S(18);
            _closeButton.SetBounds(right - Theme.S(38), Theme.S(16), Theme.S(38), Theme.S(32));
            _minimizeButton.SetBounds(_closeButton.Left - Theme.S(4) - Theme.S(38), Theme.S(16),
                Theme.S(38), Theme.S(32));
            _settingsButton.SetBounds(_minimizeButton.Left - Theme.S(8) - Theme.S(38), Theme.S(16),
                Theme.S(38), Theme.S(32));
            _languageButton.SetBounds(_settingsButton.Left - Theme.S(10) - _languageButton.Width,
                Theme.S(18), _languageButton.Width, _languageButton.Height);

            if (_versionLabel == null || _updateDot == null)
            {
                return;
            }

            int rightEdge = _languageButton.Left - Theme.S(12);
            int versionY = _languageButton.Top + (_languageButton.Height - _versionLabel.Height) / 2;
            int dotY = _languageButton.Top + (_languageButton.Height - _updateDot.Height) / 2;

            if (_updateDot.Visible)
            {
                _updateDot.SetBounds(rightEdge - _updateDot.Width, dotY,
                    _updateDot.Width, _updateDot.Height);
                _versionLabel.Location = new Point(_updateDot.Left - Theme.S(4) - _versionLabel.Width,
                    versionY);
            }
            else
            {
                _versionLabel.Location = new Point(rightEdge - _versionLabel.Width, versionY);
            }
        }

        private void LayoutToolbar()
        {
            if (!_loaded || _toolbar == null) return;
            int right = _toolbar.ClientSize.Width;
            _addButton.SetBounds(right - _addButton.Width, Theme.S(2),
                _addButton.Width, _addButton.Height);
            _exportButton.SetBounds(_addButton.Left - Theme.S(8) - _exportButton.Width, Theme.S(2),
                _exportButton.Width, _exportButton.Height);
            _importButton.SetBounds(_exportButton.Left - Theme.S(8) - _importButton.Width, Theme.S(2),
                _importButton.Width, _importButton.Height);
            _sortButton.SetBounds(_importButton.Left - Theme.S(8) - _sortButton.Width, Theme.S(2),
                _sortButton.Width, _sortButton.Height);
            int searchWidth = Theme.S(120);
            int searchHeight = Theme.S(21);
            int searchY = _sortButton.Top + (_sortButton.Height - searchHeight) / 2;
            _searchBox.SetBounds(_sortButton.Left - Theme.S(8) - searchWidth, searchY,
                searchWidth, searchHeight);
            _markAllReadButton.SetBounds(
                _searchBox.Left - Theme.S(8) - _markAllReadButton.Width, Theme.S(2),
                _markAllReadButton.Width, _markAllReadButton.Height);
            _listCount.Location = new Point(_listTitle.Right + Theme.S(10), Theme.S(10));
        }

        private void LayoutStatusBar()
        {
            if (!_loaded || _statusBar == null) return;
            _checkButton.SetBounds(_statusBar.ClientSize.Width - Theme.S(24) - _checkButton.Width,
                Theme.S(11), _checkButton.Width, _checkButton.Height);
            int rateRight = _checkButton.Left - Theme.S(16);
            _rateLabel.Location = new Point(rateRight - _rateLabel.Width, Theme.S(20));
            _statusLabel.SetBounds(Theme.S(36), Theme.S(17),
                Math.Max(Theme.S(160), _rateLabel.Left - Theme.S(48)), Theme.S(20));
        }

        private void RebuildCards()
        {
            List<RepoCard> oldCards = new List<RepoCard>(_cards.Values);
            _cards.Clear();
            _listPanel.Controls.Clear();
            foreach (RepoCard old in oldCards)
            {
                old.Dispose();
            }

            foreach (RepoConfig repo in GetSortedRepos())
            {
                RepoCard card = new RepoCard(repo);
                card.ActionRequested += OnCardActionRequested;
                card.ToggleChanged += OnCardToggleChanged;
                card.RefreshEnabled = !IsRepoBusy(repo.Id);
                _cards[repo.Id] = card;
                _listPanel.Controls.Add(card);
            }

            UpdateCardCheckStates();
            _listPanel.Visible = _config.Repos.Count > 0 && _cards.Count > 0;
            if (_emptyView != null) _emptyView.Visible = _config.Repos.Count == 0;
            if (_noResultsLabel != null)
            {
                _noResultsLabel.Visible = _config.Repos.Count > 0 && _cards.Count == 0;
                if (_noResultsLabel.Visible)
                {
                    _noResultsLabel.BringToFront();
                }
            }
            RelayoutCards();
            UpdateAllChrome();
        }

        private void AddSortMenuItem(string mode)
        {
            ToolStripMenuItem item = new ToolStripMenuItem();
            item.Tag = mode;
            item.Click += delegate { SetSortMode((string)item.Tag); };
            _sortMenu.Items.Add(item);
        }

        private void UpdateSortMenuTexts()
        {
            foreach (ToolStripMenuItem item in _sortMenu.Items)
            {
                item.Text = SortModeText((string)item.Tag);
            }
        }

        private void UpdateSortMenuChecks()
        {
            foreach (ToolStripMenuItem item in _sortMenu.Items)
            {
                item.Checked = string.Equals((string)item.Tag,
                    _config.Settings.SortMode, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void UpdateSortUi()
        {
            _sortButton.Text = L10n.T("main.sort");
            string tooltip = L10n.F("main.sortTooltip", SortModeText(_config.Settings.SortMode));
            _sortButton.AccessibleName = tooltip;
            _toolTip.SetToolTip(_sortButton, tooltip);
            UpdateSortMenuTexts();
            UpdateSortMenuChecks();
        }

        private static string SortModeText(string mode)
        {
            switch (mode)
            {
                case "nameAsc": return L10n.T("main.sortNameAsc");
                case "nameDesc": return L10n.T("main.sortNameDesc");
                case "added": return L10n.T("main.sortAdded");
                default: return L10n.T("main.sortUpdated");
            }
        }

        private void SetSortMode(string mode)
        {
            if (mode != "updated" && mode != "nameAsc" && mode != "nameDesc" && mode != "added")
            {
                return;
            }
            if (string.Equals(_config.Settings.SortMode, mode, StringComparison.OrdinalIgnoreCase))
            {
                UpdateSortUi();
                return;
            }

            _config.Settings.SortMode = mode;
            ConfigStore.Save(_config);
            Log.Info("排序方式: " + mode);
            RebuildCards();
            UpdateSortUi();
        }

        private List<RepoConfig> GetSortedRepos()
        {
            List<RepoConfig> repos = new List<RepoConfig>();
            string query = GetSearchQuery();
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo == null) continue;
                if (MatchesSearch(repo, query))
                {
                    repos.Add(repo);
                }
            }
            string mode = _config.Settings.SortMode;

            if (mode == "nameAsc" || mode == "nameDesc")
            {
                int direction = mode == "nameAsc" ? 1 : -1;
                repos.Sort(delegate(RepoConfig a, RepoConfig b)
                {
                    int compare = string.Compare(DisplayName(a), DisplayName(b),
                        StringComparison.CurrentCultureIgnoreCase);
                    if (compare == 0)
                    {
                        compare = string.Compare(a.Repo ?? "", b.Repo ?? "",
                            StringComparison.OrdinalIgnoreCase);
                    }
                    return compare * direction;
                });
            }
            else if (mode == "updated")
            {
                repos.Sort(delegate(RepoConfig a, RepoConfig b)
                {
                    int compare = PublishedUtc(b).CompareTo(PublishedUtc(a));
                    if (compare == 0)
                    {
                        compare = string.Compare(DisplayName(a), DisplayName(b),
                            StringComparison.CurrentCultureIgnoreCase);
                    }
                    return compare;
                });
            }

            return repos;
        }

        private string GetSearchQuery()
        {
            return _searchBox == null ? "" : _searchBox.Text.Trim();
        }

        private static bool MatchesSearch(RepoConfig repo, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (repo == null) return false;

            string haystack = (repo.Name ?? "") + " " + (repo.Owner ?? "") + "/" + (repo.Repo ?? "");
            string[] terms = query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string term in terms)
            {
                if (haystack.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        private int CountFilteredRepos()
        {
            string query = GetSearchQuery();
            int count = 0;
            foreach (RepoConfig repo in _config.Repos)
            {
                if (MatchesSearch(repo, query)) count++;
            }
            return count;
        }

        private void OnSearchTextChanged()
        {
            if (!_loaded || _listPanel == null) return;
            _listPanel.AutoScrollPosition = new Point(0, 0);
            RebuildCards();
        }

        private void UpdateSearchCue()
        {
            if (_searchBox == null || !_searchBox.IsHandleCreated) return;
            NativeMethods.SetCueBanner(_searchBox.Handle, L10n.T("main.searchPlaceholder"));
        }

        private string GetOrderSignature()
        {
            List<string> ids = new List<string>();
            foreach (RepoConfig repo in GetSortedRepos())
            {
                ids.Add(repo.Id);
            }
            return string.Join("|", ids.ToArray());
        }

        private static string DisplayName(RepoConfig repo)
        {
            if (repo == null) return "";
            if (!string.IsNullOrEmpty(repo.Name)) return repo.Name;
            return repo.Repo ?? "";
        }

        private static DateTime PublishedUtc(RepoConfig repo)
        {
            if (repo == null || string.IsNullOrEmpty(repo.LatestPublishedAt))
            {
                return DateTime.MinValue;
            }
            DateTime value;
            if (DateTime.TryParse(repo.LatestPublishedAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value))
            {
                return value;
            }
            return DateTime.MinValue;
        }

        private void CreateEmptyView()
        {
            if (_emptyView != null) return;
            _emptyView = new EmptyView();
            _emptyView.Dock = DockStyle.Fill;
            _emptyView.AddRequested += delegate { AddRepo(); };
            _listHost.Controls.Add(_emptyView);
            _emptyView.ApplyLanguage();
            EnableWindowDrag(_emptyView);
        }

        private void ResetListScroll()
        {
            if (_listPanel == null || _listPanel.IsDisposed) return;
            if (WindowState == FormWindowState.Minimized) return;
            _listPanel.AutoScrollPosition = new Point(0, 0);
            RelayoutCards();
            _listPanel.Invalidate(true);
        }

        private void RelayoutCards()
        {
            if (_layingOutCards) return;
            _layingOutCards = true;
            try
            {
                // AutoScroll shifts the client origin. Lay the cards out in the
                // unscrolled coordinate system, then restore the scroll offset,
                // otherwise cards can be placed above/inside the viewport and
                // leave a large blank area after minimizing or hiding to tray.
                int scrollY = -_listPanel.AutoScrollPosition.Y;
                if (scrollY != 0)
                {
                    _listPanel.AutoScrollPosition = new Point(0, 0);
                }

                List<RepoConfig> ordered = GetSortedRepos();
                int gap = Theme.S(10);
                int contentHeight = 0;
                int cardCount = 0;
                foreach (RepoConfig repo in ordered)
                {
                    RepoCard card;
                    if (!_cards.TryGetValue(repo.Id, out card)) continue;
                    contentHeight += card.Height;
                    cardCount++;
                }
                if (cardCount > 1)
                {
                    contentHeight += gap * (cardCount - 1);
                }

                // Reserve the vertical scrollbar width when it is about to appear.
                // Otherwise the cards are a scrollbar too wide and a horizontal
                // scrollbar pops up, which then breaks the vertical scroll layout.
                bool needsVertical = contentHeight > _listPanel.ClientSize.Height;
                int reserved = needsVertical && !_listPanel.VerticalScroll.Visible
                    ? SystemInformation.VerticalScrollBarWidth
                    : 0;
                int width = Math.Max(Theme.S(320),
                    _listPanel.ClientSize.Width - Theme.S(2) - reserved);

                int top = 0;
                foreach (RepoConfig repo in ordered)
                {
                    RepoCard card;
                    if (!_cards.TryGetValue(repo.Id, out card)) continue;
                    card.SetBounds(0, top, width, card.Height);
                    top += card.Height + gap;
                }

                // Keep the scrollbar range in sync with the cards. Without this
                // the thumb can describe a content height that does not exist.
                _listPanel.AutoScrollMinSize = new Size(0, Math.Max(0, top - gap));

                if (scrollY > 0)
                {
                    int maxScroll = Math.Max(0, top - _listPanel.ClientSize.Height);
                    _listPanel.AutoScrollPosition = new Point(0, Math.Min(scrollY, maxScroll));
                }
            }
            finally
            {
                _layingOutCards = false;
            }
        }

        private void UpdateAllChrome()
        {
            UpdateHeader();
            UpdateToolbar();
            UpdateStatusBar();
            UpdateTray();
        }

        private void UpdateHeader()
        {
            if (_header == null) return;
            int total = _config.Repos.Count;
            int unread = EnabledUnreadCount();
            string subtitle;

            if (total == 0)
            {
                subtitle = L10n.T("header.noRepos");
            }
            else if (_checking)
            {
                int count = _checkingCount > 0 ? _checkingCount : EnabledRepoCount();
                subtitle = L10n.F(count == 1 ? "header.checkingOne" : "header.checking", count);
            }
            else if (_paused)
            {
                subtitle = L10n.F(total == 1 ? "header.pausedOne" : "header.paused", total);
            }
            else if (unread > 0)
            {
                subtitle = L10n.F(unread == 1 ? "header.unreadOne" : "header.unread", unread, total);
            }
            else
            {
                subtitle = L10n.F(total == 1 ? "header.intervalOne" : "header.interval",
                    TimeText.Interval(_config.Settings.IntervalMinutes), total);
            }
            _header.SetSubtitle(subtitle);
        }

        private void UpdateToolbar()
        {
            if (_listCount == null) return;
            int total = _config.Repos.Count;
            int unread = EnabledUnreadCount();
            if (total == 0)
            {
                _listCount.Text = "";
            }
            else if (!string.IsNullOrEmpty(GetSearchQuery()))
            {
                int matched = CountFilteredRepos();
                _listCount.Text = L10n.F("main.searchCount", matched, total);
            }
            else
            {
                // The header already shows the unread count. Keeping only the
                // repository total here leaves room for the search box and the
                // "Mark all read" button in English.
                _listCount.Text = L10n.F(total == 1 ? "main.countOne" : "main.count", total);
            }

            if (_exportButton != null)
            {
                _exportButton.Enabled = total > 0;
            }
            if (_markAllReadButton != null)
            {
                _markAllReadButton.Visible = unread > 0;
            }
        }

        private void UpdateStatusBar()
        {
            if (_statusLabel == null) return;

            int enabled = EnabledRepoCount();
            int total = _config.Repos.Count;
            _checkButton.Enabled = !_checking && enabled > 0;
            _checkButton.Text = _checking ? L10n.T("main.checkingButton") : L10n.T("main.checkNow");

            string text;
            if (_paused)
            {
                text = L10n.T("main.pausedStatus");
                if (_lastCheckAt != DateTime.MinValue)
                {
                    text += " · " + L10n.F("main.lastStatus", TimeText.RelativeFromLocal(_lastCheckAt));
                }
            }
            else if (total == 0)
            {
                text = L10n.T("main.noReposStatus");
            }
            else if (enabled == 0)
            {
                text = L10n.T("main.allPausedStatus");
            }
            else
            {
                // 每个仓库卡片已经显示各自的下次刷新倒计时，
                // 底部只保留整体上次检查时间，避免重复信息。
                text = _lastCheckAt == DateTime.MinValue
                    ? L10n.T("main.neverStatus")
                    : L10n.F("main.lastStatus", TimeText.RelativeFromLocal(_lastCheckAt));
            }
            _statusLabel.Text = text;

            if (_apiRemaining >= 0)
            {
                _rateLabel.Text = "API " + _apiRemaining + (_apiLimit > 0 ? "/" + _apiLimit : "");
                _rateLabel.ForeColor = _apiRemaining <= 5 ? Theme.Red : Theme.Faint;
                string tip = L10n.F("main.apiTooltip", _apiRemaining,
                    _apiLimit > 0 ? _apiLimit.ToString() : "?");
                if (_apiResetUnix > 0)
                {
                    try
                    {
                        DateTime reset = DateTimeOffset.FromUnixTimeSeconds(_apiResetUnix).LocalDateTime;
                        tip += "\r\n" + L10n.F("main.apiReset", reset.ToString("HH:mm"));
                    }
                    catch
                    {
                    }
                }
                _toolTip.SetToolTip(_rateLabel, tip);
            }
            else
            {
                _rateLabel.Text = "API —";
                _rateLabel.ForeColor = Theme.Faint;
                _toolTip.SetToolTip(_rateLabel, L10n.T("main.apiHint"));
            }

            if (_paused)
            {
                _statusDotColor = Theme.Faint;
            }
            else if (_checking)
            {
                _statusDotColor = Theme.Accent;
            }
            else if (HasAnyError())
            {
                _statusDotColor = Theme.Red;
            }
            else if (EnabledUnreadCount() > 0)
            {
                _statusDotColor = Theme.Orange;
            }
            else if (total == 0)
            {
                _statusDotColor = Theme.Faint;
            }
            else
            {
                _statusDotColor = Theme.Green;
            }

            LayoutStatusBar();
            _statusBar.Invalidate();
        }

        private void UpdateTray()
        {
            if (_tray == null) return;

            int total = _config.Repos.Count;
            int unread = EnabledUnreadCount();
            string text = AppInfo.Name;
            if (total > 0) text += " · " + L10n.F(total == 1 ? "main.trayReposOne" : "main.trayRepos", total);
            if (unread > 0) text += " · " + L10n.F("main.trayUpdates", unread);
            if (_appUpdateAvailable) text += " · " + L10n.F("main.trayAppUpdate", _appUpdateVersion);
            if (text.Length > 62) text = text.Substring(0, 62);
            if (_tray.Text != text) _tray.Text = text;

            bool hasUnread = unread > 0 || _appUpdateAvailable;
            if (_tray.Icon == null || _trayShowsUnread != hasUnread)
            {
                _tray.Icon = hasUnread ? AppIcon.Unread : AppIcon.Small;
                _trayShowsUnread = hasUnread;
            }

            _trayCheckItem.Enabled = !_checking && EnabledRepoCount() > 0;
            _trayUpdateItem.Enabled = !_appUpdateChecking;
            _trayPauseItem.Text = _paused ? L10n.T("main.trayResume") : L10n.T("main.trayPause");
        }

        private void OnTimerTick()
        {
            if (!_loaded || _exiting) return;
            if (!_checking && !_paused && EnabledRepoCount() > 0 && DateTime.Now >= _nextCheckAt)
            {
                if (_startupCheckAll)
                {
                    _startupCheckAll = false;
                    StartCheck(true);
                }
                else
                {
                    StartDueCheck();
                }
                return;
            }
            UpdateCardCountdowns();
            UpdateStatusBar();
        }

        private int EffectiveIntervalMinutes(RepoConfig repo)
        {
            if (repo != null && repo.IntervalMinutes >= 1 && repo.IntervalMinutes <= 1440)
            {
                return repo.IntervalMinutes;
            }
            int fallback = _config.Settings.IntervalMinutes;
            return fallback >= 1 && fallback <= 1440 ? fallback : 60;
        }

        private DateTime GetRepoDueAt(RepoConfig repo)
        {
            int interval = EffectiveIntervalMinutes(repo);
            DateTime utc;
            if (!TimeText.TryParseUtc(repo.LastCheckedAt, out utc))
            {
                return _sessionStart.AddMinutes(interval);
            }
            DateTime due = utc.ToLocalTime().AddMinutes(interval);
            if (due < _sessionStart)
            {
                // Do not fire an immediate backlog check on startup when
                // "Check once at startup" is disabled.
                due = _sessionStart.AddMinutes(interval);
            }
            return due;
        }

        private void ScheduleNext()
        {
            DateTime next = DateTime.MaxValue;
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo == null || !repo.Enabled) continue;
                DateTime due = GetRepoDueAt(repo);
                if (due < next) next = due;
            }
            _nextCheckAt = next == DateTime.MaxValue ? DateTime.MinValue : next;
        }

        private static CheckTarget CreateTarget(RepoConfig repo)
        {
            CheckTarget target = new CheckTarget();
            target.RepoId = repo.Id;
            target.Owner = repo.Owner;
            target.Repo = repo.Repo;
            target.IncludePrerelease = repo.IncludePrerelease;
            return target;
        }

        private void StartDueCheck()
        {
            if (_checking) return;

            DateTime now = DateTime.Now;
            List<CheckTarget> targets = new List<CheckTarget>();
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo == null || !repo.Enabled) continue;
                if (GetRepoDueAt(repo) <= now)
                {
                    targets.Add(CreateTarget(repo));
                }
            }

            if (targets.Count == 0)
            {
                ScheduleNext();
                UpdateStatusBar();
                UpdateCardCountdowns();
                return;
            }

            EnqueueChecks(targets);
        }

        private void StartCheck(bool manual)
        {
            if (_checking) return;

            List<CheckTarget> targets = new List<CheckTarget>();
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo == null || !repo.Enabled) continue;
                targets.Add(CreateTarget(repo));
            }

            if (targets.Count == 0)
            {
                UpdateStatusBar();
                return;
            }

            EnqueueChecks(targets);
        }

        private void RefreshRepo(RepoConfig repo)
        {
            if (repo == null) return;
            if (_activeCheck != null && _activeCheck.RepoId == repo.Id) return;
            if (_queuedRepoIds.Contains(repo.Id)) return;

            List<CheckTarget> targets = new List<CheckTarget>();
            targets.Add(CreateTarget(repo));
            EnqueueChecks(targets);
        }

        private bool IsRepoBusy(string repoId)
        {
            return (_activeCheck != null && _activeCheck.RepoId == repoId) ||
                _queuedRepoIds.Contains(repoId);
        }

        /// <summary>
        /// 将仓库加入更新队列。已有检查在跑时不会阻塞，新的仓库会显示“在更新队列中”，
        /// 等当前仓库结束后按顺序逐个检查。
        /// </summary>
        private void EnqueueChecks(List<CheckTarget> targets)
        {
            if (targets == null || targets.Count == 0) return;

            bool added = false;
            foreach (CheckTarget target in targets)
            {
                if (target == null || string.IsNullOrEmpty(target.RepoId)) continue;
                if (_activeCheck != null && _activeCheck.RepoId == target.RepoId) continue;
                if (_queuedRepoIds.Contains(target.RepoId)) continue;
                _checkQueue.Enqueue(target);
                _queuedRepoIds.Add(target.RepoId);
                added = true;
            }

            if (!added)
            {
                UpdateAllChrome();
                return;
            }

            bool wasIdle = !_checking;
            if (wasIdle)
            {
                _batchUpdates.Clear();
                _batchErrors.Clear();
                _orderDirty = false;
            }

            _checking = true;
            _startupCheckAll = false;
            _checkingCount = (_activeCheck != null ? 1 : 0) + _checkQueue.Count;
            UpdateCardCheckStates();
            UpdateHeader();
            UpdateStatusBar();
            UpdateTray();

            if (wasIdle) StartNextCheck();
        }

        private void StartNextCheck()
        {
            if (_activeCheck != null || _exiting) return;
            if (_checkQueue.Count == 0)
            {
                CompleteCheckSession();
                return;
            }

            _activeCheck = _checkQueue.Dequeue();
            _queuedRepoIds.Remove(_activeCheck.RepoId);
            _checking = true;
            _checkingCount = 1 + _checkQueue.Count;
            UpdateCardCheckStates();
            UpdateHeader();
            UpdateStatusBar();
            UpdateTray();

            CheckTarget target = _activeCheck;
            AppSettings settings = _config.Settings.Clone();
            string token = _config.GithubToken;

            ThreadPool.QueueUserWorkItem(delegate
            {
                CheckSummary summary;
                try
                {
                    summary = CheckRunner.Run(new CheckTarget[] { target }, settings, token);
                }
                catch (Exception ex)
                {
                    Log.Error("检查更新时发生异常", ex);
                    summary = new CheckSummary();
                }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || Disposing) return;
                        FinishRepoCheck(target, summary);
                    });
                }
                catch
                {
                }
            });
        }

        private void FinishRepoCheck(CheckTarget target, CheckSummary summary)
        {
            if (summary == null) summary = new CheckSummary();
            if (summary.RateRemaining >= 0)
            {
                _apiLimit = summary.RateLimit;
                _apiRemaining = summary.RateRemaining;
                _apiResetUnix = summary.RateResetUnix;
            }

            string orderBefore = GetOrderSignature();
            RepoConfig checkedRepo = null;

            foreach (RepoCheckOutcome outcome in summary.Outcomes)
            {
                RepoConfig repo = FindRepo(outcome.RepoId);
                if (repo == null) continue;

                // 仓库可能在检查期间被编辑；旧 owner/repo 的结果直接丢弃。
                if (!string.Equals(repo.Owner, outcome.Owner, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(repo.Repo, outcome.Repo, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string previousStatus = repo.LastStatus;
                bool isNew = ApplyOutcome(repo, outcome);
                if (isNew && repo.Notify && repo.Enabled && !_batchUpdates.Contains(repo))
                {
                    _batchUpdates.Add(repo);
                }
                if (repo.LastStatus == "error" && previousStatus != "error" && repo.Enabled &&
                    !_batchErrors.Contains(repo))
                {
                    _batchErrors.Add(repo);
                }
                checkedRepo = repo;
            }

            if (!string.Equals(GetOrderSignature(), orderBefore, StringComparison.Ordinal))
            {
                _orderDirty = true;
            }

            if (checkedRepo != null)
            {
                ConfigStore.Save(_config);
            }

            _activeCheck = null;
            _checking = _checkQueue.Count > 0;
            _checkingCount = _checkQueue.Count;
            UpdateCardCheckStates();
            UpdateHeader();
            UpdateStatusBar();
            UpdateTray();

            if (_checkQueue.Count > 0)
            {
                StartNextCheck();
                return;
            }

            CompleteCheckSession();
        }

        private void CompleteCheckSession()
        {
            _activeCheck = null;
            _checking = false;
            _checkingCount = 0;
            _lastCheckAt = DateTime.Now;

            ConfigStore.Save(_config);
            if (_orderDirty)
            {
                _orderDirty = false;
                RebuildCards();
            }
            else
            {
                UpdateCardCheckStates();
                UpdateAllChrome();
            }

            ShowCheckResultBalloon(_batchUpdates, _batchErrors);
            _batchUpdates.Clear();
            _batchErrors.Clear();

            if (_paused)
            {
                _nextCheckAt = DateTime.MinValue;
            }
            else
            {
                ScheduleNext();
            }
            UpdateStatusBar();

            if (_checkOnFinish && !_exiting)
            {
                _checkOnFinish = false;
                StartCheck(true);
            }
        }

        private void UpdateCardCheckStates()
        {
            foreach (RepoCard card in _cards.Values)
            {
                RepoConfig repo = card.Repo;
                bool checking = _activeCheck != null && _activeCheck.RepoId == repo.Id;
                bool queued = _queuedRepoIds.Contains(repo.Id);
                ApplyCardSchedule(card, repo);
                card.RefreshEnabled = !checking && !queued;
                card.SetCheckState(checking, queued);
            }
        }

        private void UpdateCardCountdowns()
        {
            DateTime now = DateTime.Now;
            foreach (RepoCard card in _cards.Values)
            {
                card.UpdateCountdown(now);
            }
        }

        private void ApplyCardSchedule(RepoCard card, RepoConfig repo)
        {
            if (card == null || repo == null) return;
            DateTime lastSuccess = DateTime.MinValue;
            DateTime utc;
            if (TimeText.TryParseUtc(repo.LastSuccessAt, out utc))
            {
                lastSuccess = utc.ToLocalTime();
            }
            card.SetSchedule(lastSuccess, GetRepoDueAt(repo), true);
        }

        private void RemoveQueuedRepo(string repoId)
        {
            if (string.IsNullOrEmpty(repoId) || !_queuedRepoIds.Contains(repoId)) return;

            _queuedRepoIds.Remove(repoId);
            List<CheckTarget> kept = new List<CheckTarget>();
            while (_checkQueue.Count > 0)
            {
                CheckTarget target = _checkQueue.Dequeue();
                if (target.RepoId != repoId) kept.Add(target);
            }
            foreach (CheckTarget target in kept)
            {
                _checkQueue.Enqueue(target);
            }

            _checkingCount = (_activeCheck != null ? 1 : 0) + _checkQueue.Count;
            _checking = _activeCheck != null || _checkQueue.Count > 0;
            UpdateCardCheckStates();
            UpdateHeader();
            UpdateStatusBar();
            UpdateTray();
        }

        private bool ApplyOutcome(RepoConfig repo, RepoCheckOutcome outcome)
        {
            repo.LastCheckedAt = outcome.CheckedAtUtc.ToString("o");
            ReleaseLookupResult result = outcome.Result;

            if (result == null)
            {
                repo.LastStatus = "error";
                repo.LastError = L10n.T("common.unknownError");
                return false;
            }

            if (!result.Success)
            {
                repo.LastStatus = "error";
                repo.LastError = string.IsNullOrEmpty(result.Error) ? L10n.T("common.checkFailed") : result.Error;
                return false;
            }

            repo.LastError = "";
            repo.LastSuccessAt = outcome.CheckedAtUtc.ToString("o");

            if (result.NoRelease || result.Release == null)
            {
                repo.LatestReleaseId = 0;
                repo.LatestTag = "";
                repo.LatestName = "";
                repo.LatestUrl = "";
                repo.LatestPublishedAt = "";
                if (!repo.BaselineInitialized)
                {
                    repo.BaselineInitialized = true;
                    repo.SeenReleaseId = 0;
                }
                ClearUnread(repo);
                repo.LastStatus = "no-release";
                return false;
            }

            ReleaseInfo release = result.Release;
            bool firstCheck = !repo.BaselineInitialized;
            bool hasNewRelease = !firstCheck && repo.SeenReleaseId != release.Id;

            repo.LatestReleaseId = release.Id;
            repo.LatestTag = release.TagName ?? "";
            repo.LatestName = string.IsNullOrEmpty(release.Name) ? repo.LatestTag : release.Name;
            repo.LatestUrl = release.HtmlUrl ?? "";
            repo.LatestPublishedAt = release.PublishedAt ?? "";

            if (firstCheck)
            {
                repo.BaselineInitialized = true;
                repo.SeenReleaseId = release.Id;
                repo.LastStatus = repo.HasUnread ? "new" : "baseline";
                return false;
            }

            if (hasNewRelease)
            {
                repo.SeenReleaseId = release.Id;
                repo.UnreadReleaseId = release.Id;
                repo.UnreadTag = repo.LatestTag;
                repo.UnreadName = repo.LatestName;
                repo.UnreadUrl = repo.LatestUrl;
                repo.LastStatus = "new";
                return true;
            }

            repo.LastStatus = repo.HasUnread ? "new" : "uptodate";
            return false;
        }

        private void ShowCheckResultBalloon(List<RepoConfig> updates, List<RepoConfig> newErrors)
        {
            _balloonRepoIds.Clear();

            if (updates.Count == 1)
            {
                RepoConfig repo = updates[0];
                _balloonRepoIds.Add(repo.Id);
                string title = L10n.F("main.updateTitle", repo.Name);
                string tag = string.IsNullOrEmpty(repo.UnreadTag) ? L10n.T("main.newVersion") : repo.UnreadTag;
                string text = L10n.F("main.updateText", tag);
                _tray.ShowBalloonTip(10000, title, text, ToolTipIcon.Info);
                return;
            }

            if (updates.Count > 1)
            {
                List<string> labels = new List<string>();
                for (int i = 0; i < updates.Count && i < 3; i++)
                {
                    labels.Add(updates[i].Name + " " + updates[i].UnreadTag);
                }
                if (updates.Count > 3) labels.Add(L10n.F("main.multiEllipsis", updates.Count));
                string title = L10n.F("main.multiTitle", updates.Count);
                string text = L10n.F("main.multiText", string.Join(L10n.T("main.listSeparator"), labels.ToArray()));
                _tray.ShowBalloonTip(10000, title, CutText(text, 240), ToolTipIcon.Info);
                return;
            }

            if (_config.Settings.NotifyOnError && newErrors.Count > 0)
            {
                string text;
                if (newErrors.Count == 1)
                {
                    text = L10n.F("main.errorOne", newErrors[0].Name, L10n.T("card.checkFailedShort"));
                }
                else
                {
                    text = L10n.F("main.errorMany", newErrors.Count);
                }
                _tray.ShowBalloonTip(8000, L10n.T("main.errorTitle"), CutText(text, 240), ToolTipIcon.Warning);
            }
        }

        private void OnBalloonTipClicked()
        {
            if (_balloonRepoIds.Count == 1)
            {
                RepoConfig repo = FindRepo(_balloonRepoIds[0]);
                _balloonRepoIds.Clear();
                if (repo != null && !string.IsNullOrEmpty(repo.UnreadUrl))
                {
                    OpenUrl(repo.UnreadUrl);
                    ClearUnread(repo);
                    ConfigStore.Save(_config);
                    RefreshRepoCard(repo);
                    UpdateAllChrome();
                    return;
                }
            }
            _balloonRepoIds.Clear();
            ShowMainWindow();
        }

        private void OnCardActionRequested(RepoCard card, RepoCardAction action)
        {
            if (card == null) return;
            RepoConfig repo = card.Repo;
            switch (action)
            {
                case RepoCardAction.Refresh:
                    RefreshRepo(repo);
                    break;
                case RepoCardAction.OpenRelease:
                    OpenRelease(repo);
                    break;
                case RepoCardAction.OpenReleases:
                    OpenUrl(repo.ReleasesUrl);
                    break;
                case RepoCardAction.OpenRepository:
                    OpenUrl(repo.RepoUrl);
                    break;
                case RepoCardAction.MarkRead:
                    MarkRead(repo);
                    break;
                case RepoCardAction.Edit:
                    EditRepo(repo);
                    break;
                case RepoCardAction.Delete:
                    DeleteRepo(repo);
                    break;
            }
        }

        private void OnCardToggleChanged(object sender, EventArgs e)
        {
            RepoCard card = sender as RepoCard;
            if (card == null) return;
            card.Repo.Enabled = card.SwitchChecked;
            if (!card.Repo.Enabled)
            {
                RemoveQueuedRepo(card.Repo.Id);
            }
            ConfigStore.Save(_config);
            ApplyCardSchedule(card, card.Repo);
            card.RefreshView();
            UpdateAllChrome();
        }

        private void OpenRelease(RepoConfig repo)
        {
            if (string.IsNullOrEmpty(repo.LatestUrl)) return;
            OpenUrl(repo.LatestUrl);
            if (repo.HasUnread)
            {
                ClearUnread(repo);
                ConfigStore.Save(_config);
                RefreshRepoCard(repo);
                UpdateAllChrome();
            }
        }

        private void MarkRead(RepoConfig repo)
        {
            if (!repo.HasUnread) return;
            ClearUnread(repo);
            ConfigStore.Save(_config);
            RefreshRepoCard(repo);
            UpdateAllChrome();
        }

        private void MarkAllRead()
        {
            bool changed = false;
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo == null || !repo.HasUnread) continue;
                ClearUnread(repo);
                changed = true;
            }
            if (!changed) return;

            ConfigStore.Save(_config);
            foreach (RepoCard card in _cards.Values)
            {
                card.RefreshView();
            }
            UpdateAllChrome();
        }

        private void ClearUnread(RepoConfig repo)
        {
            repo.UnreadReleaseId = 0;
            repo.UnreadTag = "";
            repo.UnreadName = "";
            repo.UnreadUrl = "";
            if (repo.LastStatus == "new")
            {
                repo.LastStatus = string.IsNullOrEmpty(repo.LatestTag) ? "" : "uptodate";
            }
        }

        private void RefreshRepoCard(RepoConfig repo)
        {
            RepoCard card;
            if (_cards.TryGetValue(repo.Id, out card))
            {
                card.RefreshView();
            }
        }

        private void AddRepo()
        {
            using (AddRepoForm dialog = new AddRepoForm(_config, null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                RepoConfig repo = new RepoConfig();
                repo.Id = Guid.NewGuid().ToString("N");
                repo.Name = dialog.ResultName;
                repo.Owner = dialog.ResultOwner;
                repo.Repo = dialog.ResultRepo;
                repo.IncludePrerelease = dialog.ResultIncludePrerelease;
                repo.Notify = dialog.ResultNotify;
                repo.IntervalMinutes = dialog.ResultIntervalMinutes;
                repo.Enabled = true;
                repo.BaselineInitialized = false;
                repo.LastStatus = "";

                _config.Repos.Add(repo);
                ConfigStore.Save(_config);
                RebuildCards();
                StartCheckOrDefer();
            }
        }

        private void ExportRepoList()
        {
            if (_config.Repos.Count == 0)
            {
                MessageBox.Show(this, L10n.T("main.exportEmpty"), L10n.T("main.exportTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = L10n.T("main.exportTitle");
                dialog.Filter = L10n.T("main.jsonFilter");
                dialog.DefaultExt = "json";
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                dialog.FileName = ConfigTransfer.DefaultFileName;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    ConfigTransfer.Export(dialog.FileName, _config.Repos,
                        _config.Settings.IntervalMinutes);
                    Log.Info("导出仓库列表: " + dialog.FileName);
                    MessageBox.Show(this,
                        L10n.F("main.exportDone", _config.Repos.Count, dialog.FileName),
                        L10n.T("main.exportTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    Log.Error("导出仓库列表失败", ex);
                    MessageBox.Show(this, L10n.F("main.exportFailed", ex.Message),
                        L10n.T("main.exportTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ImportRepoList()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = L10n.T("main.importTitle");
                dialog.Filter = L10n.T("main.jsonFilter");
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                dialog.FileName = ConfigTransfer.DefaultFileName;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    ConfigImportResult result = ConfigTransfer.Import(dialog.FileName, _config);
                    if (result.Added > 0 || result.DefaultIntervalChanged)
                    {
                        ConfigStore.Save(_config);
                        if (result.Added > 0)
                        {
                            RebuildCards();
                        }
                        else
                        {
                            UpdateAllChrome();
                        }
                        if (_paused)
                        {
                            _nextCheckAt = DateTime.MinValue;
                        }
                        else
                        {
                            ScheduleNext();
                        }
                        if (result.Added > 0)
                        {
                            StartCheckOrDefer();
                        }
                    }

                    Log.Info(string.Format("导入仓库列表: {0}，新增 {1}，重复 {2}，无效 {3}",
                        dialog.FileName, result.Added, result.Duplicates, result.Invalid));
                    string message = result.Added == 0 && result.Duplicates == 0 && result.Invalid == 0
                        ? L10n.T("main.importNothing")
                        : L10n.F("main.importDone", result.Added, result.Duplicates, result.Invalid);
                    MessageBox.Show(this, message, L10n.T("main.importTitle"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    Log.Error("导入仓库列表失败", ex);
                    MessageBox.Show(this, L10n.F("main.importFailed", ex.Message),
                        L10n.T("main.importTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void EditRepo(RepoConfig repo)
        {
            using (AddRepoForm dialog = new AddRepoForm(_config, repo))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                string oldSlug = repo.Owner + "/" + repo.Repo;
                string newSlug = dialog.ResultOwner + "/" + dialog.ResultRepo;
                bool slugChanged = !string.Equals(oldSlug, newSlug, StringComparison.OrdinalIgnoreCase);

                repo.Name = dialog.ResultName;
                repo.Owner = dialog.ResultOwner;
                repo.Repo = dialog.ResultRepo;
                repo.IncludePrerelease = dialog.ResultIncludePrerelease;
                repo.Notify = dialog.ResultNotify;
                repo.IntervalMinutes = dialog.ResultIntervalMinutes;

                if (slugChanged)
                {
                    repo.ResetTracking();
                }

                RemoveQueuedRepo(repo.Id);
                ConfigStore.Save(_config);
                RebuildCards();
                StartCheckOrDefer();
            }
        }

        private void DeleteRepo(RepoConfig repo)
        {
            string message = L10n.F("main.deleteMessage", repo.Name);
            if (MessageBox.Show(this, message, L10n.T("main.deleteTitle"), MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            RemoveQueuedRepo(repo.Id);
            _config.Repos.Remove(repo);
            ConfigStore.Save(_config);
            RebuildCards();
        }

        private void StartCheckOrDefer()
        {
            if (_checking)
            {
                _checkOnFinish = true;
                return;
            }
            StartCheck(true);
        }

        private void OpenSettings()
        {
            using (SettingsForm dialog = new SettingsForm(_config))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                _config.Settings = dialog.ResultSettings;
                _config.GithubToken = dialog.ResultToken;
                ConfigStore.Save(_config);

                if (!_suppressAutoStart)
                {
                    StartupManager.Apply(_config.Settings.AutoStart);
                }

                if (!_paused)
                {
                    ScheduleNext();
                }
                UpdateAllChrome();
            }
        }

        private void TogglePause()
        {
            _paused = !_paused;
            if (!_paused)
            {
                _nextCheckAt = DateTime.Now.AddSeconds(1);
            }
            UpdateAllChrome();
        }

        private void ShowMainWindow()
        {
            if (IsDisposed || Disposing) return;
            bool wasHidden = !Visible;
            ShowInTaskbar = true;
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Show();
            Activate();
            LayoutHeaderButtons();
            try
            {
                NativeMethods.SetForegroundWindow(Handle);
            }
            catch
            {
            }

            if (wasHidden)
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!IsDisposed && !Disposing) ResetListScroll();
                });
            }
        }

        private void HideToTray(bool showTip)
        {
            Hide();
            ShowInTaskbar = false;
            if (showTip && !_config.Settings.CloseToTrayTipShown)
            {
                _balloonRepoIds.Clear();
                _tray.ShowBalloonTip(6000, L10n.T("main.minimizedTitle"),
                    L10n.T("main.minimizedText"), ToolTipIcon.Info);
                _config.Settings.CloseToTrayTipShown = true;
                ConfigStore.Save(_config);
            }
        }

        private void ExitApplication()
        {
            _exiting = true;
            Close();
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            Log.Info("关闭主窗口: reason=" + e.CloseReason + ", closeToTray=" + _config.Settings.CloseToTray +
                     ", exiting=" + _exiting);
            if (!_exiting && _config.Settings.CloseToTray &&
                e.CloseReason != CloseReason.WindowsShutDown &&
                e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }

            _exiting = true;
            _timer.Stop();
            ConfigStore.Save(_config);
            if (_tray != null)
            {
                _tray.Visible = false;
            }
        }

        private int EnabledRepoCount()
        {
            int count = 0;
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo.Enabled) count++;
            }
            return count;
        }

        private int EnabledUnreadCount()
        {
            int count = 0;
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo.Enabled && repo.HasUnread) count++;
            }
            return count;
        }

        private bool HasAnyError()
        {
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo.Enabled && repo.LastStatus == "error") return true;
            }
            return false;
        }

        private RepoConfig FindRepo(string id)
        {
            foreach (RepoConfig repo in _config.Repos)
            {
                if (repo.Id == id) return repo;
            }
            return null;
        }

        private static string CutText(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length <= maxLength) return text;
            return text.Substring(0, maxLength - 3) + "...";
        }

        private static void OpenUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("打开链接失败: " + url, ex);
            }
        }

        private sealed class SearchFocusFilter : IMessageFilter
        {
            private readonly MainForm _form;
            private readonly TextBox _box;

            public SearchFocusFilter(MainForm form, TextBox box)
            {
                _form = form;
                _box = box;
            }

            public bool PreFilterMessage(ref Message m)
            {
                // 左键、右键、中键或拖动标题栏时，只要点在搜索框外就立即失焦。
                if (m.Msg != 0x0201 && m.Msg != 0x0204 && m.Msg != 0x0207 && m.Msg != 0x00A1)
                {
                    return false;
                }
                if (_box == null || _box.IsDisposed || !_box.Focused) return false;

                try
                {
                    Rectangle bounds = _box.RectangleToScreen(_box.ClientRectangle);
                    if (bounds.Contains(Cursor.Position)) return false;
                    if (_form != null && !_form.IsDisposed)
                    {
                        _form.BeginInvoke((MethodInvoker)delegate
                        {
                            if (!_box.IsDisposed && _box.Focused)
                            {
                                _form.ActiveControl = null;
                            }
                        });
                    }
                }
                catch
                {
                }
                return false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_searchFocusFilter != null)
                {
                    Application.RemoveMessageFilter(_searchFocusFilter);
                    _searchFocusFilter = null;
                }
                if (_timer != null) _timer.Dispose();
                if (_tray != null) _tray.Dispose();
                if (_trayMenu != null) _trayMenu.Dispose();
                if (_sortMenu != null) _sortMenu.Dispose();
                if (_toolTip != null) _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
