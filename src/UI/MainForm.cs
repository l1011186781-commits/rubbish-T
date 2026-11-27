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
        private enum FilterMode
        {
            All,
            Desktop,
            HiddenSystem,
            StoreAppx,
            Portable,
            PackageManager,
            Orphaned,
            JunkAll,
            JunkWindows,
            JunkAppCache,
            JunkFolders,
            JunkLarge
        }

        private enum SegmentFilter
        {
            All = 0,
            HasUninstaller = 1,
            NoUninstaller = 2,
            LargeSize = 3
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
                    float h = Math.Min(42f * scale, ClientSize.Height * 0.35f);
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

        // Win32 constants for frameless resize & taskbar-aware maximize
        private const int WM_GETMINMAXINFO = 0x0024;
        private const int WM_NCHITTEST = 0x0084;
        private const int HTCLIENT = 1;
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
        private List<JunkItem> _filteredJunkItems = new List<JunkItem>();
        private JunkScanSummary _junkSummary = new JunkScanSummary();

        private FilterMode _currentFilter = FilterMode.All;
        private SegmentFilter _segmentFilter = SegmentFilter.All;
        private bool _isScanning = false;
        private bool _isScanningJunk = false;
        private bool _hasScannedJunk = false;
        private bool _shownOnce = false;
        private bool _uiReady = false;
        private CancellationTokenSource _enrichCts;

        private bool IsJunkMode
        {
            get { return _currentFilter >= FilterMode.JunkAll; }
        }

        // Titlebar
        private Panel _titlebar;
        private MacButton _btnSidebarToggle;
        private MacSearchBox _searchBox;
        private System.Windows.Forms.Timer _searchTimer;
        private MacButton _btnScan;
        private MacButton _btnSettings;
        private MacButton _btnTheme;
        private MacCaptionButtons _captionButtons;
        private ToolTip _toolTip;

        // Sidebar + smooth collapse animation
        private MacSidebar _sidebar;
        private bool _sidebarCollapsed;
        private float _sidebarAnimWidth = 216f;
        private float _sidebarTargetWidth = 216f;
        private System.Windows.Forms.Timer _sidebarTimer;

        // Workspace
        private Panel _workspace;
        private Panel _subHeader;
        private MacSegmentedControl _segmented;
        private MacSoftwareListView _listView;
        private MacJunkListView _junkListView;
        private HairlineSplitter _splitter;
        private Panel _inspectorCol;
        private MacCardPanel _detailCard;
        private MacDetailView _detailView;
        private MacJunkDetailView _junkDetailView;
        private MacCardPanel _actionCard;
        private Label _lblActionTitle;

        // Software action buttons
        private MacButton _btnUninstall;
        private MacButton _btnQuietUninstall;
        private MacButton _btnForceClean;
        private MacButton _btnOpenDir;
        private MacButton _btnOpenReg;
        private MacButton _btnCopyDetail;

        // Junk action buttons
        private MacButton _btnCleanJunk;
        private MacButton _btnJunkSelectSafe;
        private MacButton _btnJunkToggleAll;
        private MacButton _btnJunkOpenDir;
        private MacButton _btnJunkToggleItem;
        private MacButton _btnJunkCopy;

        private MacStatusBar _statusBar;

        private int _rightPanelWidth = 326;
        private int _dragStartScreenX;
        private int _dragStartRightWidth;

        public MainForm(bool smokeTestMode)
        {
            _smokeTestMode = smokeTestMode;
            _config = ScanConfig.Load();
            _windowState = WindowStateConfig.Load();

            DesignTokens.SetDarkMode(_windowState.DarkMode);
            _sidebarCollapsed = _windowState.SidebarCollapsed;
            _sidebarAnimWidth = _sidebarCollapsed ? 0f : 216f;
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
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GETMINMAXINFO)
            {
                WmGetMinMaxInfo(m.HWnd, m.LParam);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                int raw = unchecked((int)m.LParam.ToInt64());
                int sx = (short)(raw & 0xFFFF);
                int sy = (short)((raw >> 16) & 0xFFFF);
                Point pt = PointToClient(new Point(sx, sy));
                int grip = DesignTokens.Scale(this, 6);
                bool left = pt.X <= grip;
                bool right = pt.X >= ClientSize.Width - grip;
                bool top = pt.Y <= grip;
                bool bottom = pt.Y >= ClientSize.Height - grip;

                if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
            }
            base.WndProc(ref m);
        }

        private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            IntPtr monitor = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
            if (monitor != IntPtr.Zero)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(monitor, ref mi))
                {
                    RECT rcWork = mi.rcWork;
                    RECT rcMonitor = mi.rcMonitor;
                    mmi.ptMaxPosition.X = rcWork.Left - rcMonitor.Left;
                    mmi.ptMaxPosition.Y = rcWork.Top - rcMonitor.Top;
                    mmi.ptMaxSize.X = rcWork.Right - rcWork.Left;
                    mmi.ptMaxSize.Y = rcWork.Bottom - rcWork.Top;
                }
            }
            Marshal.StructureToPtr(mmi, lParam, true);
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
            Text = "rubbish T — 软件卸载与电脑垃圾清理";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            MinimumSize = new Size(960, 620);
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
            FormClosing += delegate { SaveCurrentWindowBounds(); };

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 120;

            // 1. Unified Titlebar (48px)
            _titlebar = new DoubleBufferedPanel();
            _titlebar.Dock = DockStyle.Top;
            _titlebar.Height = 48;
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
            _toolTip.SetToolTip(_btnSidebarToggle, "收起/展开侧边栏");
            _titlebar.Controls.Add(_btnSidebarToggle);

            _searchBox = new MacSearchBox();
            _searchBox.PlaceholderText = "搜索软件名称、垃圾目录、缓存或路径...";
            _searchBox.TextChanged += delegate
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _titlebar.Controls.Add(_searchBox);

            _btnScan = new MacButton();
            _btnScan.Text = "软件扫描";
            _btnScan.Variant = MacButtonVariant.Secondary;
            _btnScan.IconKind = MacIconKind.Refresh;
            _btnScan.CornerRadius = 7;
            _btnScan.Font = DesignTokens.CreateSecondaryFont(true);
            _btnScan.Click += delegate { RefreshCurrentMode(); };
            _toolTip.SetToolTip(_btnScan, "扫描当前分类（软件分类扫软件，垃圾分类扫垃圾）  F5");
            _titlebar.Controls.Add(_btnScan);

            _btnSettings = new MacButton();
            _btnSettings.Text = "设置";
            _btnSettings.Variant = MacButtonVariant.Ghost;
            _btnSettings.IconKind = MacIconKind.Settings;
            _btnSettings.CornerRadius = 7;
            _btnSettings.Font = DesignTokens.CreateSecondaryFont(false);
            _btnSettings.Click += OnOpenSettings;
            _toolTip.SetToolTip(_btnSettings, "扫描设置、垃圾阈值与自定义目录");
            _titlebar.Controls.Add(_btnSettings);

            _btnTheme = new MacButton();
            _btnTheme.Variant = MacButtonVariant.Ghost;
            _btnTheme.IconOnly = true;
            _btnTheme.CornerRadius = 7;
            _btnTheme.Click += OnToggleThemeClick;
            _toolTip.SetToolTip(_btnTheme, "切换浅色 / 暗黑外观");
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

            // 2. Bottom Slim Status Bar (28px)
            _statusBar = new MacStatusBar();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = 28;
            _statusBar.StatusText = "就绪";
            Controls.Add(_statusBar);

            // 3. Left Sidebar
            _sidebar = new MacSidebar();
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = (int)_sidebarAnimWidth;
            _sidebar.IsAdmin = IsRunningAsAdministrator();
            _sidebar.CategorySelected += OnSidebarCategorySelected;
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
                LayoutBody();
            };

            // 4. Main Workspace (Fill)
            _workspace = new DoubleBufferedPanel();
            _workspace.Dock = DockStyle.Fill;
            _workspace.Resize += delegate { LayoutBody(); };
            Controls.Add(_workspace);

            // Dock order: highest index docks outermost!
            // Titlebar (top) -> StatusBar (bottom) -> Sidebar (left) -> Workspace (fill)
            _sidebar.SendToBack();
            _statusBar.SendToBack();
            _titlebar.SendToBack();
            _workspace.BringToFront();

            // SubHeader inside Workspace (Category Header + Segmented Control)
            _subHeader = new DoubleBufferedPanel();
            _subHeader.Paint += OnSubHeaderPaint;
            _workspace.Controls.Add(_subHeader);

            _segmented = new MacSegmentedControl();
            _segmented.SetSegments(new string[] { "全部", "有卸载器", "绿色/无卸载", "大体积" }, 0);
            _segmented.SelectedIndexChanged += delegate
            {
                _segmentFilter = (SegmentFilter)_segmented.SelectedIndex;
                ApplyFilterAndBind();
            };
            _subHeader.Controls.Add(_segmented);

            _listView = new MacSoftwareListView();
            _listView.SelectedIndexChanged += OnSelectionChanged;
            _listView.DoubleClick += delegate { RunSelectedUninstall(false); };
            _listView.ContextMenuStrip = BuildContextMenu();
            _workspace.Controls.Add(_listView);

            _junkListView = new MacJunkListView();
            _junkListView.Visible = false;
            _junkListView.SelectedIndexChanged += OnJunkSelectionChanged;
            _junkListView.ItemCheckedChanged += delegate { UpdateJunkActionState(); };
            _junkListView.ContextMenuStrip = BuildJunkContextMenu();
            _workspace.Controls.Add(_junkListView);

            _splitter = new HairlineSplitter();
            _splitter.MouseDown += OnSplitterMouseDown;
            _splitter.MouseMove += OnSplitterMouseMove;
            _splitter.MouseUp += OnSplitterMouseUp;
            _workspace.Controls.Add(_splitter);

            _inspectorCol = new DoubleBufferedPanel();
            _inspectorCol.Resize += delegate { LayoutInspector(); };
            _workspace.Controls.Add(_inspectorCol);

            _detailCard = new MacCardPanel();
            _detailCard.CornerRadius = 10;
            _inspectorCol.Controls.Add(_detailCard);

            _detailView = new MacDetailView();
            _detailCard.Controls.Add(_detailView);

            _junkDetailView = new MacJunkDetailView();
            _junkDetailView.Visible = false;
            _detailCard.Controls.Add(_junkDetailView);

            _actionCard = new MacCardPanel();
            _actionCard.CornerRadius = 10;
            _inspectorCol.Controls.Add(_actionCard);

            _lblActionTitle = new Label();
            _lblActionTitle.Text = "操作";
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

            // Junk cleaning action controls
            _btnCleanJunk = new MacButton();
            _btnCleanJunk.Text = "清理已选垃圾";
            _btnCleanJunk.Variant = MacButtonVariant.Destructive;
            _btnCleanJunk.IconKind = MacIconKind.Sweep;
            _btnCleanJunk.ShortcutHint = "Del";
            _btnCleanJunk.CornerRadius = 8;
            _btnCleanJunk.Font = DesignTokens.CreateBodyFont(true);
            _btnCleanJunk.Visible = false;
            _btnCleanJunk.Click += delegate { RunSelectedJunkClean(); };
            _actionCard.Controls.Add(_btnCleanJunk);

            _btnJunkSelectSafe = new MacButton();
            _btnJunkSelectSafe.Text = "仅选安全项";
            _btnJunkSelectSafe.Variant = MacButtonVariant.Secondary;
            _btnJunkSelectSafe.IconKind = MacIconKind.Check;
            _btnJunkSelectSafe.CornerRadius = 7;
            _btnJunkSelectSafe.Font = DesignTokens.CreateSecondaryFont(false);
            _btnJunkSelectSafe.Visible = false;
            _btnJunkSelectSafe.Click += delegate { SelectOnlySafeJunk(); };
            _actionCard.Controls.Add(_btnJunkSelectSafe);

            _btnJunkToggleAll = new MacButton();
            _btnJunkToggleAll.Text = "全选";
            _btnJunkToggleAll.Variant = MacButtonVariant.Secondary;
            _btnJunkToggleAll.CornerRadius = 7;
            _btnJunkToggleAll.Font = DesignTokens.CreateSecondaryFont(false);
            _btnJunkToggleAll.Visible = false;
            _btnJunkToggleAll.Click += delegate { ToggleAllVisibleJunk(); };
            _actionCard.Controls.Add(_btnJunkToggleAll);

            _btnJunkOpenDir = new MacButton();
            _btnJunkOpenDir.Text = "打开目录";
            _btnJunkOpenDir.Variant = MacButtonVariant.Secondary;
            _btnJunkOpenDir.IconKind = MacIconKind.Folder;
            _btnJunkOpenDir.CornerRadius = 7;
            _btnJunkOpenDir.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkOpenDir.Visible = false;
            _btnJunkOpenDir.Click += delegate { OpenSelectedJunkFolder(); };
            _actionCard.Controls.Add(_btnJunkOpenDir);

            _btnJunkToggleItem = new MacButton();
            _btnJunkToggleItem.Text = "勾选/取消";
            _btnJunkToggleItem.Variant = MacButtonVariant.Secondary;
            _btnJunkToggleItem.IconKind = MacIconKind.Check;
            _btnJunkToggleItem.CornerRadius = 7;
            _btnJunkToggleItem.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkToggleItem.Visible = false;
            _btnJunkToggleItem.Click += delegate { _junkListView.ToggleSelectedChecked(); };
            _actionCard.Controls.Add(_btnJunkToggleItem);

            _btnJunkCopy = new MacButton();
            _btnJunkCopy.Text = "复制详情";
            _btnJunkCopy.Variant = MacButtonVariant.Ghost;
            _btnJunkCopy.IconKind = MacIconKind.Copy;
            _btnJunkCopy.CornerRadius = 7;
            _btnJunkCopy.Font = DesignTokens.CreateCaptionFont(false);
            _btnJunkCopy.Visible = false;
            _btnJunkCopy.Click += OnCopyDetailClick;
            _actionCard.Controls.Add(_btnJunkCopy);

            UpdateSidebarEntries(new ScanSummary());
            _uiReady = true;
            LayoutAll();
            UpdateActionButtons(null);
        }

        private void ApplyThemeColors()
        {
            ThemePalette pal = DesignTokens.Current;
            BackColor = pal.WindowBg;
            ForeColor = pal.TextPrimary;
            _titlebar.BackColor = pal.TitlebarBg;
            _workspace.BackColor = pal.WorkspaceBg;
            _subHeader.BackColor = pal.WorkspaceBg;
            _inspectorCol.BackColor = pal.WorkspaceBg;
            _lblActionTitle.BackColor = pal.CardBg;
            _lblActionTitle.ForeColor = pal.TextPrimary;

            _btnTheme.IconKind = pal.IsDark ? MacIconKind.Sun : MacIconKind.Moon;
            _btnScan.CustomSurfaceColor = pal.TitlebarBg;
            _btnUninstall.CustomSurfaceColor = pal.CardBg;
            _btnQuietUninstall.CustomSurfaceColor = pal.CardBg;
            _btnForceClean.CustomSurfaceColor = pal.CardBg;
            _btnOpenDir.CustomSurfaceColor = pal.CardBg;
            _btnOpenReg.CustomSurfaceColor = pal.CardBg;
            _btnCopyDetail.CustomSurfaceColor = pal.CardBg;

            _btnCleanJunk.CustomSurfaceColor = pal.CardBg;
            _btnJunkSelectSafe.CustomSurfaceColor = pal.CardBg;
            _btnJunkToggleAll.CustomSurfaceColor = pal.CardBg;
            _btnJunkOpenDir.CustomSurfaceColor = pal.CardBg;
            _btnJunkToggleItem.CustomSurfaceColor = pal.CardBg;
            _btnJunkCopy.CustomSurfaceColor = pal.CardBg;

            _searchBox.ApplyTheme();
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
            _sidebarTargetWidth = _sidebarCollapsed ? 0f : 216f;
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

            // Bottom 1px hairline under unified titlebar
            using (Pen div = new Pen(pal.Hairline, 1f))
            {
                g.DrawLine(div, 0, _titlebar.Height - 1, _titlebar.Width, _titlebar.Height - 1);
            }

            // App logo (Electronic Trash Bin) + title "rubbish T" in left zone
            float logoSz = 22f * scale;
            float logoX = 14f * scale;
            float logoY = (_titlebar.Height - logoSz) / 2f;
            VectorIcons.Draw(g, MacIconKind.AppLogo, new RectangleF(logoX, logoY, logoSz, logoSz), pal.Accent, 1.5f * scale);

            Font tf = DesignTokens.FontTitle;
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                RectangleF tr = new RectangleF(logoX + logoSz + 9f * scale, 0, 120f * scale, _titlebar.Height);
                DesignTokens.DrawText(g, "rubbish T", tf, pal.TextPrimary, tr, sf);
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

        private void OnSubHeaderPaint(object sender, PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);
            e.Graphics.Clear(pal.WorkspaceBg);

            string title = GetActiveCategoryTitle();
            string sub;
            if (IsJunkMode)
            {
                long selBytes = 0;
                int selCount = 0;
                foreach (JunkItem ji in _filteredJunkItems)
                {
                    if (ji.Checked) { selCount++; selBytes += ji.SizeBytes; }
                }
                sub = _hasScannedJunk
                    ? string.Format("共 {0} 项 · 已选 {1} 项 (可释放 {2})", _filteredJunkItems.Count, selCount, JunkItem.FormatBytes(selBytes))
                    : "正在扫描系统缓存与无用文件夹...";
            }
            else
            {
                sub = string.Format("显示 {0} / {1} 项", _filteredItems.Count, _allItems.Count);
            }

            Font tf = DesignTokens.FontSection;
            Font sfFont = DesignTokens.FontCaption;
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                SizeF tsz = e.Graphics.MeasureString(title, tf);
                RectangleF tr = new RectangleF(2f * scale, 0, tsz.Width + 6f * scale, _subHeader.Height);
                DesignTokens.DrawText(e.Graphics, title, tf, pal.TextPrimary, tr, sf);

                float maxSubW = Math.Max(60f, _segmented.Left - tr.Right - 14f * scale);
                RectangleF sr = new RectangleF(tr.Right + 6f * scale, 1f * scale, maxSubW, _subHeader.Height);
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                DesignTokens.DrawText(e.Graphics, sub, sfFont, pal.TextMuted, sr, sf);
            }
        }

        private string GetActiveCategoryTitle()
        {
            switch (_currentFilter)
            {
                case FilterMode.Desktop: return "桌面程序";
                case FilterMode.HiddenSystem: return "隐藏与系统组件";
                case FilterMode.StoreAppx: return "Microsoft Store / MSIX";
                case FilterMode.Portable: return "绿色与便携软件";
                case FilterMode.PackageManager: return "包管理器与游戏平台";
                case FilterMode.Orphaned: return "异常与失效条目";
                case FilterMode.JunkAll: return "全部电脑垃圾与缓存";
                case FilterMode.JunkWindows: return "Windows 系统缓存与转储";
                case FilterMode.JunkAppCache: return "应用与浏览器缓存";
                case FilterMode.JunkFolders: return "无用文件夹与孤儿残留";
                case FilterMode.JunkLarge: return "大体积无用存储与安装包";
                default: return "全部软件";
            }
        }

        private void LayoutAll()
        {
            LayoutTitlebar();
            float scale = DesignTokens.GetDpiScale(this);
            _sidebar.Width = Math.Max(0, (int)Math.Round(_sidebarAnimWidth * scale));
            _sidebar.Visible = _sidebar.Width > 2;
            _statusBar.Height = DesignTokens.Scale(scale, 28);
            LayoutBody();
        }

        private void LayoutTitlebar()
        {
            if (!_uiReady || _titlebar == null || _searchBox == null || _captionButtons == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int th = DesignTokens.Scale(scale, 48);
            _titlebar.Height = th;

            int btnH = DesignTokens.Scale(scale, 30);
            int topY = (th - btnH) / 2;
            int gap = DesignTokens.Scale(scale, 6);

            int toggleX = DesignTokens.Scale(scale, 148);
            int toggleSz = DesignTokens.Scale(scale, 30);
            _btnSidebarToggle.SetBounds(toggleX, topY, toggleSz, btnH);

            int capW = DesignTokens.Scale(scale, 108);
            int capH = DesignTokens.Scale(scale, 34);
            _captionButtons.SetBounds(_titlebar.ClientSize.Width - capW - DesignTokens.Scale(scale, 6), (th - capH) / 2, capW, capH);

            int themeW = DesignTokens.Scale(scale, 32);
            int settingsW = DesignTokens.Scale(scale, 76);
            int scanW = DesignTokens.Scale(scale, 98);

            int cursorRight = _captionButtons.Left - DesignTokens.Scale(scale, 10);
            _btnTheme.SetBounds(cursorRight - themeW, topY, themeW, btnH);
            cursorRight = _btnTheme.Left - gap;

            _btnSettings.SetBounds(cursorRight - settingsW, topY, settingsW, btnH);
            cursorRight = _btnSettings.Left - gap;

            _btnScan.SetBounds(cursorRight - scanW, topY, scanW, btnH);

            int searchLeft = Math.Max(_btnSidebarToggle.Right + DesignTokens.Scale(scale, 12), DesignTokens.Scale(scale, 194));
            int searchRight = _btnScan.Left - DesignTokens.Scale(scale, 12);
            int searchW = Math.Max(DesignTokens.Scale(scale, 180), Math.Min(DesignTokens.Scale(scale, 460), searchRight - searchLeft));
            int searchH = DesignTokens.Scale(scale, 32);
            _searchBox.SetBounds(searchLeft, (th - searchH) / 2, searchW, searchH);
        }

        private void LayoutBody()
        {
            if (!_uiReady || _workspace == null || _subHeader == null || _listView == null || _inspectorCol == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int padX = DesignTokens.Scale(scale, 12);
            int padBottom = DesignTokens.Scale(scale, 10);
            int subH = DesignTokens.Scale(scale, 38);
            int splitW = DesignTokens.Scale(scale, 8);

            int w = _workspace.ClientSize.Width;
            int h = _workspace.ClientSize.Height;
            if (w < 100 || h < 100) return;

            _subHeader.SetBounds(padX, DesignTokens.Scale(scale, 4), Math.Max(100, w - padX * 2), subH);
            int segW = DesignTokens.Scale(scale, 316);
            int segH = DesignTokens.Scale(scale, 26);
            _segmented.SetBounds(Math.Max(0, _subHeader.Width - segW), (subH - segH) / 2, segW, segH);

            int bodyTop = _subHeader.Bottom + DesignTokens.Scale(scale, 2);
            int bodyH = Math.Max(120, h - bodyTop - padBottom);
            int usableW = Math.Max(200, w - padX * 2);

            int minRight = DesignTokens.Scale(scale, 300);
            int minLeft = DesignTokens.Scale(scale, 420);
            int rightW = DesignTokens.Scale(scale, _rightPanelWidth);
            if (usableW - rightW - splitW < minLeft)
                rightW = Math.Max(minRight, usableW - minLeft - splitW);
            rightW = Math.Max(minRight, Math.Min(rightW, usableW - minLeft - splitW));

            int leftW = Math.Max(200, usableW - rightW - splitW);
            _listView.SetBounds(padX, bodyTop, leftW, bodyH);
            _junkListView.SetBounds(padX, bodyTop, leftW, bodyH);
            _splitter.SetBounds(padX + leftW, bodyTop, splitW, bodyH);
            _inspectorCol.SetBounds(padX + leftW + splitW, bodyTop, rightW, bodyH);
            LayoutInspector();
        }

        private void LayoutInspector()
        {
            if (!_uiReady || _inspectorCol == null || _detailCard == null || _actionCard == null)
                return;
            float scale = DesignTokens.GetDpiScale(this);
            int gap = DesignTokens.Scale(scale, 10);
            int w = Math.Max(120, _inspectorCol.ClientSize.Width);
            int h = Math.Max(200, _inspectorCol.ClientSize.Height);

            int actionH = DesignTokens.Scale(scale, 168);
            int detailH = Math.Max(120, h - actionH - gap);

            _detailCard.SetBounds(0, 0, w, detailH);
            int pad = DesignTokens.Scale(scale, 14);
            int dvW = Math.Max(60, _detailCard.ClientSize.Width - pad * 2);
            int dvH = Math.Max(60, _detailCard.ClientSize.Height - pad * 2);
            _detailView.SetBounds(pad, pad, dvW, dvH);
            _junkDetailView.SetBounds(pad, pad, dvW, dvH);

            _actionCard.SetBounds(0, detailH + gap, w, actionH);

            int aw = Math.Max(80, _actionCard.ClientSize.Width - pad * 2);
            int gapX = DesignTokens.Scale(scale, 6);
            int y = DesignTokens.Scale(scale, 12);

            _lblActionTitle.Location = new Point(pad, y);
            y += DesignTokens.Scale(scale, 24);

            // Row 1: Primary (36px height including 3px focus ring margin)
            int row1Y = y;
            int row1H = DesignTokens.Scale(scale, 38);
            _btnUninstall.SetBounds(pad - 2, row1Y, aw + 4, row1H);
            _btnCleanJunk.SetBounds(pad - 2, row1Y, aw + 4, row1H);
            y += DesignTokens.Scale(scale, 42);

            // Row 2: Secondary + Destructive / SelectSafe + ToggleAll
            int quietW = Math.Max(82, (int)(aw * 0.34f));
            int halfW = Math.Max(90, (aw - gapX) / 2);
            int row2H = DesignTokens.Scale(scale, 34);
            _btnQuietUninstall.SetBounds(pad - 2, y, quietW + 2, row2H);
            _btnForceClean.SetBounds(pad + quietW + gapX - 2, y, Math.Max(90, aw - quietW - gapX) + 4, row2H);
            _btnJunkSelectSafe.SetBounds(pad - 2, y, halfW + 2, row2H);
            _btnJunkToggleAll.SetBounds(pad + halfW + gapX - 2, y, aw - halfW - gapX + 4, row2H);
            y += DesignTokens.Scale(scale, 38);

            // Row 3: 3 Compact Utility Actions ([0.355, 0.290, 0.355])
            int wDir = Math.Max(78, (int)Math.Round(aw * 0.355f));
            int wReg = Math.Max(68, (int)Math.Round(aw * 0.290f));
            int wCopy = Math.Max(78, aw - wDir - wReg - gapX * 2);
            int row3H = DesignTokens.Scale(scale, 32);
            _btnOpenDir.SetBounds(pad - 2, y, wDir + 2, row3H);
            _btnOpenReg.SetBounds(pad + wDir + gapX - 2, y, wReg + 2, row3H);
            _btnCopyDetail.SetBounds(pad + wDir + wReg + gapX * 2 - 2, y, wCopy + 4, row3H);

            _btnJunkOpenDir.SetBounds(pad - 2, y, wDir + 2, row3H);
            _btnJunkToggleItem.SetBounds(pad + wDir + gapX - 2, y, wReg + 2, row3H);
            _btnJunkCopy.SetBounds(pad + wDir + wReg + gapX * 2 - 2, y, wCopy + 4, row3H);
        }

        private void OnSplitterMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _splitter.IsDragging = true;
                _dragStartScreenX = Control.MousePosition.X;
                _dragStartRightWidth = _inspectorCol.Width;
            }
        }

        private void OnSplitterMouseMove(object sender, MouseEventArgs e)
        {
            if (_splitter.IsDragging)
            {
                float scale = DesignTokens.GetDpiScale(this);
                int dx = Control.MousePosition.X - _dragStartScreenX;
                int newRightScaled = _dragStartRightWidth - dx;
                _rightPanelWidth = Math.Max(300, (int)Math.Round(newRightScaled / scale));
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
            if (_windowState != null && _windowState.HasSavedBounds)
            {
                Rectangle candidate = new Rectangle(_windowState.X, _windowState.Y, _windowState.Width, _windowState.Height);
                bool visibleOnAnyScreen = false;
                foreach (Screen scr in Screen.AllScreens)
                {
                    Rectangle inter = Rectangle.Intersect(scr.WorkingArea, candidate);
                    if (inter.Width >= 240 && inter.Height >= 180)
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
                    Size = new Size(Math.Max(MinimumSize.Width, _windowState.Width), Math.Max(MinimumSize.Height, _windowState.Height));
                }

                if (_windowState.SplitterDistance >= 280)
                    _rightPanelWidth = _windowState.SplitterDistance;

                if (_windowState.IsMaximized)
                    WindowState = FormWindowState.Maximized;
            }
            else
            {
                Size = new Size(1360, 820);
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
                if (bounds.Width >= 600 && bounds.Height >= 400)
                {
                    _windowState.X = bounds.X;
                    _windowState.Y = bounds.Y;
                    _windowState.Width = bounds.Width;
                    _windowState.Height = bounds.Height;
                    _windowState.HasSavedBounds = true;
                }
                _windowState.IsMaximized = isMax;
                _windowState.SplitterDistance = _rightPanelWidth;
                _windowState.DarkMode = DesignTokens.Current.IsDark;
                _windowState.SidebarCollapsed = _sidebarCollapsed;
                _windowState.Save();
            }
            catch
            {
            }
        }

        private void OnMainFormShown(object sender, EventArgs e)
        {
            LayoutAll();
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

        private void OnSidebarCategorySelected(object sender, string key)
        {
            FilterMode next = (FilterMode)Enum.Parse(typeof(FilterMode), key);
            SwitchCategory(next);
        }

        private void RefreshCurrentMode()
        {
            if (IsJunkMode)
                StartJunkScanAsync(true);
            else
                StartScanAsync();
        }

        private void UpdateScanButtonForMode()
        {
            if (_btnScan == null)
                return;

            if (IsJunkMode)
            {
                _btnScan.Text = "垃圾扫描";
                _btnScan.IconKind = MacIconKind.Sweep;
                _btnScan.IsLoading = _isScanningJunk;
                _toolTip.SetToolTip(_btnScan, "扫描 Windows 缓存、QQ/微信等软件缓存与无用文件夹  F5");
            }
            else
            {
                _btnScan.Text = "软件扫描";
                _btnScan.IconKind = MacIconKind.Refresh;
                _btnScan.IsLoading = _isScanning;
                _toolTip.SetToolTip(_btnScan, "全盘扫描桌面软件、商店应用、包管理与绿色软件  F5");
            }
        }

        private void SwitchCategory(FilterMode next)
        {
            bool wasJunk = IsJunkMode;
            _currentFilter = next;
            bool nowJunk = IsJunkMode;

            if (wasJunk != nowJunk)
            {
                _segmentFilter = SegmentFilter.All;
                if (nowJunk)
                    _segmented.SetSegments(new string[] { "全部", "安全可删", "建议核对", "大体积" }, 0);
                else
                    _segmented.SetSegments(new string[] { "全部", "有卸载器", "绿色/无卸载", "大体积" }, 0);

                UpdateModeVisibility();
            }
            else
            {
                UpdateScanButtonForMode();
            }

            if (nowJunk && !_hasScannedJunk && !_isScanningJunk)
                StartJunkScanAsync(true);

            ApplyFilterAndBind();
        }

        private void UpdateModeVisibility()
        {
            bool j = IsJunkMode;
            _listView.Visible = !j;
            _junkListView.Visible = j;
            _detailView.Visible = !j;
            _junkDetailView.Visible = j;

            _lblActionTitle.Text = j ? "垃圾清理操作" : "操作";
            UpdateScanButtonForMode();

            _btnUninstall.Visible = !j;
            _btnQuietUninstall.Visible = !j;
            _btnForceClean.Visible = !j;
            _btnOpenDir.Visible = !j;
            _btnOpenReg.Visible = !j;
            _btnCopyDetail.Visible = !j;

            _btnCleanJunk.Visible = j;
            _btnJunkSelectSafe.Visible = j;
            _btnJunkToggleAll.Visible = j;
            _btnJunkOpenDir.Visible = j;
            _btnJunkToggleItem.Visible = j;
            _btnJunkCopy.Visible = j;

            if (j)
                UpdateJunkActionState();
            else
                UpdateActionButtons(GetSelectedSoftware());
        }

        private void UpdateSidebarEntries(ScanSummary s)
        {
            List<MacSidebar.SidebarEntry> list = new List<MacSidebar.SidebarEntry>();
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "All", Title = "全部软件", Icon = MacIconKind.AllApps, Count = s.TotalCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "Desktop", Title = "桌面程序", Icon = MacIconKind.Desktop, Count = s.DesktopCount + s.MsiDatabaseCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "HiddenSystem", Title = "隐藏/系统", Icon = MacIconKind.HiddenSystem, Count = s.HiddenSystemCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "StoreAppx", Title = "商店应用", Icon = MacIconKind.StoreBag, Count = s.StoreCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "Portable", Title = "绿色/便携", Icon = MacIconKind.PortableBox, Count = s.PortableCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "PackageManager", Title = "包管理/游戏", Icon = MacIconKind.PackageMgr, Count = s.PackageManagerCount });
            list.Add(new MacSidebar.SidebarEntry { Section = "软件管理", Key = "Orphaned", Title = "异常/失效", Icon = MacIconKind.WarningOrphan, Count = s.OrphanedCount, IsDangerBadge = true });

            JunkScanSummary js = _junkSummary ?? new JunkScanSummary();
            list.Add(new MacSidebar.SidebarEntry
            {
                Section = "电脑垃圾清理",
                Key = "JunkAll",
                Title = "全部垃圾",
                Icon = MacIconKind.JunkAll,
                Count = js.TotalCount,
                BadgeText = _hasScannedJunk ? JunkItem.FormatBytes(js.TotalBytes) : "...",
                IsAccentBadge = true
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Section = "电脑垃圾清理",
                Key = "JunkWindows",
                Title = "系统缓存",
                Icon = MacIconKind.JunkCache,
                Count = js.WindowsCacheCount,
                BadgeText = _hasScannedJunk && js.WindowsCacheBytes > 0 ? JunkItem.FormatBytes(js.WindowsCacheBytes) : null
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Section = "电脑垃圾清理",
                Key = "JunkAppCache",
                Title = "应用缓存",
                Icon = MacIconKind.JunkBrowser,
                Count = js.AppCacheCount,
                BadgeText = _hasScannedJunk && js.AppCacheBytes > 0 ? JunkItem.FormatBytes(js.AppCacheBytes) : null
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Section = "电脑垃圾清理",
                Key = "JunkFolders",
                Title = "无用文件夹",
                Icon = MacIconKind.JunkFolder,
                Count = js.UselessFolderCount
            });
            list.Add(new MacSidebar.SidebarEntry
            {
                Section = "电脑垃圾清理",
                Key = "JunkLarge",
                Title = "大体积存储",
                Icon = MacIconKind.JunkStorage,
                Count = js.LargeStorageCount,
                BadgeText = _hasScannedJunk && js.LargeStorageBytes > 0 ? JunkItem.FormatBytes(js.LargeStorageBytes) : null
            });

            _sidebar.SetEntries(list);
        }

        private ContextMenuStrip BuildJunkContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new MacContextMenuRenderer();

            ToolStripMenuItem mToggle = new ToolStripMenuItem("勾选 / 取消勾选此项", null, delegate { _junkListView.ToggleSelectedChecked(); });
            mToggle.ShortcutKeyDisplayString = "Space";
            ToolStripMenuItem mOpen = new ToolStripMenuItem("打开所在目录", null, delegate { OpenSelectedJunkFolder(); });
            ToolStripMenuItem mSafeOnly = new ToolStripMenuItem("仅选择“安全可删”项", null, delegate { SelectOnlySafeJunk(); });
            ToolStripMenuItem mToggleAll = new ToolStripMenuItem("全选 / 取消全选", null, delegate { ToggleAllVisibleJunk(); });
            ToolStripMenuItem mCopy = new ToolStripMenuItem("复制垃圾详情与路径", null, OnCopyDetailClick);
            mCopy.ShortcutKeyDisplayString = "Ctrl+C";

            menu.Items.AddRange(new ToolStripItem[]
            {
                mToggle, mOpen,
                new ToolStripSeparator(),
                mSafeOnly, mToggleAll,
                new ToolStripSeparator(),
                mCopy
            });
            return menu;
        }

        private void StartJunkScanAsync(bool updateStatusPrompt)
        {
            if (_isScanningJunk)
                return;
            _isScanningJunk = true;

            if (updateStatusPrompt || IsJunkMode)
            {
                UpdateScanButtonForMode();
                _statusBar.IsBusy = true;
                _statusBar.StatusText = "正在多核扫描 Windows 缓存、QQ/微信及软件缓存与无用文件夹...";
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
                        try
                        {
                            if ((updateStatusPrompt || IsJunkMode) && !IsDisposed && IsHandleCreated)
                                BeginInvoke(new Action(delegate { _statusBar.StatusText = msg; }));
                        }
                        catch { }
                    },
                    out jsum);

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _allJunkItems = scanned;
                            _junkSummary = jsum;
                            _hasScannedJunk = true;
                            _isScanningJunk = false;
                            UpdateScanButtonForMode();
                            UpdateSidebarEntries(_lastSummary);

                            if (IsJunkMode)
                            {
                                _statusBar.IsBusy = false;
                                ApplyFilterAndBind();
                                _statusBar.StatusText = string.Format(
                                    "垃圾扫描完成 — 发现 {0} 项可清理项目，总计 {1}（耗时 {2} ms）",
                                    jsum.TotalCount, JunkItem.FormatBytes(jsum.TotalBytes), jsum.ElapsedMs);
                            }
                            else
                            {
                                _subHeader.Invalidate();
                            }
                        }));
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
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
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在多核并发扫描软件清单...";

            Thread t = new Thread(delegate()
            {
                long coreMs;
                List<SoftwareItem> scanned = MasterScanner.ScanFastCore(
                    _config,
                    delegate(string msg)
                    {
                        try
                        {
                            if (!IsDisposed && IsHandleCreated)
                                BeginInvoke(new Action(delegate { _statusBar.StatusText = msg; }));
                        }
                        catch
                        {
                        }
                    },
                    out coreMs);

                ScanSummary summary = MasterScanner.BuildSummary(scanned, coreMs);

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            OnCoreScanReady(scanned, summary, token);
                        }));
                    }
                }
                catch
                {
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnCoreScanReady(List<SoftwareItem> items, ScanSummary summary, CancellationToken token)
        {
            _allItems = items;
            _lastSummary = summary;

            UpdateSidebarEntries(summary);
            ApplyFilterAndBind();

            _isScanning = false;
            UpdateScanButtonForMode();
            _statusBar.StatusText = string.Format(
                "已列出 {0} 项（首屏耗时 {1} ms），正在后台并发加载图标与空间...",
                summary.TotalCount, summary.ElapsedMs);
            UpdateStatusStats();

            if (_smokeTestMode)
            {
                _statusBar.IsBusy = false;
                RunSmokeVerificationAndClose();
                return;
            }

            // Stage 2: Multi-core parallel icon & directory size enrichment
            Stopwatch enrichSw = Stopwatch.StartNew();
            Thread enrichThread = new Thread(delegate()
            {
                MasterScanner.EnrichSizesAndIconsParallel(
                    items,
                    _config,
                    token,
                    delegate(Dictionary<string, Bitmap> iconBatch)
                    {
                        try
                        {
                            if (token.IsCancellationRequested || IsDisposed || !IsHandleCreated)
                            {
                                if (iconBatch != null)
                                {
                                    foreach (Bitmap b in iconBatch.Values) { try { b.Dispose(); } catch { } }
                                }
                                return;
                            }

                            BeginInvoke(new Action(delegate
                            {
                                if (token.IsCancellationRequested || IsDisposed)
                                    return;
                                if (iconBatch != null)
                                {
                                    _listView.SetIcons(iconBatch);
                                    foreach (Bitmap b in iconBatch.Values) { try { b.Dispose(); } catch { } }
                                }
                                else
                                {
                                    _listView.Invalidate();
                                }
                            }));
                        }
                        catch
                        {
                        }
                    });

                enrichSw.Stop();
                if (!token.IsCancellationRequested)
                {
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (token.IsCancellationRequested || IsDisposed) return;
                                _lastSummary.ElapsedMs = summary.ElapsedMs + enrichSw.ElapsedMilliseconds;
                                _statusBar.IsBusy = false;
                                _statusBar.StatusText = string.Format(
                                    "扫描完成 — 桌面 {0} · 隐藏/系统 {1} · 商店 {2} · 绿色便携 {3}",
                                    summary.DesktopCount + summary.MsiDatabaseCount,
                                    summary.HiddenSystemCount,
                                    summary.StoreCount,
                                    summary.PortableCount);
                                _listView.SetItems(_filteredItems);
                                UpdateStatusStats();
                                UpdateActionButtons(GetSelectedSoftware());
                                if (!_hasScannedJunk && !_isScanningJunk)
                                    StartJunkScanAsync(false);
                            }));
                        }
                    }
                    catch
                    {
                    }
                }
            });
            enrichThread.IsBackground = true;
            enrichThread.Start();
        }

        private void RunSmokeVerificationAndClose()
        {
            if (_allItems.Count == 0 || _listView.ItemCount == 0)
            {
                Environment.ExitCode = 2;
            }
            else
            {
                _searchBox.Text = _allItems[0].Name;
                ApplyFilterAndBind();
                bool searchOk = _listView.ItemCount >= 1;
                _searchBox.Text = "";
                ApplyFilterAndBind();
                Environment.ExitCode = searchOk ? 0 : 3;
            }
            Close();
        }

        private void UpdateStatusStats()
        {
            if (IsJunkMode)
            {
                long selBytes = 0;
                foreach (JunkItem ji in _filteredJunkItems)
                {
                    if (ji.Checked) selBytes += ji.SizeBytes;
                }
                _statusBar.StatsText = string.Format(
                    "耗时 {0} ms  ·  发现 {1} 项  ·  已选释放 {2}",
                    _junkSummary.ElapsedMs, _filteredJunkItems.Count, JunkItem.FormatBytes(selBytes));
                return;
            }

            _statusBar.StatsText = string.Format(
                "耗时 {0} ms  ·  共 {1} 项  ·  显示 {2} 项",
                _lastSummary.ElapsedMs, _allItems.Count, _filteredItems.Count);
        }

        private void ApplyFilterAndBind()
        {
            string query = (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            string[] terms = string.IsNullOrEmpty(query)
                ? new string[0]
                : query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (IsJunkMode)
            {
                _filteredJunkItems = new List<JunkItem>();
                foreach (JunkItem ji in _allJunkItems)
                {
                    if (!MatchesJunkCategory(ji, _currentFilter))
                        continue;
                    if (!MatchesJunkSegment(ji, _segmentFilter))
                        continue;
                    if (terms.Length > 0)
                    {
                        string blob = ji.GetSearchBlob();
                        bool allMatch = true;
                        for (int i = 0; i < terms.Length; i++)
                        {
                            if (!blob.Contains(terms[i]))
                            {
                                allMatch = false;
                                break;
                            }
                        }
                        if (!allMatch)
                            continue;
                    }
                    _filteredJunkItems.Add(ji);
                }

                _junkListView.SetItems(_filteredJunkItems);
                _subHeader.Invalidate();
                UpdateStatusStats();
                UpdateJunkActionState();
                return;
            }

            _filteredItems = new List<SoftwareItem>();
            foreach (SoftwareItem it in _allItems)
            {
                if (!MatchesCategory(it, _currentFilter))
                    continue;
                if (!MatchesSegment(it, _segmentFilter))
                    continue;
                if (terms.Length > 0)
                {
                    string blob = it.GetSearchBlob();
                    bool allMatch = true;
                    for (int i = 0; i < terms.Length; i++)
                    {
                        if (!blob.Contains(terms[i]))
                        {
                            allMatch = false;
                            break;
                        }
                    }
                    if (!allMatch)
                        continue;
                }
                _filteredItems.Add(it);
            }

            _listView.SetItems(_filteredItems);
            _subHeader.Invalidate();
            UpdateStatusStats();
            UpdateActionButtons(GetSelectedSoftware());
        }

        private static bool MatchesJunkCategory(JunkItem ji, FilterMode mode)
        {
            switch (mode)
            {
                case FilterMode.JunkWindows: return ji.Category == JunkCategory.WindowsCache;
                case FilterMode.JunkAppCache: return ji.Category == JunkCategory.AppAndBrowserCache;
                case FilterMode.JunkFolders: return ji.Category == JunkCategory.UselessFolders;
                case FilterMode.JunkLarge: return ji.Category == JunkCategory.LargeJunkStorage;
                default: return true;
            }
        }

        private static bool MatchesJunkSegment(JunkItem ji, SegmentFilter seg)
        {
            switch (seg)
            {
                case SegmentFilter.HasUninstaller: return ji.Risk == JunkRiskLevel.Safe;
                case SegmentFilter.NoUninstaller: return ji.Risk != JunkRiskLevel.Safe;
                case SegmentFilter.LargeSize: return ji.SizeBytes >= 50L * 1024 * 1024;
                default: return true;
            }
        }

        private bool MatchesCategory(SoftwareItem it, FilterMode mode)
        {
            switch (mode)
            {
                case FilterMode.All: return true;
                case FilterMode.Desktop: return it.Source == SoftwareSource.DesktopRegistry || it.Source == SoftwareSource.MsiDatabase;
                case FilterMode.HiddenSystem: return it.IsHiddenOrSystem || it.Source == SoftwareSource.HiddenOrSystem;
                case FilterMode.StoreAppx: return it.Source == SoftwareSource.StoreAppx;
                case FilterMode.Portable: return it.Source == SoftwareSource.PortableApp;
                case FilterMode.PackageManager: return it.Source == SoftwareSource.PackageManager;
                case FilterMode.Orphaned: return it.IsOrphaned;
                default: return true;
            }
        }

        private bool MatchesSegment(SoftwareItem it, SegmentFilter seg)
        {
            switch (seg)
            {
                case SegmentFilter.HasUninstaller:
                    return !string.IsNullOrWhiteSpace(it.UninstallCommand) || !string.IsNullOrWhiteSpace(it.QuietUninstallCommand);
                case SegmentFilter.NoUninstaller:
                    return string.IsNullOrWhiteSpace(it.UninstallCommand) && string.IsNullOrWhiteSpace(it.QuietUninstallCommand);
                case SegmentFilter.LargeSize:
                    return it.EstimatedSizeKB >= 102400; // >= 100 MB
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

            if (item == null)
            {
                _btnUninstall.Text = "卸载程序";
                _btnUninstall.Enabled = false;
                _btnQuietUninstall.Enabled = false;
                _btnForceClean.Enabled = false;
                _btnOpenDir.Enabled = false;
                _btnOpenReg.Enabled = false;
                _btnCopyDetail.Enabled = false;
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

        private string BuildDetailText(SoftwareItem item)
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
            if (!string.IsNullOrEmpty(item.HiddenReason))
                sb.AppendLine("【通常被隐藏原因】 " + item.HiddenReason);
            if (item.IsOrphaned)
                sb.AppendLine("【异常警示】 " + item.OrphanReason);
            sb.AppendLine("【发布者】 " + (string.IsNullOrEmpty(item.Publisher) ? "-" : item.Publisher));
            sb.AppendLine("【版本】 " + (string.IsNullOrEmpty(item.Version) ? "-" : item.Version));
            sb.AppendLine("【估计大小】 " + item.GetFormattedSize());
            sb.AppendLine("【安装日期】 " + (string.IsNullOrEmpty(item.InstallDate) ? "-" : item.InstallDate));
            sb.AppendLine("【安装目录】 " + (string.IsNullOrEmpty(item.InstallLocation) ? "-" : item.InstallLocation));
            if (!string.IsNullOrEmpty(item.ExecutablePath))
                sb.AppendLine("【主程序】 " + item.ExecutablePath);
            if (!string.IsNullOrEmpty(item.RegistryKeyPath))
                sb.AppendLine("【注册表路径】 " + item.RegistryKeyPath);
            if (!string.IsNullOrEmpty(item.PackageFullName))
                sb.AppendLine("【包标识】 " + item.PackageFullName);
            if (!string.IsNullOrEmpty(item.ProductCode))
                sb.AppendLine("【MSI 产品代码】 " + item.ProductCode);
            sb.AppendLine("【卸载命令】 " + (string.IsNullOrEmpty(item.UninstallCommand) ? "(无原生卸载命令)" : item.UninstallCommand));
            if (!string.IsNullOrEmpty(item.QuietUninstallCommand))
                sb.AppendLine("【静默卸载命令】 " + item.QuietUninstallCommand);
            if (item.ExtraSources != null && item.ExtraSources.Count > 0)
                sb.AppendLine("【关联重复源】 " + string.Join("; ", item.ExtraSources.ToArray()));
            if (item.ShortcutPaths != null && item.ShortcutPaths.Count > 0)
                sb.AppendLine("【关联快捷方式】\r\n  " + string.Join("\r\n  ", item.ShortcutPaths.ToArray()));
            return sb.ToString();
        }

        private void RunSelectedUninstall(bool silent)
        {
            SoftwareItem item = GetSelectedSoftware();
            if (item == null || _isScanning)
                return;

            if (item.Source == SoftwareSource.PortableApp &&
                string.IsNullOrWhiteSpace(item.UninstallCommand) &&
                string.IsNullOrWhiteSpace(item.QuietUninstallCommand))
            {
                RunSelectedForceClean();
                return;
            }

            // If entry is orphaned/missing its uninstaller (e.g. broken red item), route straight to leftover cleanup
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

            _btnUninstall.IsLoading = true;
            _btnQuietUninstall.Enabled = false;
            _btnForceClean.Enabled = false;
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在执行卸载: " + item.Name + " ...";

            Thread t = new Thread(delegate()
            {
                string msg;
                bool ok = UninstallService.ExecuteNativeUninstall(item, silent, out msg);
                BeginInvoke(new Action(delegate
                {
                    _btnUninstall.IsLoading = false;
                    _statusBar.IsBusy = false;
                    _statusBar.StatusText = msg;

                    List<LeftoverItem> leftovers = LeftoverScanner.ScanLeftovers(item);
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
                        }
                    }
                    else
                    {
                        MessageBox.Show(this, msg, ok ? "卸载完成" : "提示", MessageBoxButtons.OK,
                            ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    }

                    StartScanAsync();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        private void RunSelectedForceClean()
        {
            SoftwareItem item = GetSelectedSoftware();
            if (item == null || _isScanning)
                return;

            List<LeftoverItem> leftovers = LeftoverScanner.ScanLeftovers(item);
            if (leftovers.Count == 0)
            {
                MessageBox.Show(this, "未检测到可安全清理的目录、快捷方式或卸载注册表项。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (LeftoverCleanupForm dlg = new LeftoverCleanupForm(item, leftovers))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.DidCleanAny)
                {
                    StartScanAsync();
                }
            }
        }

        private void OnOpenSettings(object sender, EventArgs e)
        {
            using (CustomFoldersForm dlg = new CustomFoldersForm(_config))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _hasScannedJunk = false;
                    StartScanAsync();
                    if (IsJunkMode)
                        StartJunkScanAsync(true);
                }
            }
        }

        private void OnJunkSelectionChanged(object sender, EventArgs e)
        {
            UpdateJunkActionState();
        }

        private void UpdateJunkActionState()
        {
            JunkItem sel = _junkListView.SelectedJunk;
            _junkDetailView.JunkItem = sel;

            int checkedCount = 0;
            long checkedBytes = 0;
            foreach (JunkItem ji in _filteredJunkItems)
            {
                if (ji.Checked)
                {
                    checkedCount++;
                    checkedBytes += ji.SizeBytes;
                }
            }

            _btnCleanJunk.Enabled = checkedCount > 0 && !_isScanningJunk;
            _btnCleanJunk.Text = checkedCount > 0
                ? string.Format("清理已选垃圾 ({0})", JunkItem.FormatBytes(checkedBytes))
                : "清理已选垃圾";

            _btnJunkToggleAll.Text = (_filteredJunkItems.Count > 0 && checkedCount == _filteredJunkItems.Count)
                ? "取消全选"
                : "全选";
            _btnJunkToggleAll.Enabled = _filteredJunkItems.Count > 0 && !_isScanningJunk;
            _btnJunkSelectSafe.Enabled = _filteredJunkItems.Count > 0 && !_isScanningJunk;

            _btnJunkToggleItem.Enabled = sel != null && !_isScanningJunk;
            _btnJunkCopy.Enabled = sel != null;
            _btnJunkOpenDir.Enabled = sel != null && !sel.IsRecycleBin &&
                (Directory.Exists(sel.Path) || File.Exists(sel.Path) ||
                 (!string.IsNullOrEmpty(sel.Path) && Directory.Exists(Path.GetDirectoryName(sel.Path))));

            _subHeader.Invalidate();
            UpdateStatusStats();
        }

        private void SelectOnlySafeJunk()
        {
            foreach (JunkItem ji in _filteredJunkItems)
                ji.Checked = (ji.Risk == JunkRiskLevel.Safe);
            _junkListView.Invalidate();
            UpdateJunkActionState();
        }

        private void ToggleAllVisibleJunk()
        {
            bool allChecked = true;
            foreach (JunkItem ji in _filteredJunkItems)
            {
                if (!ji.Checked) { allChecked = false; break; }
            }
            bool target = !allChecked;
            foreach (JunkItem ji in _filteredJunkItems)
                ji.Checked = target;
            _junkListView.Invalidate();
            UpdateJunkActionState();
        }

        private void OpenSelectedJunkFolder()
        {
            JunkItem sel = _junkListView.SelectedJunk;
            if (sel == null || sel.IsRecycleBin || string.IsNullOrEmpty(sel.Path))
                return;
            try
            {
                if (Directory.Exists(sel.Path))
                {
                    Process.Start("explorer.exe", "\"" + sel.Path + "\"");
                }
                else if (File.Exists(sel.Path))
                {
                    Process.Start("explorer.exe", "/select,\"" + sel.Path + "\"");
                }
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

        private string BuildJunkDetailText(JunkItem it)
        {
            ItemAdvisory adv = SafetyAdvisor.EvaluateJunk(it);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【垃圾项目】 " + it.Name);
            sb.AppendLine("【清理结论】 " + adv.VerdictTitle);
            sb.AppendLine("【文件类型】 " + adv.ItemType);
            sb.AppendLine("【删除后果】 " + adv.Consequence);
            sb.AppendLine("【操作建议】 " + adv.Recommendation);
            sb.AppendLine("【分类】 " + it.GetCategoryLabel());
            sb.AppendLine("【安全评级】 " + it.GetRiskLabel());
            sb.AppendLine("【占用空间】 " + it.GetFormattedSize());
            sb.AppendLine("【包含文件数】 " + it.FileCount);
            sb.AppendLine("【最近修改】 " + it.LastModified);
            sb.AppendLine("【路径】 " + it.Path + (!string.IsNullOrEmpty(it.FilePattern) ? "\\" + it.FilePattern : ""));
            sb.AppendLine("【识别说明】 " + it.Description);
            sb.AppendLine("【删除影响告知】 " + it.CleanImpact);
            return sb.ToString();
        }

        private void RunSelectedJunkClean()
        {
            if (_isScanningJunk)
                return;

            List<JunkItem> targets = new List<JunkItem>();
            long estBytes = 0;
            int safeCount = 0;
            List<string> cautionNames = new List<string>();
            foreach (JunkItem ji in _filteredJunkItems)
            {
                if (!ji.Checked) continue;
                targets.Add(ji);
                estBytes += ji.SizeBytes;
                if (ji.Risk == JunkRiskLevel.Safe)
                    safeCount++;
                else if (cautionNames.Count < 5)
                    cautionNames.Add("· [" + ji.GetRiskLabel() + "] " + ji.Name + " (" + ji.GetFormattedSize() + ")");
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(this, "请先勾选要清理的垃圾项目，可点击“仅选安全项”快速勾选推荐缓存。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            StringBuilder confirmMsg = new StringBuilder();
            confirmMsg.AppendLine(string.Format("即将清理已勾选的 {0} 个项目（预计释放 {1} 空间）：", targets.Count, JunkItem.FormatBytes(estBytes)));
            confirmMsg.AppendLine(string.Format("· 安全推荐缓存/空目录：{0} 项", safeCount));
            if (cautionNames.Count > 0)
            {
                confirmMsg.AppendLine("\n包含需核对/谨慎项目，请再次确认后再删除：");
                foreach (string cn in cautionNames)
                    confirmMsg.AppendLine(cn);
            }
            confirmMsg.AppendLine("\n提示：非系统缓存的用户目录与大文件将优先移入回收站；系统正在占用的缓存文件会自动安全跳过。");

            DialogResult ans = MessageBox.Show(
                this,
                confirmMsg.ToString(),
                "确认清理电脑垃圾",
                MessageBoxButtons.YesNo,
                cautionNames.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
            if (ans != DialogResult.Yes)
                return;

            _btnCleanJunk.IsLoading = true;
            _btnCleanJunk.Enabled = false;
            _btnJunkSelectSafe.Enabled = false;
            _btnJunkToggleAll.Enabled = false;
            _statusBar.IsBusy = true;
            _statusBar.StatusText = "正在清理所选电脑垃圾，请稍候...";
            IntPtr hwnd = Handle;

            Thread t = new Thread(delegate()
            {
                JunkCleanResult res = JunkCleaner.CleanItems(targets, true, hwnd);
                BeginInvoke(new Action(delegate
                {
                    _btnCleanJunk.IsLoading = false;
                    _statusBar.IsBusy = false;

                    StringBuilder rep = new StringBuilder();
                    rep.AppendLine(string.Format("本次已清理 {0} 个垃圾项目（共计 {1} 个文件/目录），", res.DeletedItemsCount, res.DeletedFilesCount));
                    rep.AppendLine(string.Format("实际释放磁盘空间：{0}", JunkItem.FormatBytes(res.FreedBytes)));
                    if (res.SkippedLockedCount > 0)
                        rep.AppendLine(string.Format("\n已自动安全跳过 {0} 个正在被系统或程序占用的文件。", res.SkippedLockedCount));
                    if (res.Errors != null && res.Errors.Count > 0)
                    {
                        rep.AppendLine("\n部分项目提示：");
                        for (int i = 0; i < Math.Min(6, res.Errors.Count); i++)
                            rep.AppendLine("· " + res.Errors[i]);
                    }

                    MessageBox.Show(this, rep.ToString(), "rubbish T 垃圾清理完成", MessageBoxButtons.OK,
                        (res.Errors != null && res.Errors.Count > 0 && res.DeletedItemsCount == 0) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

                    StartJunkScanAsync(true);
                }));
            });
            t.IsBackground = true;
            t.Start();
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
            if (IsJunkMode)
            {
                JunkItem ji = _junkListView.SelectedJunk;
                if (ji == null) return;
                Clipboard.SetText(BuildJunkDetailText(ji));
                _statusBar.StatusText = "已复制垃圾详情与路径到剪贴板: " + ji.Name;
                return;
            }
            SoftwareItem item = GetSelectedSoftware();
            if (item == null) return;
            Clipboard.SetText(BuildDetailText(item));
            _statusBar.StatusText = "已复制软件详情到剪贴板: " + item.Name;
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                RefreshCurrentMode();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                _searchBox.FocusInput();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.C && (_listView.Focused || _junkListView.Focused))
            {
                OnCopyDetailClick(sender, EventArgs.Empty);
                e.Handled = true;
            }
            else if (IsJunkMode && e.KeyCode == Keys.Delete && _junkListView.Focused)
            {
                RunSelectedJunkClean();
                e.Handled = true;
            }
            else if (!IsJunkMode && e.Shift && e.KeyCode == Keys.Delete && _listView.Focused)
            {
                RunSelectedForceClean();
                e.Handled = true;
            }
            else if (!IsJunkMode && e.KeyCode == Keys.Enter && _listView.Focused)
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
