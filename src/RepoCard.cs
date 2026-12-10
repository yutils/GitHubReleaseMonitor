using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitHubReleaseMonitor
{
    public enum RepoCardAction
    {
        Refresh,
        OpenRelease,
        OpenReleases,
        OpenRepository,
        Edit,
        Delete,
        MarkRead
    }

    public sealed class RepoCard : Panel
    {
        private readonly RepoConfig _repo;
        private readonly Label _nameLabel;
        private readonly Label _slugLabel;
        private readonly Label _metaLabel;
        private readonly Label _scheduleLabel;
        private readonly Pill _versionPill;
        private readonly Pill _newPill;
        private readonly RoundedButton _openButton;
        private readonly RoundedButton _moreButton;
        private readonly ToggleSwitch _enabledSwitch;
        private readonly ToolTip _toolTip;
        private readonly ContextMenuStrip _menu;

        private bool _updatingSwitch;
        private bool _refreshEnabled = true;
        private bool _checking;
        private bool _queued;
        private bool _hasSchedule;
        private DateTime _lastSuccessLocal = DateTime.MinValue;
        private DateTime _nextDueLocal = DateTime.MinValue;
        private System.Windows.Forms.Timer _menuRetryTimer;
        private Point _menuRetryPoint;

        public RepoCard(RepoConfig repo)
        {
            _repo = repo;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = Theme.S(124);

            _nameLabel = new Label();
            _nameLabel.AutoSize = false;
            _nameLabel.AutoEllipsis = true;
            _nameLabel.BackColor = Color.White;
            _nameLabel.Font = Theme.Ui(10.5F, FontStyle.Bold);
            _nameLabel.ForeColor = Theme.Text;

            _slugLabel = new Label();
            _slugLabel.AutoSize = false;
            _slugLabel.AutoEllipsis = true;
            _slugLabel.BackColor = Color.White;
            _slugLabel.Font = Theme.Ui(8.5F);
            _slugLabel.ForeColor = Theme.Accent;
            _slugLabel.Cursor = Cursors.Hand;
            _slugLabel.Click += delegate { Raise(RepoCardAction.OpenRepository); };

            _metaLabel = new Label();
            _metaLabel.AutoSize = false;
            _metaLabel.AutoEllipsis = true;
            _metaLabel.BackColor = Color.White;
            _metaLabel.Font = Theme.Ui(8.5F);
            _metaLabel.ForeColor = Theme.Muted;

            _scheduleLabel = new Label();
            _scheduleLabel.AutoSize = false;
            _scheduleLabel.AutoEllipsis = true;
            _scheduleLabel.BackColor = Color.White;
            _scheduleLabel.Font = Theme.Ui(8F);
            _scheduleLabel.ForeColor = Theme.Faint;

            _versionPill = new Pill();
            _versionPill.Height = Theme.S(21);
            _versionPill.Font = Theme.Ui(8F, FontStyle.Bold);
            _versionPill.Click += delegate
            {
                if (!string.IsNullOrEmpty(_repo.LatestUrl))
                {
                    Raise(RepoCardAction.OpenRelease);
                }
            };

            _newPill = new Pill();
            _newPill.Text = "NEW";
            _newPill.Font = Theme.Ui(7.5F, FontStyle.Bold);
            _newPill.Height = Theme.S(20);
            _newPill.FillColor = Theme.OrangeSoft;
            _newPill.PillTextColor = Theme.Orange;
            _newPill.PillBorderColor = ColorTranslator.FromHtml("#FFD8B5");

            _openButton = new RoundedButton();
            _openButton.Kind = ButtonKind.Secondary;
            _openButton.Size = Theme.S(64, 30);
            _openButton.SurfaceColor = Color.White;
            _openButton.Click += delegate { Raise(RepoCardAction.OpenRelease); };

            _moreButton = new RoundedButton();
            _moreButton.Text = "⋯";
            _moreButton.Font = Theme.Ui(11F);
            _moreButton.Kind = ButtonKind.Ghost;
            _moreButton.Size = Theme.S(30, 30);
            _moreButton.SurfaceColor = Color.White;
            _moreButton.Click += delegate { ShowMenu(); };

            _enabledSwitch = new ToggleSwitch();
            _enabledSwitch.Size = Theme.S(76, 24);
            _enabledSwitch.Checked = repo.Enabled;
            _enabledSwitch.CheckedChanged += delegate
            {
                if (_updatingSwitch) return;
                if (ToggleChanged != null) ToggleChanged(this, EventArgs.Empty);
            };

            _toolTip = new ToolTip();

            _menu = new ContextMenuStrip();
            _menu.Font = Theme.Ui(9F);
            _menu.ShowImageMargin = false;
            _menu.Opening += delegate { BuildMenu(); };

            Controls.Add(_nameLabel);
            Controls.Add(_slugLabel);
            Controls.Add(_metaLabel);
            Controls.Add(_scheduleLabel);
            Controls.Add(_versionPill);
            Controls.Add(_newPill);
            Controls.Add(_openButton);
            Controls.Add(_moreButton);
            Controls.Add(_enabledSwitch);

            // Right-clicking anywhere on the card opens the same menu as the
            // three-dot button. Left-clicking the row itself intentionally does
            // nothing; only the Open button and the slug open GitHub.
            //
            // Handle right-click explicitly instead of assigning ContextMenuStrip
            // to every child. In an AutoScroll panel, WinForms can swallow the
            // first right-click after a mouse-wheel scroll, so the menu needed a
            // second click. MouseUp is reliable and works on every child control.
            WireContextMenu(this);
            foreach (Control child in Controls)
            {
                WireContextMenu(child);
            }

            RefreshView();
        }

        public event Action<RepoCard, RepoCardAction> ActionRequested;
        public event EventHandler ToggleChanged;

        public RepoConfig Repo
        {
            get { return _repo; }
        }

        public bool SwitchChecked
        {
            get { return _enabledSwitch.Checked; }
        }

        public bool RefreshEnabled
        {
            get { return _refreshEnabled; }
            set { _refreshEnabled = value; }
        }

        public void RefreshView()
        {
            _updatingSwitch = true;
            _enabledSwitch.Checked = _repo.Enabled;
            _updatingSwitch = false;

            _enabledSwitch.Text = L10n.T("card.monitor");
            _enabledSwitch.Width = Theme.S(L10n.IsEnglish ? 88 : 76);
            _enabledSwitch.AccessibleName = L10n.T("card.monitorAccessible");
            _openButton.AccessibleName = L10n.T("card.openAccessible");
            _moreButton.AccessibleName = L10n.T("card.moreActions");

            _toolTip.SetToolTip(_openButton, L10n.T("card.openTooltip"));
            _toolTip.SetToolTip(_moreButton, L10n.T("card.moreTooltip"));
            _toolTip.SetToolTip(_enabledSwitch, L10n.T("card.monitorTooltip"));

            string displayName = string.IsNullOrEmpty(_repo.Name) ? _repo.Repo : _repo.Name;
            _nameLabel.Text = displayName;
            _slugLabel.Text = _repo.Slug;
            _toolTip.SetToolTip(_slugLabel, _repo.RepoUrl);

            bool hasTag = !string.IsNullOrEmpty(_repo.LatestTag);
            bool unread = _repo.Enabled && _repo.HasUnread;
            _newPill.Visible = unread;
            _newPill.Left = 0;

            _versionPill.Visible = hasTag;
            _versionPill.Text = hasTag ? _repo.LatestTag : "";
            _versionPill.FillColor = Theme.SoftGray;
            _versionPill.PillTextColor = ColorTranslator.FromHtml("#57606A");

            _nameLabel.ForeColor = _repo.Enabled ? Theme.Text : Theme.Muted;
            _slugLabel.ForeColor = _repo.Enabled ? Theme.Accent : Theme.Faint;
            _newPill.FillColor = Theme.OrangeSoft;
            _newPill.PillTextColor = Theme.Orange;

            string publishedPart = "";
            DateTime publishedUtc;
            if (hasTag && TimeText.TryParseUtc(_repo.LatestPublishedAt, out publishedUtc))
            {
                publishedPart = L10n.F("card.published", TimeText.Relative(publishedUtc));
            }

            string statusPart;
            Color metaColor = Theme.Muted;

            if (!_repo.Enabled)
            {
                statusPart = L10n.T("common.paused");
                metaColor = Theme.Faint;
            }
            else if (_checking)
            {
                statusPart = L10n.T("card.checking");
                metaColor = Theme.Accent;
            }
            else if (_queued)
            {
                statusPart = L10n.T("card.queued");
                metaColor = Theme.Accent;
            }
            else if (_repo.LastStatus == "error")
            {
                statusPart = L10n.T("card.checkFailedShort");
                metaColor = Theme.Red;
            }
            else if (unread)
            {
                statusPart = L10n.T("common.updateAvailable");
                metaColor = Theme.Orange;
            }
            else if (_repo.LastStatus == "uptodate")
            {
                statusPart = L10n.T("common.upToDate");
                metaColor = Theme.Green;
            }
            else if (_repo.LastStatus == "baseline")
            {
                statusPart = L10n.T("common.synced");
                metaColor = Theme.Muted;
            }
            else if (_repo.LastStatus == "no-release")
            {
                statusPart = L10n.T("common.noRelease");
                metaColor = Theme.Muted;
            }
            else
            {
                statusPart = L10n.T("common.waitingFirstCheck");
                metaColor = Theme.Muted;
            }

            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(publishedPart)) parts.Add(publishedPart);
            parts.Add(statusPart);
            _metaLabel.Text = string.Join(" · ", parts.ToArray());
            _metaLabel.ForeColor = metaColor;
            string metaTip = _metaLabel.Text;
            if (_repo.LastStatus == "error" && !string.IsNullOrEmpty(_repo.LastError))
            {
                metaTip = L10n.F("card.error", _repo.LastError);
            }
            _toolTip.SetToolTip(_metaLabel, metaTip);
            _toolTip.SetToolTip(_nameLabel, displayName);

            _openButton.Enabled = !string.IsNullOrEmpty(_repo.LatestUrl);
            _openButton.Kind = unread ? ButtonKind.Primary : ButtonKind.Secondary;
            _openButton.Text = L10n.T("card.open");
            _toolTip.SetToolTip(_versionPill,
                hasTag
                    ? _repo.LatestName + " (" + _repo.LatestTag + ")\r\n" + L10n.T("card.versionOpenHint")
                    : L10n.T("common.versionUnknown"));
            _versionPill.Cursor = hasTag ? Cursors.Hand : Cursors.Default;

            LayoutChildren();
            Invalidate();
            UpdateScheduleText(DateTime.Now);
        }

        public void SetCheckState(bool checking, bool queued)
        {
            if (_checking == checking && _queued == queued) return;
            _checking = checking;
            _queued = queued;
            RefreshView();
        }

        public void SetSchedule(DateTime lastSuccessLocal, DateTime nextDueLocal, bool hasSchedule)
        {
            _lastSuccessLocal = lastSuccessLocal;
            _nextDueLocal = nextDueLocal;
            _hasSchedule = hasSchedule;
            UpdateScheduleText(DateTime.Now);
        }

        public void UpdateCountdown(DateTime now)
        {
            UpdateScheduleText(now);
        }

        private void UpdateScheduleText(DateTime now)
        {
            if (_scheduleLabel == null) return;

            string last = _lastSuccessLocal == DateTime.MinValue
                ? L10n.T("card.lastSuccessNever")
                : L10n.F("card.lastSuccess", FormatStamp(_lastSuccessLocal));

            string next;
            if (!_repo.Enabled)
            {
                next = L10n.T("common.paused");
            }
            else if (!_hasSchedule)
            {
                next = L10n.T("card.nextRefreshUnknown");
            }
            else
            {
                TimeSpan left = _nextDueLocal - now;
                string countdown = left.TotalSeconds <= 0
                    ? L10n.T("time.dueNow")
                    : TimeText.CountdownClock(left);
                next = L10n.F("card.nextRefresh", countdown);
            }

            string text = last + " · " + next;
            if (_scheduleLabel.Text != text) _scheduleLabel.Text = text;
            _toolTip.SetToolTip(_scheduleLabel, text);
        }

        private static string FormatStamp(DateTime local)
        {
            return local.Date == DateTime.Today
                ? local.ToString("HH:mm")
                : local.ToString("MM-dd HH:mm");
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_openButton == null || _moreButton == null || _enabledSwitch == null ||
                _nameLabel == null || _slugLabel == null || _metaLabel == null ||
                _scheduleLabel == null || _newPill == null || _versionPill == null)
            {
                return;
            }

            int right = Width - Theme.S(20);
            _openButton.SetBounds(right - _openButton.Width, Theme.S(17),
                _openButton.Width, _openButton.Height);
            _moreButton.SetBounds(_openButton.Left - Theme.S(8) - _moreButton.Width, Theme.S(17),
                _moreButton.Width, _moreButton.Height);
            _enabledSwitch.SetBounds(right - _enabledSwitch.Width, Theme.S(65),
                _enabledSwitch.Width, _enabledSwitch.Height);

            int actionsLeft = _moreButton.Left;
            int nameWidth;
            if (_newPill.Visible)
            {
                _newPill.SetBounds(actionsLeft - Theme.S(10) - _newPill.Width, Theme.S(19),
                    _newPill.Width, _newPill.Height);
                nameWidth = _newPill.Left - Theme.S(10) - Theme.S(20);
            }
            else
            {
                nameWidth = actionsLeft - Theme.S(20) - Theme.S(16);
            }
            _nameLabel.SetBounds(Theme.S(20), Theme.S(15), Math.Max(Theme.S(80), nameWidth),
                Theme.S(25));

            // Only the address text itself opens GitHub. The label used to span
            // the whole row, so clicking the middle of the card accidentally
            // opened the repository. Keep the clickable area within the left
            // third and shrink it to the actual text width.
            int slugMaxWidth = Math.Max(Theme.S(60), Width / 3 - Theme.S(20));
            int slugTextWidth = TextRenderer.MeasureText(_slugLabel.Text, _slugLabel.Font).Width +
                Theme.S(6);
            int slugWidth = Math.Min(slugMaxWidth, Math.Max(Theme.S(60), slugTextWidth));
            _slugLabel.SetBounds(Theme.S(20), Theme.S(41), slugWidth, Theme.S(19));

            int metaLeft = Theme.S(20);
            if (_versionPill.Visible)
            {
                _versionPill.SetBounds(Theme.S(20), Theme.S(67), _versionPill.Width,
                    _versionPill.Height);
                metaLeft = _versionPill.Right + Theme.S(10);
            }
            _metaLabel.SetBounds(metaLeft, Theme.S(68),
                Math.Max(Theme.S(80), _enabledSwitch.Left - Theme.S(12) - metaLeft), Theme.S(20));
            _scheduleLabel.SetBounds(Theme.S(20), Theme.S(94),
                Math.Max(Theme.S(80), _enabledSwitch.Left - Theme.S(12) - Theme.S(20)),
                Theme.S(16));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundedRect(rect, Theme.S(10)))
            {
                using (SolidBrush brush = new SolidBrush(Color.White))
                {
                    graphics.FillPath(brush, path);
                }
                using (Pen pen = new Pen(Theme.Border))
                {
                    graphics.DrawPath(pen, path);
                }
            }

            if (_repo.Enabled && _repo.HasUnread)
            {
                using (SolidBrush brush = new SolidBrush(Theme.Orange))
                {
                    graphics.FillRectangle(brush, Theme.S(1), Theme.S(22), Theme.S(3),
                        Height - Theme.S(45));
                }
            }
        }

        private void Raise(RepoCardAction action)
        {
            if (ActionRequested != null)
            {
                ActionRequested(this, action);
            }
        }

        private void ShowMenu()
        {
            ShowMenuAt(_moreButton.PointToScreen(
                new Point(0, _moreButton.Height + Theme.S(2))));
        }

        private void ShowMenuAt(Point screenPoint)
        {
            if (IsDisposed) return;

            _menu.Show(this, PointToClient(screenPoint));
            if (_menu.Visible) return;

            // Right after a mouse-wheel scroll, WinForms can swallow the first
            // ContextMenuStrip.Show call. Retry once after the scroll settles.
            _menuRetryPoint = screenPoint;
            if (_menuRetryTimer == null)
            {
                _menuRetryTimer = new System.Windows.Forms.Timer();
                _menuRetryTimer.Interval = 300;
                _menuRetryTimer.Tick += delegate
                {
                    _menuRetryTimer.Stop();
                    if (IsDisposed || _menu.IsDisposed || _menu.Visible) return;
                    _menu.Show(this, PointToClient(_menuRetryPoint));
                };
            }
            _menuRetryTimer.Stop();
            _menuRetryTimer.Start();
        }

        private void WireContextMenu(Control control)
        {
            control.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                Point point = Cursor.Position;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (!IsDisposed) ShowMenuAt(point);
                    });
                }
                catch (InvalidOperationException)
                {
                    ShowMenuAt(point);
                }
            };
        }

        private void BuildMenu()
        {
            while (_menu.Items.Count > 0)
            {
                ToolStripItem old = _menu.Items[0];
                _menu.Items.RemoveAt(0);
                old.Dispose();
            }

            ToolStripMenuItem refresh = new ToolStripMenuItem();
            refresh.Text = _checking
                ? L10n.T("card.checking")
                : (_queued ? L10n.T("card.queued") : L10n.T("card.menuRefresh"));
            refresh.Enabled = _refreshEnabled && !_checking && !_queued;
            refresh.Click += delegate { Raise(RepoCardAction.Refresh); };

            ToolStripMenuItem openReleases = new ToolStripMenuItem(L10n.T("card.menuOpenReleases"));
            openReleases.Click += delegate { Raise(RepoCardAction.OpenReleases); };

            ToolStripMenuItem openRepo = new ToolStripMenuItem(L10n.T("card.menuOpenRepo"));
            openRepo.Click += delegate { Raise(RepoCardAction.OpenRepository); };

            ToolStripMenuItem markRead = new ToolStripMenuItem(L10n.T("card.menuMarkRead"));
            markRead.Enabled = _repo.HasUnread;
            markRead.Click += delegate { Raise(RepoCardAction.MarkRead); };

            ToolStripMenuItem edit = new ToolStripMenuItem(L10n.T("card.menuEdit"));
            edit.Click += delegate { InvokeAfterMenuCloses(RepoCardAction.Edit); };

            ToolStripMenuItem delete = new ToolStripMenuItem(L10n.T("card.menuDelete"));
            delete.ForeColor = Theme.Red;
            delete.Click += delegate { InvokeAfterMenuCloses(RepoCardAction.Delete); };

            _menu.Items.Add(refresh);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(openReleases);
            _menu.Items.Add(openRepo);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(markRead);
            _menu.Items.Add(edit);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(delete);
        }

        /// <summary>
        /// The edit/delete actions rebuild the whole card list. Let the context menu
        /// finish closing first, otherwise its native window can outlive the owner
        /// control and crash the app.
        /// </summary>
        private void InvokeAfterMenuCloses(RepoCardAction action)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!IsDisposed) Raise(action);
                });
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
                Raise(action);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_toolTip != null) _toolTip.Dispose();
                if (_menu != null) _menu.Dispose();
                if (_menuRetryTimer != null) _menuRetryTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
