using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace OmniUninstaller
{
    public class MainForm : Form
    {
        private enum NavPage
        {
            Overview,
            JunkScan,
            Uninstall,
            LargeFiles,
            Settings
        }

        private enum SoftwareFilterMode
        {
            All,
            Desktop,
            HiddenSystem,
            StoreAppx,
            Portable,
            PackageManager,
            Orphaned
        }

        private enum SegmentFilter
        {
            All = 0,
            HasUninstaller = 1,
            NoUninstaller = 2,
            LargeSize = 3
        }

        private class SoftwareCategoryStrip : Control
        {
            public class PillItem
            {
                public SoftwareFilterMode Mode;
                public string Title;
                public int Count;
                public bool IsDanger;
            }

            private readonly List<PillItem> _pills = new List<PillItem>();
            private readonly List<RectangleF> _rects = new List<RectangleF>();
            private SoftwareFilterMode _selected = SoftwareFilterMode.All;
            private int _hoverIdx = -1;

            public event EventHandler<SoftwareFilterMode> SelectedChanged;

            public SoftwareFilterMode SelectedMode
            {
                get { return _selected; }
                set { _selected = value; Invalidate(); }
            }

            public SoftwareCategoryStrip()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.ResizeRedraw, true);
                UpdateStyles();
                Cursor = Cursors.Hand;
            }

            public void SetPills(List<PillItem> pills)
            {
                _pills.Clear();
                if (pills != null) _pills.AddRange(pills);
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int hit = -1;
                for (int i = 0; i < _rects.Count; i++)
                {
                    if (_rects[i].Contains(e.Location)) { hit = i; break; }
                }
                if (hit != _hoverIdx)
                {
                    _hoverIdx = hit;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverIdx = -1;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                for (int i = 0; i < _rects.Count && i < _pills.Count; i++)
                {
                    if (_rects[i].Contains(e.Location))
                    {
                        _selected = _pills[i].Mode;
                        Invalidate();
                        if (SelectedChanged != null)
                            SelectedChanged(this, _selected);
                        return;
                    }
                }
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                ThemePalette pal = DesignTokens.Current;
                float scale = DesignTokens.GetDpiScale(this);
                g.Clear(Parent != null ? Parent.BackColor : pal.WorkspaceBg);

                _rects.Clear();
                float x = 0f;
                float h = 28f * scale;
                float y = (ClientSize.Height - h) / 2f;
                float gap = 6f * scale;
                Font f = DesignTokens.FontCaptionBold;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    for (int i = 0; i < _pills.Count; i++)
                    {
                        PillItem p = _pills[i];
                        string txt = p.Title + " " + p.Count;
                        SizeF sz = g.MeasureString(txt, f);
                        float pw = sz.Width + 16f * scale;
                        if (x + pw > ClientSize.Width) break;

                        RectangleF r = new RectangleF(x, y, pw, h);
                        _rects.Add(r);
                        bool sel = p.Mode == _selected;
                        bool hov = i == _hoverIdx;

                        Color bg = sel
                            ? (p.IsDanger ? pal.DangerSoftFill : pal.AccentSoftFill)
                            : (hov ? pal.BtnGhostHover : pal.CardBg);
                        Color border = sel
                            ? (p.IsDanger ? pal.DangerBorder : Color.FromArgb(110, pal.Accent))
                            : pal.Hairline;
                        Color fg = sel
                            ? (p.IsDanger ? pal.Danger : pal.Accent)
                            : (p.IsDanger && p.Count > 0 ? pal.Danger : pal.TextSecondary);

                        using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 7f * scale))
                        using (SolidBrush sb = new SolidBrush(bg))
                        using (Pen pb = new Pen(border, 1f))
                        {
                            g.FillPath(sb, gp);
                            g.DrawPath(pb, gp);
                        }
                        DesignTokens.DrawText(g, txt, f, fg, r, csf);
                        x += pw + gap;
                    }
                }
            }
        }

        private class HairlineSplitter : Control
        {
            private bool _hovered;
            private bool _dragging;

            public bool IsDragging
            {
                get { return _dragging; }
                set { _dragging = value; Invalidate(); }
            }

            public HairlineSplitter()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.ResizeRedraw, true);
                UpdateStyles();
                Cursor = Cursors.VSplit;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
            protected override void OnPaintBackground(PaintEventArgs e) { }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette pal = DesignTokens.Current;
                float scale = DesignTokens.GetDpiScale(this);
                e.Graphics.Clear(pal.WorkspaceBg);

                if (_hovered || _dragging)
                {
                    float w = 3f * scale;
                    float h = Math.Min(46f * scale, ClientSize.Height * 0.35f);
                    RectangleF r = new RectangleF((ClientSize.Width - w) / 2f, (ClientSize.Height - h) / 2f, w, h);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, w / 2f))
                    using (SolidBrush sb = new SolidBrush(pal.Accent))
                    {
                        e.Graphics.FillPath(sb, gp);
                    }
                }
            }
        }

        private const int WM_GETMINMAXINFO = 0x0024;
        private const int WM_NCHITTEST = 0x0084;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        private readonly ScanConfig _config;
        private readonly WindowStateConfig _windowState;
        private readonly bool _smokeTestMode;

        private List<SoftwareItem> _allItems = new List<SoftwareItem>();
        private List<SoftwareItem> _filteredItems = new List<SoftwareItem>();
        private ScanSummary _lastSummary = new ScanSummary();

        private List<JunkItem> _allJunkItems = new List<JunkItem>();
        private List<JunkItem> _scopedJunkItems = new List<JunkItem>();
        private List<JunkItem> _filteredJunkItems = new List<JunkItem>();
        private JunkScanSummary _junkSummary = new JunkScanSummary();

        private NavPage _currentPage = NavPage.JunkScan;
        private SoftwareFilterMode _softwareFilter = SoftwareFilterMode.All;
        private SegmentFilter _segmentFilter = SegmentFilter.All;
        private bool _showOnlyCheckedJunk = false;
        private int _lastSegScopeCount = -1;
        private int _lastSegCheckedCount = -1;
        private bool _lastSegShowChecked = false;
        private List<SoftwareItem> _pendingEnrichItems;
        private ScanSummary _pendingEnrichSummary;
        private CancellationToken _pendingEnrichToken;
        private bool _isScanning = false;
        private bool _isScanningJunk = false;
        private bool _hasScannedJunk = false;
        private bool _isBusyAction = false;
        private bool _shownOnce = false;
        private bool _uiReady = false;
        private CancellationTokenSource _enrichCts;

        private Panel _titlebar;
        private MacButton _btnSidebarToggle;
        private MacSearchBox _searchBox;
        private System.Windows.Forms.Timer _searchTimer;
        private MacButton _btnScan;
        private MacButton _btnTheme;
        private MacCaptionButtons _captionButtons;
        private ToolTip _toolTip;

        private MacSidebar _sidebar;
        private bool _sidebarCollapsed;
        private float _sidebarAnimWidth = 220f;
        private float _sidebarTargetWidth = 220f;
        private System.Windows.Forms.Timer _sidebarTimer;

        private Panel _workspace;
        private FluentHeroCard _heroCard;
        private FluentOverviewView _overviewView;
        private FluentSettingsView _settingsView;

        private Panel _junkToolbar;
        private MacSegmentedControl _junkSelectionSeg;
        private MacButton _btnJunkClearAll;
        private MacButton _btnJunkSelectAll;
        private MacButton _btnJunkSelectSafe;
        private MacButton _btnJunkExpandToggle;
        private FluentGroupedJunkView _groupedJunkView;
        private FluentJunkDetailPanel _junkDetailPanel;

        private Panel _uninstallHeader;
        private SoftwareCategoryStrip _categoryStrip;
        private MacSegmentedControl _segmented;
        private MacSoftwareListView _listView;
        private HairlineSplitter _splitter;
        private Panel _softwareInspectorCol;
        private MacCardPanel _detailCard;
        private MacDetailView _detailView;
        private MacCardPanel _actionCard;
        private Label _lblActionTitle;

        private MacButton _btnUninstall;
        private MacButton _btnQuietUninstall;
        private MacButton _btnForceClean;
        private MacButton _btnOpenDir;
        private MacButton _btnOpenReg;
        private MacButton _btnCopyDetail;

        private MacStatusBar _statusBar;

        private float _rightPanelRatio = 0.35f;
        private int _dragStartScreenX;
        private int _dragStartRightWidth;

        public MainForm(bool smokeTestMode)
        {
            _smokeTestMode = smokeTestMode;
            _config = ScanConfig.Load();
            _windowState = WindowStateConfig.Load();

            DesignTokens.SetDarkMode(_windowState.DarkMode);
            _sidebarCollapsed = _windowState.SidebarCollapsed;
            _sidebarAnimWidth = _sidebarCollapsed ? 0f : 220f;
            _sidebarTargetWidth = _sidebarAnimWidth;

            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            InitializeComponent();
            TryApplyExecutableIcon();
            RestoreWindowBounds();
            ApplyThemeColors();
            UpdateModeVisibility();
        }

        private void TryApplyExecutableIcon()
        {
            try
            {
                string exePath = Application.ExecutablePath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    Icon ic = Icon.ExtractAssociatedIcon(exePath);
                    if (ic != null)
                        Icon = ic;
                }
            }
            catch
            {
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyModernFramelessDwm(Handle, DesignTokens.Current.IsDark);
            AttachEdgeForwarders();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GETMINMAXINFO)
            {
                base.WndProc(ref m);
                WmGetMinMaxInfo(m.HWnd, m.LParam);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                int raw = unchecked((int)m.LParam.ToInt64());
                int sx = (short)(raw & 0xFFFF);
                int sy = (short)((raw >> 16) & 0xFFFF);
                int hit = HitTestResizeBorder(sx, sy);
                if (hit != 0)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private int HitTestResizeBorder(int screenX, int screenY)
        {
            if (WindowState != FormWindowState.Normal)
                return 0;
            Point pt = PointToClient(new Point(screenX, screenY));
            int grip = DesignTokens.Scale(this, 6);
            bool left = pt.X <= grip;
            bool right = pt.X >= ClientSize.Width - grip;
            bool top = pt.Y <= grip;
            bool bottom = pt.Y >= ClientSize.Height - grip;

            if (top && left) return HTTOPLEFT;
            if (top && right) return HTTOPRIGHT;
            if (bottom && left) return HTBOTTOMLEFT;
            if (bottom && right) return HTBOTTOMRIGHT;
            if (left) return HTLEFT;
            if (right) return HTRIGHT;
            if (top) return HTTOP;
            if (bottom) return HTBOTTOM;
            return 0;
        }

        private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            int workW = 1920;
            int workH = 1080;
            IntPtr monitor = MonitorFromWindow(hwnd, 2);
            if (monitor != IntPtr.Zero)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(monitor, ref mi))
                {
                    RECT rcWork = mi.rcWork;
                    RECT rcMonitor = mi.rcMonitor;
                    workW = Math.Max(640, rcWork.Right - rcWork.Left);
                    workH = Math.Max(480, rcWork.Bottom - rcWork.Top);
                    mmi.ptMaxPosition.X = rcWork.Left - rcMonitor.Left;
                    mmi.ptMaxPosition.Y = rcWork.Top - rcMonitor.Top;
                    mmi.ptMaxSize.X = workW;
                    mmi.ptMaxSize.Y = workH;
                }
            }

            int desiredMinW = Math.Max(1060, MinimumSize.Width);
            int desiredMinH = Math.Max(680, MinimumSize.Height);
            int clampedMinW = Math.Min(desiredMinW, Math.Max(640, workW - 24));
            int clampedMinH = Math.Min(desiredMinH, Math.Max(480, workH - 24));
            mmi.ptMinTrackSize.X = clampedMinW;
            mmi.ptMinTrackSize.Y = clampedMinH;
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        private class EdgeHitTestForwarder : NativeWindow
        {
            private const int HTTRANSPARENT = -1;
            private readonly MainForm _owner;

            public EdgeHitTestForwarder(MainForm owner, Control target)
            {
                _owner = owner;
                if (target.IsHandleCreated)
                    AssignHandle(target.Handle);
                target.HandleCreated += delegate { ReleaseHandle(); if (target.IsHandleCreated) AssignHandle(target.Handle); };
                target.HandleDestroyed += delegate { ReleaseHandle(); };
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST && _owner != null && !_owner.IsDisposed && _owner.WindowState == FormWindowState.Normal)
                {
                    int raw = unchecked((int)m.LParam.ToInt64());
                    int sx = (short)(raw & 0xFFFF);
                    int sy = (short)((raw >> 16) & 0xFFFF);
                    if (_owner.HitTestResizeBorder(sx, sy) != 0)
                    {
                        m.Result = (IntPtr)HTTRANSPARENT;
                        return;
                    }
                }
                base.WndProc(ref m);
            }
        }

        private readonly List<EdgeHitTestForwarder> _edgeForwarders = new List<EdgeHitTestForwarder>();
        private bool _forwardersAttached = false;

        private void AttachEdgeForwarders()
        {
            if (_forwardersAttached)
                return;
            _forwardersAttached = true;
            Control[] outerControls = new Control[] { _sidebar, _titlebar, _statusBar, _workspace };
            foreach (Control c in outerControls)
            {
                if (c != null)
                    _edgeForwarders.Add(new EdgeHitTestForwarder(this, c));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_enrichCts != null) { _enrichCts.Cancel(); _enrichCts.Dispose(); _enrichCts = null; }
                if (_searchTimer != null) _searchTimer.Dispose();
                if (_sidebarTimer != null) _sidebarTimer.Dispose();
                if (_toolTip != null) _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            e.Graphics.Clear(pal.WindowBg);
            if (WindowState == FormWindowState.Normal)
            {
                using (Pen border = new Pen(pal.StrongHairline, 1f))
                {
                    e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                }
            }
        }

        private void InitializeComponent()
        {
            Text = "rubbish T — 电脑垃圾清理与强力卸载";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            MinimumSize = new Size(1060, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = DesignTokens.CreateBodyFont(false);
            KeyPreview = true;
            KeyDown += OnFormKeyDown;
            Shown += OnMainFormShown;
            Resize += delegate
            {
                Padding = WindowState == FormWindowState.Maximized ? new Padding(0) : new Padding(1);
                LayoutTitlebar();
                LayoutBody();
            };
            ResizeEnd += delegate { SaveCurrentWindowBounds(); };
            FormClosing += OnMainFormClosing;

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 120;

            _sidebar = new MacSidebar();
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = (int)_sidebarAnimWidth;
            _sidebar.IsAdmin = IsRunningAsAdministrator();
            _sidebar.SelectedKey = "JunkScan";
            _sidebar.CategorySelected += OnSidebarNavSelected;
            _sidebar.AdminClicked += OnRestartAsAdmin;
            Controls.Add(_sidebar);

            _sidebarTimer = new System.Windows.Forms.Timer();
            _sidebarTimer.Interval = 16;
            _sidebarTimer.Tick += delegate
            {
                float diff = _sidebarTargetWidth - _sidebarAnimWidth;
                if (Math.Abs(diff) < 1.2f)
                {
                    _sidebarAnimWidth = _sidebarTargetWidth;
                    _sidebarTimer.Stop();
                }
                else
                {
                    _sidebarAnimWidth += diff * 0.30f;
                }
                float scale = DesignTokens.GetDpiScale(this);
                _sidebar.Width = Math.Max(0, (int)Math.Round(_sidebarAnimWidth * scale));
                _sidebar.Visible = _sidebar.Width > 2;
                LayoutTitlebar();
                LayoutBody();
            };

            _titlebar = new DoubleBufferedPanel();
            _titlebar.Dock = DockStyle.Top;
            _titlebar.Height = 46;
            _titlebar.Paint += OnTitlebarPaint;
            _titlebar.MouseDown += OnTitlebarMouseDown;
            _titlebar.DoubleClick += OnTitlebarDoubleClick;
            Controls.Add(_titlebar);

            _btnSidebarToggle = new MacButton();
            _btnSidebarToggle.Variant = MacButtonVariant.Ghost;
            _btnSidebarToggle.IconKind = MacIconKind.SidebarToggle;
            _btnSidebarToggle.IconOnly = true;
            _btnSidebarToggle.CornerRadius = 7;
            _btnSidebarToggle.Click += delegate { ToggleSidebar(); };
            _toolTip.SetToolTip(_btnSidebarToggle, "收起/展开导航栏");
            _titlebar.Controls.Add(_btnSidebarToggle);

            _searchBox = new MacSearchBox();
            _searchBox.PlaceholderText = "搜索垃圾项目、缓存路径或软件名称...";
            _searchBox.TextChanged += delegate
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _titlebar.Controls.Add(_searchBox);

            _btnScan = new MacButton();
            _btnScan.Text = "垃圾扫描";
            _btnScan.Variant = MacButtonVariant.Secondary;
            _btnScan.IconKind = MacIconKind.Refresh;
            _btnScan.CornerRadius = 7;
            _btnScan.Font = DesignTokens.CreateSecondaryFont(true);
            _btnScan.Click += delegate { RefreshCurrentMode(); };
            _toolTip.SetToolTip(_btnScan, "重新扫描当前视图  F5");
            _titlebar.Controls.Add(_btnScan);

            _btnTheme = new MacButton();
            _btnTheme.Variant = MacButtonVariant.Ghost;
            _btnTheme.IconOnly = true;
            _btnTheme.CornerRadius = 7;
            _btnTheme.Click += OnToggleThemeClick;
            _toolTip.SetToolTip(_btnTheme, "切换暗黑 / 浅色主题");
            _titlebar.Controls.Add(_btnTheme);

            _captionButtons = new MacCaptionButtons();
            _captionButtons.ShowMinMax = true;
            _titlebar.Controls.Add(_captionButtons);

            _searchTimer = new System.Windows.Forms.Timer();
            _searchTimer.Interval = 120;
            _searchTimer.Tick += delegate
            {
                _searchTimer.Stop();
                ApplyFilterAndBind();
            };

            _statusBar = new MacStatusBar();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = 26;
            _statusBar.StatusText = "就绪";
            Controls.Add(_statusBar);

            _workspace = new DoubleBufferedPanel();
            _workspace.Dock = DockStyle.Fill;
            _workspace.Resize += delegate { LayoutBody(); };
            Controls.Add(_workspace);

            _workspace.BringToFront();
            _titlebar.SendToBack();
            _statusBar.SendToBack();
            _sidebar.SendToBack();

            _heroCard = new FluentHeroCard();
            _heroCard.RescanClicked += delegate { RefreshCurrentMode(); };
            _heroCard.QuickCleanClicked += delegate { RunHeroQuickClean(); };
            _workspace.Controls.Add(_heroCard);

            _overviewView = new FluentOverviewView();
            _overviewView.Visible = false;
            _overviewView.NavigateRequested += delegate(object s, string key) { NavigateToKey(key); };
            _overviewView.CategoryCardClicked += OnOverviewCategoryCardClicked;
            _workspace.Controls.Add(_overviewView);

            _settingsView = new FluentSettingsView();
            _settingsView.Visible = false;
            _settingsView.SettingsSaved += OnInlineSettingsSaved;
            _workspace.Controls.Add(_settingsView);

            _junkToolbar = new DoubleBufferedPanel();
            _junkToolbar.Visible = false;
            _junkToolbar.Resize += delegate { LayoutJunkToolbar(); };
            _workspace.Controls.Add(_junkToolbar);

            _junkSelectionSeg = new MacSegmentedControl();
            _junkSelectionSeg.SetSegments(new string[] { "全部视图 (0)", "仅看已选 (0)" }, 0);
            _junkSelectionSeg.SelectedIndexChanged += delegate
            {
                _showOnlyCheckedJunk = (_junkSelectionSeg.SelectedIndex == 1);
                ApplyFilterAndBind();
            };
            _junkToolbar.Controls.Add(_junkSelectionSeg);

            _btnJunkClearAll = new MacButton();
            _btnJunkClearAll.Text = "取消全选";
            _btnJunkClearAll.Variant = MacButtonVariant.Secondary;
            _btnJunkClearAll.CornerRadius = 7;
            _btnJunkClearAll.Font = DesignTokens.CreateCaptionFont(true);
            _btnJunkClearAll.Click += delegate { ClearAllVisibleJunk(); };
            _toolTip.SetToolTip(_btnJunkClearAll, "清空当前所有勾选，方便重新逐项确认清理目标");
            _junkToolbar.Controls.Add(_btnJunkClearAll);

            _btnJunkSelectAll = new MacButton();
            _btnJunkSelectAll.Text = "全选";
            _btnJunkSelectAll.Variant = MacButtonVariant.Secondary;
            _btnJunkSelectAll.CornerRadius = 7;
            _btnJunkSelectAll.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkSelectAll.Click += delegate { SelectAllVisibleJunk(); };
            _junkToolbar.Controls.Add(_btnJunkSelectAll);

            _btnJunkSelectSafe = new MacButton();
            _btnJunkSelectSafe.Text = "仅选安全";
            _btnJunkSelectSafe.Variant = MacButtonVariant.Secondary;
            _btnJunkSelectSafe.CornerRadius = 7;
            _btnJunkSelectSafe.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkSelectSafe.Click += delegate { SelectOnlySafeJunk(); };
            _junkToolbar.Controls.Add(_btnJunkSelectSafe);

            _btnJunkExpandToggle = new MacButton();
            _btnJunkExpandToggle.Text = "收起分组";
            _btnJunkExpandToggle.Variant = MacButtonVariant.Ghost;
            _btnJunkExpandToggle.CornerRadius = 7;
            _btnJunkExpandToggle.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkExpandToggle.Click += delegate
            {
                bool expand = _groupedJunkView.AreAnyCollapsed();
                _groupedJunkView.SetExpandedAll(expand);
                _btnJunkExpandToggle.Text = _groupedJunkView.AreAnyCollapsed() ? "展开全部" : "收起分组";
            };
            _junkToolbar.Controls.Add(_btnJunkExpandToggle);

            _groupedJunkView = new FluentGroupedJunkView();
            _groupedJunkView.SelectedItemChanged += OnJunkSelectionChanged;
            _groupedJunkView.ItemCheckedChanged += delegate
            {
                if (_showOnlyCheckedJunk)
                    ApplyFilterAndBind();
                else
                    UpdateJunkActionState();
            };
            _groupedJunkView.ContextMenuStrip = BuildJunkContextMenu();
            _workspace.Controls.Add(_groupedJunkView);

            _junkDetailPanel = new FluentJunkDetailPanel();
            _junkDetailPanel.CleanNowClicked += delegate { RunSelectedJunkClean(); };
            _junkDetailPanel.OpenFolderClicked += delegate { OpenSelectedJunkFolder(); };
            _junkDetailPanel.CopyPathClicked += OnCopyDetailClick;
            _junkDetailPanel.ToggleItemClicked += delegate { _groupedJunkView.ToggleSelectedChecked(); };
            _workspace.Controls.Add(_junkDetailPanel);

            _uninstallHeader = new DoubleBufferedPanel();
            _uninstallHeader.Visible = false;
            _workspace.Controls.Add(_uninstallHeader);

            _categoryStrip = new SoftwareCategoryStrip();
            _categoryStrip.SelectedChanged += delegate(object s, SoftwareFilterMode m)
            {
                _softwareFilter = m;
                ApplyFilterAndBind();
            };
            _uninstallHeader.Controls.Add(_categoryStrip);

            _segmented = new MacSegmentedControl();
            _segmented.SetSegments(new string[] { "全部", "有卸载器", "绿色/无卸载", "大体积" }, 0);
            _segmented.SelectedIndexChanged += delegate
            {
                _segmentFilter = (SegmentFilter)_segmented.SelectedIndex;
                ApplyFilterAndBind();
            };
            _uninstallHeader.Controls.Add(_segmented);

            _listView = new MacSoftwareListView();
            _listView.Visible = false;
            _listView.SelectedIndexChanged += OnSelectionChanged;
            _listView.DoubleClick += delegate { RunSelectedUninstall(false); };
            _listView.ContextMenuStrip = BuildContextMenu();
            _workspace.Controls.Add(_listView);

            _softwareInspectorCol = new DoubleBufferedPanel();
            _softwareInspectorCol.Visible = false;
            _softwareInspectorCol.Resize += delegate { LayoutSoftwareInspector(); };
            _workspace.Controls.Add(_softwareInspectorCol);

            _detailCard = new MacCardPanel();
            _detailCard.CornerRadius = 10;
            _detailCard.DrawShadow = false;
            _softwareInspectorCol.Controls.Add(_detailCard);

            _detailView = new MacDetailView();
            _detailCard.Controls.Add(_detailView);

            _actionCard = new MacCardPanel();
            _actionCard.CornerRadius = 10;
            _actionCard.DrawShadow = false;
            _softwareInspectorCol.Controls.Add(_actionCard);

            _lblActionTitle = new Label();
            _lblActionTitle.Text = "卸载与清理操作";
            _lblActionTitle.Font = DesignTokens.CreateSectionFont();
            _lblActionTitle.AutoSize = true;
            _actionCard.Controls.Add(_lblActionTitle);

            _btnUninstall = new MacButton();
            _btnUninstall.Text = "卸载程序";
            _btnUninstall.Variant = MacButtonVariant.Primary;
            _btnUninstall.IconKind = MacIconKind.Trash;
            _btnUninstall.ShortcutHint = "Enter";
            _btnUninstall.CornerRadius = 8;
            _btnUninstall.Font = DesignTokens.CreateBodyFont(true);
            _btnUninstall.Click += delegate { RunSelectedUninstall(false); };
            _actionCard.Controls.Add(_btnUninstall);

            _btnQuietUninstall = new MacButton();
            _btnQuietUninstall.Text = "静默卸载";
            _btnQuietUninstall.Variant = MacButtonVariant.Secondary;
            _btnQuietUninstall.IconKind = MacIconKind.Bolt;
            _btnQuietUninstall.CornerRadius = 7;
            _btnQuietUninstall.Font = DesignTokens.CreateSecondaryFont(false);
            _btnQuietUninstall.Click += delegate { RunSelectedUninstall(true); };
            _actionCard.Controls.Add(_btnQuietUninstall);

            _btnForceClean = new MacButton();
            _btnForceClean.Text = "强力清理";
            _btnForceClean.Variant = MacButtonVariant.Destructive;
            _btnForceClean.IconKind = MacIconKind.SparkClean;
            _btnForceClean.ShortcutHint = "Shift+Del";
            _btnForceClean.CornerRadius = 7;
            _btnForceClean.Font = DesignTokens.CreateSecondaryFont(true);
            _btnForceClean.Click += delegate { RunSelectedForceClean(); };
            _actionCard.Controls.Add(_btnForceClean);

            _btnOpenDir = new MacButton();
            _btnOpenDir.Text = "打开目录";
            _btnOpenDir.Variant = MacButtonVariant.Secondary;
            _btnOpenDir.IconKind = MacIconKind.Folder;
            _btnOpenDir.CornerRadius = 7;
            _btnOpenDir.Font = DesignTokens.CreateCaptionFont(false);
            _btnOpenDir.Click += delegate { UninstallService.OpenInstallFolder(GetSelectedSoftware()); };
            _actionCard.Controls.Add(_btnOpenDir);

            _btnOpenReg = new MacButton();
            _btnOpenReg.Text = "注册表";
            _btnOpenReg.Variant = MacButtonVariant.Secondary;
            _btnOpenReg.IconKind = MacIconKind.Registry;
            _btnOpenReg.CornerRadius = 7;
            _btnOpenReg.Font = DesignTokens.CreateCaptionFont(false);
            _btnOpenReg.Click += OnOpenRegistryClick;
            _actionCard.Controls.Add(_btnOpenReg);

            _btnCopyDetail = new MacButton();
            _btnCopyDetail.Text = "复制详情";
            _btnCopyDetail.Variant = MacButtonVariant.Ghost;
            _btnCopyDetail.IconKind = MacIconKind.Copy;
            _btnCopyDetail.CornerRadius = 7;
            _btnCopyDetail.Font = DesignTokens.CreateCaptionFont(false);
            _btnCopyDetail.Click += OnCopyDetailClick;
            _toolTip.SetToolTip(_btnCopyDetail, "复制软件完整详情  Ctrl+C");
            _actionCard.Controls.Add(_btnCopyDetail);

            _splitter = new HairlineSplitter();
            _splitter.MouseDown += OnSplitterMouseDown;
            _splitter.MouseMove += OnSplitterMouseMove;
            _splitter.MouseUp += OnSplitterMouseUp;
            _workspace.Controls.Add(_splitter);

            UpdateSidebarEntries();
            UpdateCategoryPills();
            _uiReady = true;
            LayoutAll();
            UpdateActionButtons(null);
            UpdateJunkActionState();
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isBusyAction && e.CloseReason == CloseReason.UserClosing)
            {
                DialogResult ans = MessageBox.Show(
                    this,
                    "当前正在执行清理或卸载操作，中途关闭可能导致流程未完成。确定要强制退出吗？",
                    "操作进行中",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            SaveCurrentWindowBounds();
        }

        private void ApplyThemeColors()
        {
            ThemePalette pal = DesignTokens.Current;
            BackColor = pal.WindowBg;
            ForeColor = pal.TextPrimary;
            _titlebar.BackColor = pal.TitlebarBg;
            _workspace.BackColor = pal.WorkspaceBg;
            _uninstallHeader.BackColor = pal.WorkspaceBg;
            _softwareInspectorCol.BackColor = pal.WorkspaceBg;
            _lblActionTitle.BackColor = pal.CardBg;
            _lblActionTitle.ForeColor = pal.TextPrimary;

            _btnTheme.IconKind = pal.IsDark ? MacIconKind.Sun : MacIconKind.Moon;
            _btnScan.CustomSurfaceColor = pal.TitlebarBg;
            _btnSidebarToggle.CustomSurfaceColor = pal.TitlebarBg;
            _btnTheme.CustomSurfaceColor = pal.TitlebarBg;

            _junkToolbar.BackColor = pal.WorkspaceBg;
            _btnJunkClearAll.CustomSurfaceColor = pal.WorkspaceBg;
            _btnJunkSelectAll.CustomSurfaceColor = pal.WorkspaceBg;
            _btnJunkSelectSafe.CustomSurfaceColor = pal.WorkspaceBg;
            _btnJunkExpandToggle.CustomSurfaceColor = pal.WorkspaceBg;

            _btnUninstall.CustomSurfaceColor = pal.CardBg;
            _btnQuietUninstall.CustomSurfaceColor = pal.CardBg;
            _btnForceClean.CustomSurfaceColor = pal.CardBg;
            _btnOpenDir.CustomSurfaceColor = pal.CardBg;
            _btnOpenReg.CustomSurfaceColor = pal.CardBg;
            _btnCopyDetail.CustomSurfaceColor = pal.CardBg;

            _searchBox.ApplyTheme();
            _heroCard.ApplyTheme();
            _overviewView.UpdateSummary(_junkSummary, _lastSummary);
            _settingsView.ApplyTheme();

            if (IsHandleCreated)
                NativeMethods.ApplyModernFramelessDwm(Handle, pal.IsDark);

            Invalidate(true);
        }

        private void OnToggleThemeClick(object sender, EventArgs e)
        {
            bool nextDark = !DesignTokens.Current.IsDark;
            DesignTokens.SetDarkMode(nextDark);
            _windowState.DarkMode = nextDark;
            _windowState.Save();
            ApplyThemeColors();
        }

        private void ToggleSidebar()
        {
            _sidebarCollapsed = !_sidebarCollapsed;
            _sidebarTargetWidth = _sidebarCollapsed ? 0f : 220f;
            _windowState.SidebarCollapsed = _sidebarCollapsed;
            _windowState.Save();
            _sidebarTimer.Start();
        }

        private void OnTitlebarPaint(object sender, PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);
            Graphics g = e.Graphics;
            g.Clear(pal.TitlebarBg);

            using (Pen div = new Pen(pal.Hairline, 1f))
            {
                g.DrawLine(div, 0, _titlebar.Height - 1, _titlebar.Width, _titlebar.Height - 1);
            }

            string pageTitle = GetCurrentPageTitle();
            float titleX = _btnSidebarToggle.Right + 12f * scale;
            float titleW = Math.Max(40f, _searchBox.Left - titleX - 10f * scale);
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                DesignTokens.DrawText(g, pageTitle, DesignTokens.FontSection, pal.TextPrimary,
                    new RectangleF(titleX, 0, titleW, _titlebar.Height), lsf);
            }
        }

        private string GetCurrentPageTitle()
        {
            switch (_currentPage)
            {
                case NavPage.Overview: return "智能总览";
                case NavPage.JunkScan: return "垃圾扫描与系统清理";
                case NavPage.Uninstall: return "软件强力卸载";
                case NavPage.LargeFiles: return "大体积无用文件清理";
                case NavPage.Settings: return "白名单与扫描设置";
                default: return "rubbish T";
            }
        }

        private void OnTitlebarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Clicks == 1)
                NativeMethods.BeginWindowDrag(Handle);
        }

        private void OnTitlebarDoubleClick(object sender, EventArgs e)
        {
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
            _captionButtons.Invalidate();
        }

        private void LayoutAll()
        {
            float scale = DesignTokens.GetDpiScale(this);
            _sidebar.Width = Math.Max(0, (int)Math.Round(_sidebarAnimWidth * scale));
            _sidebar.Visible = _sidebar.Width > 2;
            _statusBar.Height = DesignTokens.Scale(scale, 26);
            LayoutTitlebar();
            LayoutBody();
        }

        private void LayoutTitlebar()
        {
            if (!_uiReady || _titlebar == null || _searchBox == null || _captionButtons == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int th = DesignTokens.Scale(scale, 46);
            _titlebar.Height = th;

            int btnH = DesignTokens.Scale(scale, 30);
            int topY = (th - btnH) / 2;
            int gap = DesignTokens.Scale(scale, 6);

            _btnSidebarToggle.SetBounds(DesignTokens.Scale(scale, 12), topY, DesignTokens.Scale(scale, 30), btnH);

            int capW = DesignTokens.Scale(scale, 108);
            int capH = DesignTokens.Scale(scale, 34);
            _captionButtons.SetBounds(_titlebar.ClientSize.Width - capW - DesignTokens.Scale(scale, 6), (th - capH) / 2, capW, capH);

            int themeW = DesignTokens.Scale(scale, 32);
            int scanW = DesignTokens.Scale(scale, 98);

            int cursorRight = _captionButtons.Left - DesignTokens.Scale(scale, 10);
            _btnTheme.SetBounds(cursorRight - themeW, topY, themeW, btnH);
            cursorRight = _btnTheme.Left - gap;

            _btnScan.SetBounds(cursorRight - scanW, topY, scanW, btnH);

            int minSearchLeft = _btnSidebarToggle.Right + DesignTokens.Scale(scale, 180);
            int searchRight = _btnScan.Left - DesignTokens.Scale(scale, 12);
            int searchW = Math.Max(DesignTokens.Scale(scale, 200), Math.Min(DesignTokens.Scale(scale, 440), searchRight - minSearchLeft));
            int searchLeft = Math.Max(_btnSidebarToggle.Right + DesignTokens.Scale(scale, 16), searchRight - searchW);
            int searchH = DesignTokens.Scale(scale, 32);
            _searchBox.SetBounds(searchLeft, (th - searchH) / 2, Math.Max(140, searchRight - searchLeft), searchH);
            _titlebar.Invalidate();
        }

        private void LayoutBody()
        {
            if (!_uiReady || _workspace == null || _heroCard == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int padX = DesignTokens.Scale(scale, 18);
            int padTop = DesignTokens.Scale(scale, 14);
            int padBottom = DesignTokens.Scale(scale, 12);
            int gap = DesignTokens.Scale(scale, 14);
            int splitW = DesignTokens.Scale(scale, 10);

            int w = _workspace.ClientSize.Width;
            int h = _workspace.ClientSize.Height;
            if (w < 200 || h < 200) return;

            int usableW = Math.Max(300, w - padX * 2);

            if (_currentPage == NavPage.Settings)
            {
                _settingsView.SetBounds(padX, padTop, usableW, Math.Max(200, h - padTop - padBottom));
                return;
            }

            int heroH = DesignTokens.Scale(scale, 126);
            if (_currentPage == NavPage.Overview || _currentPage == NavPage.JunkScan || _currentPage == NavPage.LargeFiles)
            {
                _heroCard.SetBounds(padX, padTop, usableW, heroH);
            }

            if (_currentPage == NavPage.Overview)
            {
                int ovTop = padTop + heroH + gap;
                _overviewView.SetBounds(padX, ovTop, usableW, Math.Max(200, h - ovTop - padBottom));
                return;
            }

            int bodyTop;
            if (_currentPage == NavPage.Uninstall)
            {
                int hdrH = DesignTokens.Scale(scale, 38);
                _uninstallHeader.SetBounds(padX, DesignTokens.Scale(scale, 8), usableW, hdrH);
                int segW = DesignTokens.Scale(scale, 316);
                int segH = DesignTokens.Scale(scale, 28);
                _segmented.SetBounds(Math.Max(0, usableW - segW), (hdrH - segH) / 2, segW, segH);
                _categoryStrip.SetBounds(0, 0, Math.Max(120, _segmented.Left - DesignTokens.Scale(scale, 10)), hdrH);
                bodyTop = _uninstallHeader.Bottom + DesignTokens.Scale(scale, 6);
            }
            else
            {
                bodyTop = padTop + heroH + gap;
            }

            int bodyH = Math.Max(160, h - bodyTop - padBottom);
            int minRight = DesignTokens.Scale(scale, 310);
            int minLeft = DesignTokens.Scale(scale, 460);
            int rightW = (int)Math.Round((usableW - splitW) * _rightPanelRatio);
            rightW = Math.Max(minRight, Math.Min(rightW, usableW - minLeft - splitW));
            int leftW = Math.Max(200, usableW - rightW - splitW);

            if (_currentPage == NavPage.JunkScan || _currentPage == NavPage.LargeFiles)
            {
                int tbH = DesignTokens.Scale(scale, 34);
                int tbGap = DesignTokens.Scale(scale, 8);
                _junkToolbar.SetBounds(padX, bodyTop, leftW, tbH);
                LayoutJunkToolbar();
                _groupedJunkView.SetBounds(padX, bodyTop + tbH + tbGap, leftW, Math.Max(120, bodyH - tbH - tbGap));
            }
            else
            {
                _groupedJunkView.SetBounds(padX, bodyTop, leftW, bodyH);
            }
            _listView.SetBounds(padX, bodyTop, leftW, bodyH);
            _splitter.SetBounds(padX + leftW, bodyTop, splitW, bodyH);
            _junkDetailPanel.SetBounds(padX + leftW + splitW, bodyTop, rightW, bodyH);
            _softwareInspectorCol.SetBounds(padX + leftW + splitW, bodyTop, rightW, bodyH);
            LayoutSoftwareInspector();
        }

        private void LayoutJunkToolbar()
        {
            if (!_uiReady || _junkToolbar == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int w = _junkToolbar.ClientSize.Width;
            int h = _junkToolbar.ClientSize.Height;
            if (w < 200 || h < 20) return;

            int btnH = DesignTokens.Scale(scale, 28);
            int y = (h - btnH) / 2;
            int gap = DesignTokens.Scale(scale, 6);

            int wExp = DesignTokens.Scale(scale, 68);
            int wSafe = DesignTokens.Scale(scale, 76);
            int wAll = DesignTokens.Scale(scale, 56);
            int wClear = DesignTokens.Scale(scale, 84);
            int segW = Math.Min(DesignTokens.Scale(scale, 206), Math.Max(DesignTokens.Scale(scale, 150), w - wClear - wAll - wSafe - wExp - gap * 5));

            _junkSelectionSeg.SetBounds(0, y, segW, btnH);

            bool showExpand = w >= segW + wClear + wAll + wSafe + wExp + gap * 4;
            _btnJunkExpandToggle.Visible = showExpand;

            int rightCursor = w;
            if (showExpand)
            {
                _btnJunkExpandToggle.SetBounds(rightCursor - wExp, y, wExp, btnH);
                rightCursor = _btnJunkExpandToggle.Left - gap;
            }
            _btnJunkSelectSafe.SetBounds(rightCursor - wSafe, y, wSafe, btnH);
            rightCursor = _btnJunkSelectSafe.Left - gap;
            _btnJunkSelectAll.SetBounds(rightCursor - wAll, y, wAll, btnH);
            rightCursor = _btnJunkSelectAll.Left - gap;
            _btnJunkClearAll.SetBounds(Math.Max(_junkSelectionSeg.Right + gap, rightCursor - wClear), y, wClear, btnH);
        }

        private void LayoutSoftwareInspector()
        {
            if (!_uiReady || _softwareInspectorCol == null || _detailCard == null || _actionCard == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int gap = DesignTokens.Scale(scale, 10);
            int w = Math.Max(120, _softwareInspectorCol.ClientSize.Width);
            int h = Math.Max(200, _softwareInspectorCol.ClientSize.Height);

            int actionH = DesignTokens.Scale(scale, 168);
            int detailH = Math.Max(120, h - actionH - gap);

            _detailCard.SetBounds(0, 0, w, detailH);
            int pad = DesignTokens.Scale(scale, 14);
            _detailView.SetBounds(pad, pad, Math.Max(60, _detailCard.ClientSize.Width - pad * 2), Math.Max(60, _detailCard.ClientSize.Height - pad * 2));

            _actionCard.SetBounds(0, detailH + gap, w, actionH);

            int aw = Math.Max(80, _actionCard.ClientSize.Width - pad * 2);
            int gapX = DesignTokens.Scale(scale, 6);
            int y = DesignTokens.Scale(scale, 12);

            _lblActionTitle.Location = new Point(pad, y);
            y += DesignTokens.Scale(scale, 24);

            int row1H = DesignTokens.Scale(scale, 38);
            _btnUninstall.SetBounds(pad - 2, y, aw + 4, row1H);
            y += DesignTokens.Scale(scale, 42);

            int quietW = Math.Max(82, (int)(aw * 0.34f));
            int row2H = DesignTokens.Scale(scale, 34);
            _btnQuietUninstall.SetBounds(pad - 2, y, quietW + 2, row2H);
            _btnForceClean.SetBounds(pad + quietW + gapX - 2, y, Math.Max(90, aw - quietW - gapX) + 4, row2H);
            y += DesignTokens.Scale(scale, 38);

            int wDir = Math.Max(78, (int)Math.Round(aw * 0.355f));
            int wReg = Math.Max(68, (int)Math.Round(aw * 0.290f));
            int wCopy = Math.Max(78, aw - wDir - wReg - gapX * 2);
            int row3H = DesignTokens.Scale(scale, 32);
            _btnOpenDir.SetBounds(pad - 2, y, wDir + 2, row3H);
            _btnOpenReg.SetBounds(pad + wDir + gapX - 2, y, wReg + 2, row3H);
            _btnCopyDetail.SetBounds(pad + wDir + wReg + gapX * 2 - 2, y, wCopy + 4, row3H);
        }

        private void OnSplitterMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _splitter.IsDragging = true;
                _dragStartScreenX = Control.MousePosition.X;
                _dragStartRightWidth = _currentPage == NavPage.Uninstall ? _softwareInspectorCol.Width : _junkDetailPanel.Width;
            }
        }

        private void OnSplitterMouseMove(object sender, MouseEventArgs e)
        {
            if (_splitter.IsDragging)
            {
                float scale = DesignTokens.GetDpiScale(this);
                int padX = DesignTokens.Scale(scale, 18);
                int splitW = DesignTokens.Scale(scale, 10);
                int totalUsable = Math.Max(300, _workspace.ClientSize.Width - padX * 2 - splitW);
                int dx = Control.MousePosition.X - _dragStartScreenX;
                int newRight = _dragStartRightWidth - dx;
                _rightPanelRatio = Math.Max(0.24f, Math.Min(0.48f, newRight / (float)totalUsable));
                LayoutBody();
            }
        }

        private void OnSplitterMouseUp(object sender, MouseEventArgs e)
        {
            if (_splitter.IsDragging)
            {
                _splitter.IsDragging = false;
                SaveCurrentWindowBounds();
            }
        }

        private void RestoreWindowBounds()
        {
            Rectangle work = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1440, 900);
            int minW = Math.Min(Math.Max(960, MinimumSize.Width), Math.Max(640, work.Width - 24));
            int minH = Math.Min(Math.Max(620, MinimumSize.Height), Math.Max(480, work.Height - 24));

            if (_windowState != null && _windowState.HasSavedBounds &&
                _windowState.Width >= minW && _windowState.Height >= minH)
            {
                int w = Math.Max(minW, _windowState.Width);
                int h = Math.Max(minH, _windowState.Height);
                Rectangle candidate = new Rectangle(_windowState.X, _windowState.Y, w, h);
                bool visibleOnAnyScreen = false;
                foreach (Screen scr in Screen.AllScreens)
                {
                    Rectangle inter = Rectangle.Intersect(scr.WorkingArea, candidate);
                    if (inter.Width >= 320 && inter.Height >= 240)
                    {
                        visibleOnAnyScreen = true;
                        break;
                    }
                }

                if (visibleOnAnyScreen)
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = candidate;
                }
                else
                {
                    Size = new Size(Math.Min(work.Width, w), Math.Min(work.Height, h));
                }

                if (_windowState.IsMaximized)
                    WindowState = FormWindowState.Maximized;
            }
            else
            {
                Size = new Size(Math.Min(work.Width, Math.Max(minW, 1440)), Math.Min(work.Height, Math.Max(minH, 900)));
            }
        }

        private void SaveCurrentWindowBounds()
        {
            try
            {
                if (_windowState == null)
                    return;

                bool isMax = WindowState == FormWindowState.Maximized;
                Rectangle bounds = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;
                int minSaveW = Math.Max(900, MinimumSize.Width);
                int minSaveH = Math.Max(600, MinimumSize.Height);
                if (bounds.Width >= minSaveW && bounds.Height >= minSaveH)
                {
                    _windowState.X = bounds.X;
                    _windowState.Y = bounds.Y;
                    _windowState.Width = bounds.Width;
                    _windowState.Height = bounds.Height;
                    _windowState.HasSavedBounds = true;
                }
                _windowState.IsMaximized = isMax;
                _windowState.DarkMode = DesignTokens.Current.IsDark;
                _windowState.SidebarCollapsed = _sidebarCollapsed;
                _windowState.UiSchemaVersion = 3;
                _windowState.Save();
            }
            catch
            {
            }
        }

        private void OnMainFormShown(object sender, EventArgs e)
        {
            LayoutAll();
            _sidebar.RefreshDiskUsage();
            // Scan installed apps first (~200ms), then trigger JunkScan in OnCoreScanReady so orphan folder & registry detection uses the complete active software footprint
            StartScanAsync();

            if (!_shownOnce)
            {
                _shownOnce = true;
                if (!_smokeTestMode)
                {
                    using (SafetyNoticeForm notice = new SafetyNoticeForm())
                    {
                        notice.ShowDialog(this);
                    }
                }
            }
        }

        private void OnSidebarNavSelected(object sender, string key)
        {
            NavigateToKey(key);
        }

        private void OnOverviewCategoryCardClicked(object sender, JunkCategory category)
        {
            if (category == JunkCategory.LargeJunkStorage)
            {
                NavigateToKey("LargeFiles");
                return;
            }
            NavigateToKey("JunkScan");
            JunkCategory focusTarget = category;
            if (category == JunkCategory.UselessFolders && _junkSummary != null &&
                _junkSummary.UselessFolderCount == 0 && _junkSummary.RegistryJunkCount > 0)
            {
                focusTarget = JunkCategory.RegistryJunk;
            }
            _groupedJunkView.FocusCategory(focusTarget);
            UpdateJunkActionState();
        }

        private void NavigateToKey(string key)
        {
            NavPage next;
            try
            {
                next = (NavPage)Enum.Parse(typeof(NavPage), key);
            }
            catch
            {
                return;
            }
            _currentPage = next;
            _sidebar.SelectedKey = next.ToString();
            UpdateModeVisibility();
            if (next == NavPage.Settings)
                _settingsView.LoadConfig(_config);
            if ((next == NavPage.JunkScan || next == NavPage.LargeFiles || next == NavPage.Overview) && !_hasScannedJunk && !_isScanningJunk)
                StartJunkScanAsync(true);
            ApplyFilterAndBind();
            LayoutBody();
            _titlebar.Invalidate();
        }

        private void RefreshCurrentMode()
        {
            if (_isBusyAction)
                return;
            if (_currentPage == NavPage.Uninstall)
                StartScanAsync();
            else if (_currentPage == NavPage.Overview)
            {
                StartJunkScanAsync(true);
                StartScanAsync();
            }
            else
                StartJunkScanAsync(true);
        }

        private void UpdateScanButtonForMode()
        {
            if (_btnScan == null)
                return;

            if (_currentPage == NavPage.Uninstall)
            {
                _btnScan.Text = "软件扫描";
                _btnScan.IconKind = MacIconKind.Refresh;
                _btnScan.IsLoading = _isScanning;
                _btnScan.Enabled = !_isBusyAction;
            }
            else
            {
                _btnScan.Text = "垃圾扫描";
                _btnScan.IconKind = MacIconKind.Sweep;
                _btnScan.IsLoading = _isScanningJunk;
                _btnScan.Enabled = !_isBusyAction;
            }
            if (_heroCard != null)
                _heroCard.IsBusy = _isScanningJunk || _isBusyAction;
        }

        private void UpdateModeVisibility()
        {
            bool isHero = _currentPage == NavPage.Overview || _currentPage == NavPage.JunkScan || _currentPage == NavPage.LargeFiles;
            bool isJunkList = _currentPage == NavPage.JunkScan || _currentPage == NavPage.LargeFiles;
            bool isUninstall = _currentPage == NavPage.Uninstall;

            _heroCard.Visible = isHero;
            _overviewView.Visible = _currentPage == NavPage.Overview;
            _settingsView.Visible = _currentPage == NavPage.Settings;

            _junkToolbar.Visible = isJunkList;
            _groupedJunkView.Visible = isJunkList;
            _junkDetailPanel.Visible = isJunkList;

            _uninstallHeader.Visible = isUninstall;
            _listView.Visible = isUninstall;
            _softwareInspectorCol.Visible = isUninstall;
            _splitter.Visible = isJunkList || isUninstall;

            _searchBox.Visible = _currentPage != NavPage.Settings && _currentPage != NavPage.Overview;
            _btnScan.Visible = _currentPage != NavPage.Settings;
            UpdateScanButtonForMode();
        }

        private void UpdateSidebarEntries()
        {
            JunkScanSummary js = _junkSummary ?? new JunkScanSummary();
            ScanSummary ss = _lastSummary ?? new ScanSummary();

            List<MacSidebar.SidebarEntry> list = new List<MacSidebar.SidebarEntry>();
            list.Add(new MacSidebar.SidebarEntry
            {
                Key = "Overview",
                Title = "智能总览",
                Icon = MacIconKind.Overview
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Key = "JunkScan",
                Title = "垃圾扫描",
                Icon = MacIconKind.JunkAll,
                BadgeText = _hasScannedJunk ? JunkItem.FormatBytes(js.TotalBytes) : "..."
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Key = "Uninstall",
                Title = "强力卸载",
                Icon = MacIconKind.Trash,
                Count = ss.TotalCount,
                IsDangerBadge = ss.OrphanedCount > 0
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Key = "LargeFiles",
                Title = "大文件清理",
                Icon = MacIconKind.JunkStorage,
                BadgeText = _hasScannedJunk && js.LargeStorageCount > 0 ? JunkItem.FormatBytes(js.LargeStorageBytes) : null
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Key = "Settings",
                Title = "白名单与设置",
                Icon = MacIconKind.Whitelist
            });

            _sidebar.SetEntries(list);
        }

        private void UpdateCategoryPills()
        {
            ScanSummary s = _lastSummary ?? new ScanSummary();
            List<SoftwareCategoryStrip.PillItem> pills = new List<SoftwareCategoryStrip.PillItem>();
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.All, Title = "全部", Count = s.TotalCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.Desktop, Title = "桌面程序", Count = s.DesktopCount + s.MsiDatabaseCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.HiddenSystem, Title = "隐藏/系统", Count = s.HiddenSystemCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.StoreAppx, Title = "商店", Count = s.StoreCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.Portable, Title = "绿色便携", Count = s.PortableCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.PackageManager, Title = "包管理", Count = s.PackageManagerCount });
            pills.Add(new SoftwareCategoryStrip.PillItem { Mode = SoftwareFilterMode.Orphaned, Title = "异常失效", Count = s.OrphanedCount, IsDanger = true });
            _categoryStrip.SetPills(pills);
        }

        private ContextMenuStrip BuildJunkContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new MacContextMenuRenderer();

            ToolStripMenuItem mToggle = new ToolStripMenuItem("勾选 / 取消勾选此项", null, delegate { _groupedJunkView.ToggleSelectedChecked(); });
            mToggle.ShortcutKeyDisplayString = "Space";
            ToolStripMenuItem mOpen = new ToolStripMenuItem("打开所在位置", null, delegate { OpenSelectedJunkFolder(); });
            ToolStripMenuItem mSafeOnly = new ToolStripMenuItem("仅选择“安全可删”项", null, delegate { SelectOnlySafeJunk(); });
            ToolStripMenuItem mSelectAll = new ToolStripMenuItem("全选当前列表", null, delegate { SelectAllVisibleJunk(); });
            ToolStripMenuItem mClearAll = new ToolStripMenuItem("取消全选（全部不选）", null, delegate { ClearAllVisibleJunk(); });
            ToolStripMenuItem mCopy = new ToolStripMenuItem("复制垃圾详情与路径", null, OnCopyDetailClick);
            mCopy.ShortcutKeyDisplayString = "Ctrl+C";

            menu.Items.AddRange(new ToolStripItem[]
            {
                mToggle, mOpen,
                new ToolStripSeparator(),
                mSafeOnly, mSelectAll, mClearAll,
                new ToolStripSeparator(),
                mCopy
            });
            return menu;
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new MacContextMenuRenderer();

            ToolStripMenuItem mUninstall = new ToolStripMenuItem("卸载程序", null, delegate { RunSelectedUninstall(false); });
            mUninstall.ShortcutKeyDisplayString = "Enter";
            ToolStripMenuItem mQuiet = new ToolStripMenuItem("静默卸载", null, delegate { RunSelectedUninstall(true); });
            ToolStripMenuItem mForce = new ToolStripMenuItem("强力清理残留...", null, delegate { RunSelectedForceClean(); });
            mForce.ShortcutKeyDisplayString = "Shift+Del";

            ToolStripMenuItem mDir = new ToolStripMenuItem("打开安装目录", null, delegate { UninstallService.OpenInstallFolder(GetSelectedSoftware()); });
            ToolStripMenuItem mReg = new ToolStripMenuItem("在注册表编辑器中定位", null, OnOpenRegistryClick);
            ToolStripMenuItem mCopy = new ToolStripMenuItem("复制软件完整详情", null, OnCopyDetailClick);
            mCopy.ShortcutKeyDisplayString = "Ctrl+C";

            menu.Items.AddRange(new ToolStripItem[]
            {
                mUninstall, mQuiet, mForce,
                new ToolStripSeparator(),
                mDir, mReg, mCopy
            });
            return menu;
        }

        private void SafeUiInvoke(Action action)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke(action);
            }
            catch
            {
            }
        }

        private void StartJunkScanAsync(bool updateStatusPrompt)
        {
            if (_isScanningJunk)
                return;
            _isScanningJunk = true;

            if (updateStatusPrompt || _currentPage != NavPage.Uninstall)
            {
                UpdateScanButtonForMode();
                _statusBar.IsBusy = true;
                _statusBar.StatusText = "正在多核扫描 Windows 缓存、浏览器/开发缓存、应用缓存与孤儿残留...";
            }

            List<SoftwareItem> appSnapshot = _allItems != null ? new List<SoftwareItem>(_allItems) : new List<SoftwareItem>();
            Thread t = new Thread(delegate()
            {
                JunkScanSummary jsum;
                List<JunkItem> scanned = JunkScanner.ScanAll(
                    _config,
                    appSnapshot,
                    delegate(string msg)
                    {
                        if (updateStatusPrompt || _currentPage != NavPage.Uninstall)
                            SafeUiInvoke(delegate { _statusBar.StatusText = msg; });
                    },
                    out jsum);

                SafeUiInvoke(delegate
                {
                    _allJunkItems = scanned;
                    _junkSummary = jsum;
                    _hasScannedJunk = true;
                    _isScanningJunk = false;
                    UpdateScanButtonForMode();
                    UpdateSidebarEntries();
                    _sidebar.RefreshDiskUsage();
                    _overviewView.UpdateSummary(_junkSummary, _lastSummary);

                    if (_currentPage != NavPage.Uninstall)
                    {
                        _statusBar.IsBusy = false;
                        ApplyFilterAndBind();
                        _statusBar.StatusText = string.Format(
                            "垃圾扫描完成 — 发现 {0} 项可清理项目，共可释放 {1}（耗时 {2} ms）",
                            jsum.TotalCount, JunkItem.FormatBytes(jsum.TotalBytes), jsum.ElapsedMs);
                    }
                    else
                    {
                        ApplyFilterAndBind();
                    }

                    if (_smokeTestMode && !_isScanning)
                    {
                        RunSmokeVerificationAndClose();
                        return;
                    }

                    if (_pendingEnrichItems != null)
                    {
                        List<SoftwareItem> ei = _pendingEnrichItems;
                        ScanSummary es = _pendingEnrichSummary;
                        CancellationToken et = _pendingEnrichToken;
                        _pendingEnrichItems = null;
                        StartEnrichWorker(ei, es, et);
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void StartScanAsync()
        {
            if (_isScanning)
                return;
            _isScanning = true;
            if (_enrichCts != null)
            {
                try { _enrichCts.Cancel(); _enrichCts.Dispose(); } catch { }
                _enrichCts = null;
            }
            _enrichCts = new CancellationTokenSource();
            CancellationToken token = _enrichCts.Token;

            UpdateScanButtonForMode();
            if (_currentPage == NavPage.Uninstall)
            {
                _statusBar.IsBusy = true;
                _statusBar.StatusText = "正在多核并发扫描系统软件清单...";
            }

            Thread t = new Thread(delegate()
            {
                long coreMs;
                List<SoftwareItem> scanned = MasterScanner.ScanFastCore(
                    _config,
                    delegate(string msg)
                    {
                        if (_currentPage == NavPage.Uninstall)
                            SafeUiInvoke(delegate { _statusBar.StatusText = msg; });
                    },
                    out coreMs);

                ScanSummary summary = MasterScanner.BuildSummary(scanned, coreMs);

                SafeUiInvoke(delegate
                {
                    OnCoreScanReady(scanned, summary, token);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnCoreScanReady(List<SoftwareItem> items, ScanSummary summary, CancellationToken token)
        {
            _allItems = items;
            _lastSummary = summary;

            UpdateSidebarEntries();
            UpdateCategoryPills();
            _overviewView.UpdateSummary(_junkSummary, _lastSummary);
            ApplyFilterAndBind();

            _isScanning = false;
            UpdateScanButtonForMode();
            bool chainedJunk = false;
            if (!_hasScannedJunk && !_isScanningJunk)
            {
                chainedJunk = true;
                StartJunkScanAsync(true);
            }

            if (_currentPage == NavPage.Uninstall)
            {
                _statusBar.StatusText = string.Format(
                    "已列出 {0} 款软件（耗时 {1} ms），正在后台加载图标与体积...",
                    summary.TotalCount, summary.ElapsedMs);
            }
            UpdateStatusStats();

            if (_smokeTestMode)
            {
                if (!_isScanningJunk && _hasScannedJunk)
                    RunSmokeVerificationAndClose();
                return;
            }

            if (chainedJunk || _isScanningJunk)
            {
                // Defer folder-size & icon disk traversal until JunkScan finishes so both scanners don't saturate SSD queues simultaneously
                _pendingEnrichItems = items;
                _pendingEnrichSummary = summary;
                _pendingEnrichToken = token;
                return;
            }

            StartEnrichWorker(items, summary, token);
        }

        private void StartEnrichWorker(List<SoftwareItem> items, ScanSummary summary, CancellationToken token)
        {
            Stopwatch enrichSw = Stopwatch.StartNew();
            Thread enrichThread = new Thread(delegate()
            {
                MasterScanner.EnrichSizesAndIconsParallel(
                    items,
                    _config,
                    token,
                    delegate(Dictionary<string, Bitmap> iconBatch)
                    {
                        if (token.IsCancellationRequested || IsDisposed || !IsHandleCreated)
                        {
                            if (iconBatch != null)
                            {
                                foreach (Bitmap b in iconBatch.Values) { try { b.Dispose(); } catch { } }
                            }
                            return;
                        }

                        SafeUiInvoke(delegate
                        {
                            if (token.IsCancellationRequested || IsDisposed)
                            {
                                if (iconBatch != null)
                                {
                                    foreach (Bitmap b in iconBatch.Values) { try { b.Dispose(); } catch { } }
                                }
                                return;
                            }
                            if (iconBatch != null)
                            {
                                _listView.SetIcons(iconBatch);
                                foreach (Bitmap b in iconBatch.Values) { try { b.Dispose(); } catch { } }
                            }
                            else
                            {
                                _listView.Invalidate();
                            }
                        });
                    });

                enrichSw.Stop();
                if (!token.IsCancellationRequested)
                {
                    SafeUiInvoke(delegate
                    {
                        if (token.IsCancellationRequested || IsDisposed) return;
                        _lastSummary.ElapsedMs = summary.ElapsedMs + enrichSw.ElapsedMilliseconds;
                        if (_currentPage == NavPage.Uninstall)
                        {
                            _statusBar.IsBusy = false;
                            _statusBar.StatusText = string.Format(
                                "软件扫描完成 — 桌面 {0} · 隐藏/系统 {1} · 商店 {2} · 绿色便携 {3}",
                                summary.DesktopCount + summary.MsiDatabaseCount,
                                summary.HiddenSystemCount,
                                summary.StoreCount,
                                summary.PortableCount);
                            _listView.SetItems(_filteredItems);
                            UpdateStatusStats();
                            UpdateActionButtons(GetSelectedSoftware());
                        }
                    });
                }
            });
            enrichThread.IsBackground = true;
            enrichThread.Start();
        }

        private void RunSmokeVerificationAndClose()
        {
            if (_allItems.Count == 0 || _allJunkItems.Count == 0)
            {
                Environment.ExitCode = 2;
            }
            else
            {
                NavigateToKey("Uninstall");
                _searchBox.Text = _allItems[0].Name;
                ApplyFilterAndBind();
                bool softOk = _listView.ItemCount >= 1;
                _searchBox.Text = "";
                NavigateToKey("JunkScan");
                ApplyFilterAndBind();
                bool junkOk = _filteredJunkItems.Count >= 1;
                Size origSize = Size;
                Size = new Size(300, 200);
                bool minEnforced = Size.Width >= 960 && Size.Height >= 620;
                Size = origSize;
                Environment.ExitCode = (softOk && junkOk && minEnforced) ? 0 : 3;
            }
            Close();
        }

        private void UpdateHeroMetrics()
        {
            if (_heroCard == null)
                return;

            bool largeOnly = (_currentPage == NavPage.LargeFiles);
            long totalBytes = 0;
            long totalFiles = 0;
            long safeBytes = 0;

            foreach (JunkItem ji in _allJunkItems)
            {
                if (largeOnly && ji.Category != JunkCategory.LargeJunkStorage)
                    continue;
                if (largeOnly || !ji.ExcludeFromGrandTotal)
                {
                    totalBytes += ji.SizeBytes;
                    if (ji.Risk == JunkRiskLevel.Safe)
                        safeBytes += ji.SizeBytes;
                }
                totalFiles += Math.Max(1, ji.FileCount);
            }

            long elapsedMs = _junkSummary != null ? _junkSummary.ElapsedMs : 0;
            string statusLine;
            if (_isScanningJunk)
                statusLine = "正在并发深度分析缓存目录、残留文件夹与大体积垃圾...";
            else if (largeOnly)
                statusLine = string.Format("共发现 {0} 个超过 {1} MB 的大体积临时文件与旧安装包", _filteredJunkItems.Count, _config.JunkLargeFileThresholdMB);
            else
                statusLine = string.Format("共汇总 {0} 项可清理目标（系统与浏览器缓存 · 孤儿目录 {1} · 注册表残留 {2} · 大体积文件）",
                    _junkSummary != null ? _junkSummary.TotalCount : 0,
                    _junkSummary != null ? _junkSummary.UselessFolderCount : 0,
                    _junkSummary != null ? _junkSummary.RegistryJunkCount : 0);

            _heroCard.UpdateMetrics(
                largeOnly ? "大体积可清理空间" : "可释放总空间",
                totalBytes,
                totalFiles,
                elapsedMs,
                safeBytes,
                largeOnly ? "一键清理安全临时项" : "一键安全清理",
                statusLine);
        }

        private void UpdateStatusStats()
        {
            if (_currentPage == NavPage.Uninstall)
            {
                _statusBar.StatsText = string.Format(
                    "耗时 {0} ms  ·  共 {1} 款软件  ·  显示 {2} 款",
                    _lastSummary.ElapsedMs, _allItems.Count, _filteredItems.Count);
                return;
            }

            long selBytes = 0;
            foreach (JunkItem ji in _filteredJunkItems)
            {
                if (ji.Checked && (_currentPage == NavPage.LargeFiles || !ji.ExcludeFromGrandTotal))
                    selBytes += ji.SizeBytes;
            }
            _statusBar.StatsText = string.Format(
                "耗时 {0} ms  ·  发现 {1} 项  ·  已选释放 {2}",
                _junkSummary.ElapsedMs, _filteredJunkItems.Count, JunkItem.FormatBytes(selBytes));
        }

        private void ApplyFilterAndBind()
        {
            string query = (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            string[] terms = string.IsNullOrEmpty(query)
                ? new string[0]
                : query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (_currentPage == NavPage.Uninstall)
            {
                _filteredItems = new List<SoftwareItem>();
                foreach (SoftwareItem it in _allItems)
                {
                    if (!MatchesCategory(it, _softwareFilter))
                        continue;
                    if (!MatchesSegment(it, _segmentFilter))
                        continue;
                    if (terms.Length > 0 && !MatchesTerms(it.GetSearchBlob(), terms))
                        continue;
                    _filteredItems.Add(it);
                }

                _listView.SetItems(_filteredItems);
                UpdateStatusStats();
                UpdateActionButtons(GetSelectedSoftware());
                return;
            }

            bool largeOnly = (_currentPage == NavPage.LargeFiles);
            _scopedJunkItems = new List<JunkItem>();
            _filteredJunkItems = new List<JunkItem>();
            foreach (JunkItem ji in _allJunkItems)
            {
                if (largeOnly && ji.Category != JunkCategory.LargeJunkStorage)
                    continue;
                if (terms.Length > 0 && !MatchesTerms(ji.GetSearchBlob(), terms))
                    continue;
                _scopedJunkItems.Add(ji);
                if (_showOnlyCheckedJunk && !ji.Checked)
                    continue;
                _filteredJunkItems.Add(ji);
            }

            if (_groupedJunkView.Visible)
            {
                _groupedJunkView.SetItems(_filteredJunkItems, largeOnly);
                _btnJunkExpandToggle.Text = _groupedJunkView.AreAnyCollapsed() ? "展开全部" : "收起分组";
            }
            UpdateHeroMetrics();
            UpdateJunkActionState();
            UpdateStatusStats();
        }

        private static bool MatchesTerms(string blob, string[] terms)
        {
            for (int i = 0; i < terms.Length; i++)
            {
                if (!blob.Contains(terms[i]))
                    return false;
            }
            return true;
        }

        private static bool MatchesCategory(SoftwareItem it, SoftwareFilterMode mode)
        {
            switch (mode)
            {
                case SoftwareFilterMode.All: return true;
                case SoftwareFilterMode.Desktop: return it.Source == SoftwareSource.DesktopRegistry || it.Source == SoftwareSource.MsiDatabase;
                case SoftwareFilterMode.HiddenSystem: return it.IsHiddenOrSystem || it.Source == SoftwareSource.HiddenOrSystem;
                case SoftwareFilterMode.StoreAppx: return it.Source == SoftwareSource.StoreAppx;
                case SoftwareFilterMode.Portable: return it.Source == SoftwareSource.PortableApp;
                case SoftwareFilterMode.PackageManager: return it.Source == SoftwareSource.PackageManager;
                case SoftwareFilterMode.Orphaned: return it.IsOrphaned;
                default: return true;
            }
        }

        private static bool MatchesSegment(SoftwareItem it, SegmentFilter seg)
        {
            switch (seg)
            {
                case SegmentFilter.HasUninstaller:
                    return !string.IsNullOrWhiteSpace(it.UninstallCommand) || !string.IsNullOrWhiteSpace(it.QuietUninstallCommand);
                case SegmentFilter.NoUninstaller:
                    return string.IsNullOrWhiteSpace(it.UninstallCommand) && string.IsNullOrWhiteSpace(it.QuietUninstallCommand);
                case SegmentFilter.LargeSize:
                    return it.EstimatedSizeKB >= 102400;
                default:
                    return true;
            }
        }

        private SoftwareItem GetSelectedSoftware()
        {
            return _listView.SelectedSoftware;
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            UpdateActionButtons(GetSelectedSoftware());
        }

        private void UpdateActionButtons(SoftwareItem item)
        {
            _detailView.Software = item;

            if (item == null || _isBusyAction)
            {
                if (item == null) _btnUninstall.Text = "卸载程序";
                _btnUninstall.Enabled = false;
                _btnQuietUninstall.Enabled = false;
                _btnForceClean.Enabled = false;
                _btnOpenDir.Enabled = false;
                _btnOpenReg.Enabled = false;
                _btnCopyDetail.Enabled = item != null;
                return;
            }

            bool hasUninstallCmd = !string.IsNullOrWhiteSpace(item.UninstallCommand) || !string.IsNullOrWhiteSpace(item.QuietUninstallCommand);
            bool canUninstall = hasUninstallCmd || item.Source == SoftwareSource.PortableApp || item.Source == SoftwareSource.StoreAppx;
            _btnUninstall.Enabled = canUninstall;
            _btnUninstall.Text = (!hasUninstallCmd && item.Source == SoftwareSource.PortableApp)
                ? "移至回收站卸载"
                : "卸载程序";

            bool hasQuiet = !string.IsNullOrWhiteSpace(item.QuietUninstallCommand) ||
                (!string.IsNullOrWhiteSpace(item.UninstallCommand) && item.UninstallCommand.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0);
            _btnQuietUninstall.Enabled = hasQuiet;
            _btnForceClean.Enabled = true;
            _btnOpenDir.Enabled = (!string.IsNullOrEmpty(item.InstallLocation) && Directory.Exists(item.InstallLocation)) ||
                                  (!string.IsNullOrEmpty(item.ExecutablePath) && File.Exists(item.ExecutablePath));
            _btnOpenReg.Enabled = !string.IsNullOrEmpty(item.RegistryKeyPath);
            _btnCopyDetail.Enabled = true;
        }

        private void OnJunkSelectionChanged(object sender, EventArgs e)
        {
            UpdateJunkActionState();
        }

        private void UpdateJunkActionState()
        {
            JunkItem sel = _groupedJunkView.SelectedJunk;
            long checkedBytes = 0;
            int checkedCount = 0;
            long totalScopeBytes = 0;

            List<JunkItem> scope = (_scopedJunkItems != null && _scopedJunkItems.Count > 0) ? _scopedJunkItems : _filteredJunkItems;
            foreach (JunkItem ji in scope)
            {
                if (_currentPage == NavPage.LargeFiles || !ji.ExcludeFromGrandTotal)
                    totalScopeBytes += ji.SizeBytes;
                if (ji.Checked)
                {
                    checkedCount++;
                    if (_currentPage == NavPage.LargeFiles || !ji.ExcludeFromGrandTotal)
                        checkedBytes += ji.SizeBytes;
                }
            }

            if (_junkSelectionSeg != null &&
                (_lastSegScopeCount != scope.Count || _lastSegCheckedCount != checkedCount || _lastSegShowChecked != _showOnlyCheckedJunk))
            {
                _lastSegScopeCount = scope.Count;
                _lastSegCheckedCount = checkedCount;
                _lastSegShowChecked = _showOnlyCheckedJunk;
                _junkSelectionSeg.SetSegments(
                    new string[]
                    {
                        string.Format("全部视图 ({0})", scope.Count),
                        string.Format("仅看已选 ({0})", checkedCount)
                    },
                    _showOnlyCheckedJunk ? 1 : 0);
            }
            if (_btnJunkClearAll != null)
                _btnJunkClearAll.Enabled = !_isBusyAction && checkedCount > 0;
            if (_btnJunkSelectAll != null)
                _btnJunkSelectAll.Enabled = !_isBusyAction && scope.Count > 0 && checkedCount < scope.Count;
            if (_btnJunkSelectSafe != null)
                _btnJunkSelectSafe.Enabled = !_isBusyAction && scope.Count > 0;

            _junkDetailPanel.SetSelection(sel, Math.Max(1L, totalScopeBytes), checkedBytes, checkedCount, _isBusyAction);
            UpdateStatusStats();
        }

        private void SelectOnlySafeJunk()
        {
            List<JunkItem> scope = _scopedJunkItems != null ? _scopedJunkItems : _filteredJunkItems;
            foreach (JunkItem ji in scope)
                ji.Checked = (ji.Risk == JunkRiskLevel.Safe);
            if (_showOnlyCheckedJunk)
                ApplyFilterAndBind();
            else
            {
                _groupedJunkView.RefreshGroupStats();
                UpdateJunkActionState();
            }
        }

        private void SelectAllVisibleJunk()
        {
            List<JunkItem> scope = _scopedJunkItems != null ? _scopedJunkItems : _filteredJunkItems;
            foreach (JunkItem ji in scope)
                ji.Checked = true;
            if (_showOnlyCheckedJunk)
                ApplyFilterAndBind();
            else
            {
                _groupedJunkView.RefreshGroupStats();
                UpdateJunkActionState();
            }
        }

        private void ClearAllVisibleJunk()
        {
            List<JunkItem> scope = _scopedJunkItems != null ? _scopedJunkItems : _filteredJunkItems;
            foreach (JunkItem ji in scope)
                ji.Checked = false;
            if (_showOnlyCheckedJunk)
            {
                _showOnlyCheckedJunk = false;
                ApplyFilterAndBind();
            }
            else
            {
                _groupedJunkView.RefreshGroupStats();
                UpdateJunkActionState();
            }
            _statusBar.StatusText = "已取消全部勾选，请在左侧逐项确认后再执行清理";
        }

        private void RunHeroQuickClean()
        {
            if (_isScanningJunk || _isBusyAction)
                return;

            List<JunkItem> safeTargets = new List<JunkItem>();
            long estBytes = 0;
            bool largeOnly = (_currentPage == NavPage.LargeFiles);

            foreach (JunkItem ji in _allJunkItems)
            {
                if (largeOnly && ji.Category != JunkCategory.LargeJunkStorage)
                    continue;
                if (ji.Risk == JunkRiskLevel.Safe)
                {
                    ji.Checked = true;
                    safeTargets.Add(ji);
                    if (largeOnly || !ji.ExcludeFromGrandTotal)
                        estBytes += ji.SizeBytes;
                }
                else
                {
                    ji.Checked = false;
                }
            }
            if (_groupedJunkView.Visible)
                _groupedJunkView.RefreshGroupStats();
            UpdateJunkActionState();

            if (safeTargets.Count == 0)
            {
                MessageBox.Show(this, "当前没有可一键清理的安全推荐项。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ExecuteJunkCleanWithConfirm(safeTargets, estBytes, "一键安全清理");
        }

        private void RunSelectedJunkClean()
        {
            if (_isScanningJunk || _isBusyAction)
                return;

            List<JunkItem> targets = new List<JunkItem>();
            long estBytes = 0;
            List<JunkItem> scope = (_scopedJunkItems != null && _scopedJunkItems.Count > 0) ? _scopedJunkItems : _filteredJunkItems;
            foreach (JunkItem ji in scope)
            {
                if (!ji.Checked) continue;
                targets.Add(ji);
                if (_currentPage == NavPage.LargeFiles || !ji.ExcludeFromGrandTotal)
                    estBytes += ji.SizeBytes;
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(this, "请先勾选要清理的垃圾项目。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ExecuteJunkCleanWithConfirm(targets, estBytes, "确认清理电脑垃圾");
        }

        private void ExecuteJunkCleanWithConfirm(List<JunkItem> targets, long estBytes, string dialogTitle)
        {
            int safeCount = 0;
            int regCount = 0;
            List<string> cautionNames = new List<string>();
            foreach (JunkItem ji in targets)
            {
                if (ji.IsRegistry)
                    regCount++;
                if (ji.Risk == JunkRiskLevel.Safe)
                    safeCount++;
                else if (cautionNames.Count < 5)
                    cautionNames.Add("· [" + FluentGroupedJunkView.GetRiskBadgeLabel(ji.Risk) + "] " + ji.Name + " (" + ji.GetFormattedSize() + ")");
            }

            StringBuilder confirmMsg = new StringBuilder();
            confirmMsg.AppendLine(string.Format("即将清理已勾选的 {0} 个项目（预计释放 {1}）：", targets.Count, JunkItem.FormatBytes(estBytes)));
            confirmMsg.AppendLine(string.Format("· 安全可删缓存/空目录：{0} 项", safeCount));
            if (regCount > 0)
                confirmMsg.AppendLine(string.Format("· 注册表孤儿残留：{0} 项（清理前自动备份 .reg）", regCount));
            if (cautionNames.Count > 0)
            {
                confirmMsg.AppendLine("\n包含需复核或高风险项目，请再次确认后再执行：");
                foreach (string cn in cautionNames)
                    confirmMsg.AppendLine(cn);
            }
            confirmMsg.AppendLine("\n提示：大文件、孤儿残留与用户核对目录将优先移入回收站；被占用的缓存文件会自动安全跳过。");

            DialogResult ans = MessageBox.Show(
                this,
                confirmMsg.ToString(),
                dialogTitle,
                MessageBoxButtons.YesNo,
                cautionNames.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
            if (ans != DialogResult.Yes)
                return;

            _isBusyAction = true;
            UpdateScanButtonForMode();
            UpdateJunkActionState();
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在清理所选电脑垃圾，请稍候...";
            IntPtr hwnd = Handle;

            Thread t = new Thread(delegate()
            {
                JunkCleanResult res = JunkCleaner.CleanItems(targets, true, hwnd, delegate(int cur, int tot, string itemName)
                {
                    SafeUiInvoke(delegate
                    {
                        _statusBar.StatusText = string.Format("正在清理 ({0}/{1}): {2}", cur, tot, itemName);
                    });
                });
                SafeUiInvoke(delegate
                {
                    _isBusyAction = false;
                    _statusBar.IsBusy = false;
                    _sidebar.RefreshDiskUsage();

                    StringBuilder rep = new StringBuilder();
                    rep.AppendLine(string.Format("本次已清理 {0} 个项目（共计 {1} 个文件/目录），", res.DeletedItemsCount, res.DeletedFilesCount));
                    rep.AppendLine(string.Format("实际释放磁盘空间：{0}", JunkItem.FormatBytes(res.FreedBytes)));
                    if (res.SkippedLockedCount > 0)
                        rep.AppendLine(string.Format("\n已自动安全跳过 {0} 个正在被占用的文件。", res.SkippedLockedCount));
                    if (res.Errors != null && res.Errors.Count > 0)
                    {
                        rep.AppendLine("\n部分项目提示：");
                        for (int i = 0; i < Math.Min(6, res.Errors.Count); i++)
                            rep.AppendLine("· " + res.Errors[i]);
                    }

                    MessageBox.Show(this, rep.ToString(), "rubbish T 清理完成", MessageBoxButtons.OK,
                        (res.Errors != null && res.Errors.Count > 0 && res.DeletedItemsCount == 0) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

                    StartJunkScanAsync(true);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void RunSelectedUninstall(bool silent)
        {
            SoftwareItem item = GetSelectedSoftware();
            if (item == null || _isScanning || _isBusyAction)
                return;

            if (item.Source == SoftwareSource.PortableApp &&
                string.IsNullOrWhiteSpace(item.UninstallCommand) &&
                string.IsNullOrWhiteSpace(item.QuietUninstallCommand))
            {
                RunSelectedForceClean();
                return;
            }

            if (item.IsOrphaned || UninstallService.IsUninstallerMissing(item))
            {
                DialogResult askClean = MessageBox.Show(
                    this,
                    string.Format("检测到“{0}”的卸载程序或安装目录已不存在（{1}）。\n是否直接打开残留清理向导，彻底移除其注册表记录与关联残留？",
                        item.Name,
                        !string.IsNullOrEmpty(item.OrphanReason) ? item.OrphanReason : "无可用卸载程序"),
                    "残余条目清理",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (askClean == DialogResult.Yes)
                    RunSelectedForceClean();
                return;
            }

            if (item.IsHiddenOrSystem)
            {
                DialogResult warn = MessageBox.Show(
                    this,
                    string.Format("“{0}”属于隐藏或系统级组件（{1}）。\n卸载系统组件或运行库可能影响依赖它的其他程序，确定继续吗？",
                        item.Name, item.HiddenReason),
                    "系统/隐藏组件确认",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (warn != DialogResult.Yes)
                    return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                string.Format("确定要{0}卸载“{1}”吗？", silent ? "静默" : "", item.Name),
                "确认卸载",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes)
                return;

            _isBusyAction = true;
            _btnUninstall.IsLoading = true;
            UpdateActionButtons(item);
            UpdateScanButtonForMode();
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在执行卸载: " + item.Name + " ...";

            Thread t = new Thread(delegate()
            {
                string msg;
                bool ok = UninstallService.ExecuteNativeUninstall(item, silent, out msg);
                // Scan leftovers in worker thread to keep UI responsive
                List<LeftoverItem> leftovers = LeftoverScanner.ScanLeftovers(item);
                SafeUiInvoke(delegate
                {
                    _isBusyAction = false;
                    _btnUninstall.IsLoading = false;
                    _statusBar.IsBusy = false;
                    _statusBar.StatusText = msg;
                    _sidebar.RefreshDiskUsage();

                    if (leftovers.Count > 0)
                    {
                        DialogResult scanAsk = MessageBox.Show(
                            this,
                            msg + string.Format("\n\n检测到仍有 {0} 项残留文件/目录或注册表痕迹，是否打开清理向导？", leftovers.Count),
                            "卸载后残留检测",
                            MessageBoxButtons.YesNo,
                            ok ? MessageBoxIcon.Question : MessageBoxIcon.Warning);
                        if (scanAsk == DialogResult.Yes)
                        {
                            using (LeftoverCleanupForm dlg = new LeftoverCleanupForm(item, leftovers))
                            {
                                dlg.ShowDialog(this);
                            }
                            _sidebar.RefreshDiskUsage();
                        }
                    }
                    else
                    {
                        MessageBox.Show(this, msg, ok ? "卸载完成" : "提示", MessageBoxButtons.OK,
                            ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    }

                    StartScanAsync();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void RunSelectedForceClean()
        {
            SoftwareItem item = GetSelectedSoftware();
            if (item == null || _isScanning || _isBusyAction)
                return;

            _isBusyAction = true;
            UpdateActionButtons(item);
            UpdateScanButtonForMode();
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在深度扫描残留目录与注册表痕迹: " + item.Name + " ...";

            Thread t = new Thread(delegate()
            {
                List<LeftoverItem> leftovers = LeftoverScanner.ScanLeftovers(item);
                SafeUiInvoke(delegate
                {
                    _isBusyAction = false;
                    _statusBar.IsBusy = false;
                    UpdateScanButtonForMode();
                    UpdateActionButtons(GetSelectedSoftware());

                    if (leftovers.Count == 0)
                    {
                        _statusBar.StatusText = "未检测到残留文件或注册表";
                        MessageBox.Show(this, "未检测到可安全清理的目录、快捷方式或卸载注册表项。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    _statusBar.StatusText = string.Format("检测到 {0} 项可清理残留痕迹", leftovers.Count);
                    using (LeftoverCleanupForm dlg = new LeftoverCleanupForm(item, leftovers))
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.DidCleanAny)
                        {
                            _sidebar.RefreshDiskUsage();
                            StartScanAsync();
                        }
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnInlineSettingsSaved(object sender, EventArgs e)
        {
            _hasScannedJunk = false;
            StartScanAsync();
            StartJunkScanAsync(true);
            NavigateToKey("JunkScan");
        }

        private void OpenSelectedJunkFolder()
        {
            JunkItem sel = _groupedJunkView.SelectedJunk;
            if (sel == null || sel.IsRecycleBin || string.IsNullOrEmpty(sel.Path))
                return;
            if (sel.IsRegistry)
            {
                string err;
                if (!UninstallService.OpenRegistryKey(sel.Path, out err))
                    MessageBox.Show(this, err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                if (Directory.Exists(sel.Path))
                    Process.Start("explorer.exe", "\"" + sel.Path + "\"");
                else if (File.Exists(sel.Path))
                    Process.Start("explorer.exe", "/select,\"" + sel.Path + "\"");
                else
                {
                    string parent = Path.GetDirectoryName(sel.Path);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                        Process.Start("explorer.exe", "\"" + parent + "\"");
                }
            }
            catch
            {
            }
        }

        private void OnOpenRegistryClick(object sender, EventArgs e)
        {
            SoftwareItem item = GetSelectedSoftware();
            if (item == null) return;
            string err;
            if (!UninstallService.OpenRegistryKey(item.RegistryKeyPath, out err))
                MessageBox.Show(this, err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnCopyDetailClick(object sender, EventArgs e)
        {
            if (_currentPage == NavPage.Uninstall)
            {
                SoftwareItem item = GetSelectedSoftware();
                if (item == null) return;
                Clipboard.SetText(BuildDetailText(item));
                _statusBar.StatusText = "已复制软件详情到剪贴板: " + item.Name;
                return;
            }

            JunkItem ji = _groupedJunkView.SelectedJunk;
            if (ji == null) return;
            Clipboard.SetText(BuildJunkDetailText(ji));
            _statusBar.StatusText = "已复制路径与风险详情到剪贴板: " + ji.Name;
        }

        private static string BuildDetailText(SoftwareItem item)
        {
            ItemAdvisory adv = SafetyAdvisor.EvaluateSoftware(item);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【名称】 " + item.Name);
            sb.AppendLine("【安全评估】 " + adv.VerdictTitle);
            sb.AppendLine("【所属类型】 " + adv.ItemType);
            sb.AppendLine("【卸载后果】 " + adv.Consequence);
            sb.AppendLine("【清理建议】 " + adv.Recommendation);
            sb.AppendLine("【分类】 " + item.GetSourceCategoryLabel());
            sb.AppendLine("【发现来源】 " + item.SourceDetail);
            if (!string.IsNullOrEmpty(item.InstallLocation))
                sb.AppendLine("【安装目录】 " + item.InstallLocation);
            if (!string.IsNullOrEmpty(item.RegistryKeyPath))
                sb.AppendLine("【注册表路径】 " + item.RegistryKeyPath);
            sb.AppendLine("【卸载命令】 " + (string.IsNullOrEmpty(item.UninstallCommand) ? "(无原生卸载命令)" : item.UninstallCommand));
            return sb.ToString();
        }

        private static string BuildJunkDetailText(JunkItem it)
        {
            ItemAdvisory adv = SafetyAdvisor.EvaluateJunk(it);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【项目】 " + it.Name);
            sb.AppendLine("【安全评级】 " + FluentGroupedJunkView.GetRiskBadgeLabel(it.Risk));
            sb.AppendLine("【类型说明】 " + adv.ItemType);
            sb.AppendLine("【删除影响】 " + adv.Consequence);
            sb.AppendLine("【占用空间】 " + it.GetFormattedSize());
            sb.AppendLine("【修改时间】 " + it.LastModified);
            sb.AppendLine("【完整路径】 " + it.Path);
            if (!string.IsNullOrEmpty(it.RegistryValueName))
                sb.AppendLine("【目标键值】 " + it.RegistryValueName);
            return sb.ToString();
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                RefreshCurrentMode();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.F && _searchBox.Visible)
            {
                _searchBox.FocusInput();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.C && (_listView.Focused || _groupedJunkView.Focused))
            {
                OnCopyDetailClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if ((_currentPage == NavPage.JunkScan || _currentPage == NavPage.LargeFiles) && e.KeyCode == Keys.Delete && _groupedJunkView.Focused)
            {
                RunSelectedJunkClean();
                e.Handled = true;
            }
            else if (_currentPage == NavPage.Uninstall && e.Shift && e.KeyCode == Keys.Delete && _listView.Focused)
            {
                RunSelectedForceClean();
                e.Handled = true;
            }
            else if (_currentPage == NavPage.Uninstall && e.KeyCode == Keys.Enter && _listView.Focused)
            {
                RunSelectedUninstall(false);
                e.Handled = true;
            }
        }

        private void OnRestartAsAdmin(object sender, EventArgs e)
        {
            try
            {
                SaveCurrentWindowBounds();
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                Close();
            }
            catch
            {
            }
        }

        private static bool IsRunningAsAdministrator()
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

        private class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.ResizeRedraw, true);
                UpdateStyles();
            }
        }
    }
}
