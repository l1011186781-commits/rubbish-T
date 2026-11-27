using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace OmniUninstaller
{
    public class CustomFoldersForm : Form
    {
        private const string RepoUrl = "https://github.com/l1011186781-commits/rubbish-T";

        private readonly ScanConfig _config;
        private MacCaptionButtons _captionBtns;
        private MacCardPanel _cardOptions;
        private MacCardPanel _cardAbout;

        private IosToggleSwitch _swHidden;
        private IosToggleSwitch _swStoreSystem;
        private IosToggleSwitch _swPortable;
        private IosToggleSwitch _swWinGet;
        private IosToggleSwitch _swSizes;
        private IosToggleSwitch _swJunkFolders;
        private IosToggleSwitch _swJunkInstallers;

        private LinkLabel _lnkRepo;
        private MacButton _btnOpenRepo;
        private MacButton _btnOk;
        private MacButton _btnCancel;

        public CustomFoldersForm(ScanConfig config)
        {
            _config = config;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            InitializeComponent();
            LoadFromConfig();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyModernFramelessDwm(Handle, DesignTokens.Current.IsDark);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            e.Graphics.Clear(pal.WindowBg);
            using (Pen border = new Pen(pal.StrongHairline, 1f))
            {
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            float scale = DesignTokens.GetDpiScale(this);
            using (Font tf = DesignTokens.CreateSecondaryFont(true))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                float iconSz = 15f * scale;
                VectorIcons.Draw(e.Graphics, MacIconKind.Settings, new RectangleF(16 * scale, 13 * scale, iconSz, iconSz), pal.Accent, 1.55f * scale);
                DesignTokens.DrawText(e.Graphics, "扫描与清理设置", tf, pal.TextPrimary, new RectangleF(38 * scale, 6 * scale, 300 * scale, 28 * scale), sf);
            }
        }

        private void InitializeComponent()
        {
            ThemePalette pal = DesignTokens.Current;
            Text = "rubbish T — 扫描与清理设置";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(576, 476);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = DesignTokens.CreateBodyFont(false);
            BackColor = pal.WindowBg;
            ForeColor = pal.TextPrimary;

            _captionBtns = new MacCaptionButtons();
            _captionBtns.ShowMinMax = false;
            _captionBtns.Size = new Size(38, 34);
            _captionBtns.Location = new Point(ClientSize.Width - 44, 4);
            Controls.Add(_captionBtns);

            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 42)
                    NativeMethods.BeginWindowDrag(Handle);
            };

            _cardOptions = new MacCardPanel();
            _cardOptions.CornerRadius = 10;
            _cardOptions.Location = new Point(14, 42);
            _cardOptions.Size = new Size(548, 276);
            Controls.Add(_cardOptions);

            Label lblTitle = new Label();
            lblTitle.Text = "软件与垃圾扫描开关";
            lblTitle.Font = DesignTokens.CreateSectionFont();
            lblTitle.ForeColor = pal.TextPrimary;
            lblTitle.BackColor = pal.CardBg;
            lblTitle.Location = new Point(16, 14);
            lblTitle.Size = new Size(360, 22);
            _cardOptions.Controls.Add(lblTitle);

            _swHidden = CreateToggle("包含隐藏与系统组件（SystemComponent=1 / 补丁 / 无卸载项）", 46);
            _swStoreSystem = CreateToggle("包含 Windows 内置 SystemApps 与 AppX 运行时框架", 78);
            _swPortable = CreateToggle("扫描绿色/便携版及快捷方式指向的未注册软件", 110);
            _swWinGet = CreateToggle("调用 WinGet 补充扫描（如系统已安装 winget.exe）", 142);
            _swSizes = CreateToggle("自动估算注册表缺失占用体积的安装目录大小", 174);
            _swJunkFolders = CreateToggle("垃圾扫描：检测疑似已卸载残留目录与长期闲置空文件夹", 206);
            _swJunkInstallers = CreateToggle("垃圾扫描：检测下载/桌面中的大体积旧安装包 (> 50 MB)", 238);

            _cardAbout = new MacCardPanel();
            _cardAbout.CornerRadius = 10;
            _cardAbout.Location = new Point(14, 328);
            _cardAbout.Size = new Size(548, 86);
            Controls.Add(_cardAbout);

            Label lblAbout = new Label();
            lblAbout.Text = "项目开源地址 (GitHub)";
            lblAbout.Font = DesignTokens.CreateSectionFont();
            lblAbout.ForeColor = pal.TextPrimary;
            lblAbout.BackColor = pal.CardBg;
            lblAbout.Location = new Point(16, 12);
            lblAbout.Size = new Size(260, 22);
            _cardAbout.Controls.Add(lblAbout);

            _lnkRepo = new LinkLabel();
            _lnkRepo.Text = RepoUrl;
            _lnkRepo.Font = DesignTokens.CreateSecondaryFont(false);
            _lnkRepo.BackColor = pal.CardBg;
            _lnkRepo.LinkColor = pal.Accent;
            _lnkRepo.ActiveLinkColor = pal.AccentHover;
            _lnkRepo.VisitedLinkColor = pal.Accent;
            _lnkRepo.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkRepo.Location = new Point(16, 44);
            _lnkRepo.Size = new Size(396, 22);
            _lnkRepo.LinkClicked += delegate { OpenRepoUrl(); };
            _cardAbout.Controls.Add(_lnkRepo);

            _btnOpenRepo = new MacButton();
            _btnOpenRepo.Text = "打开仓库";
            _btnOpenRepo.Variant = MacButtonVariant.Secondary;
            _btnOpenRepo.CornerRadius = 7;
            _btnOpenRepo.CustomSurfaceColor = pal.CardBg;
            _btnOpenRepo.Font = DesignTokens.CreateSecondaryFont(false);
            _btnOpenRepo.Location = new Point(428, 39);
            _btnOpenRepo.Size = new Size(106, 30);
            _btnOpenRepo.Click += delegate { OpenRepoUrl(); };
            _cardAbout.Controls.Add(_btnOpenRepo);

            _btnOk = new MacButton();
            _btnOk.Text = "保存并应用";
            _btnOk.Variant = MacButtonVariant.Primary;
            _btnOk.CornerRadius = 8;
            _btnOk.Font = DesignTokens.CreateBodyFont(true);
            _btnOk.Location = new Point(340, 428);
            _btnOk.Size = new Size(124, 34);
            _btnOk.Click += OnSave;
            Controls.Add(_btnOk);

            _btnCancel = new MacButton();
            _btnCancel.Text = "取消";
            _btnCancel.Variant = MacButtonVariant.Secondary;
            _btnCancel.CornerRadius = 8;
            _btnCancel.Font = DesignTokens.CreateBodyFont(false);
            _btnCancel.Location = new Point(470, 428);
            _btnCancel.Size = new Size(92, 34);
            _btnCancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(_btnCancel);

            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
        }

        private IosToggleSwitch CreateToggle(string text, int y)
        {
            IosToggleSwitch sw = new IosToggleSwitch();
            sw.Text = text;
            sw.Font = DesignTokens.CreateSecondaryFont(false);
            sw.Location = new Point(16, y);
            sw.Size = new Size(516, 28);
            _cardOptions.Controls.Add(sw);
            return sw;
        }

        private void LoadFromConfig()
        {
            _swHidden.SetInitialChecked(_config.IncludeHiddenAndSystem);
            _swStoreSystem.SetInitialChecked(_config.IncludeStoreSystemApps);
            _swPortable.SetInitialChecked(_config.ScanPortableApps);
            _swWinGet.SetInitialChecked(_config.ScanWinGet);
            _swSizes.SetInitialChecked(_config.ComputeMissingSizes);
            _swJunkFolders.SetInitialChecked(_config.JunkScanEmptyAndOrphanFolders);
            _swJunkInstallers.SetInitialChecked(_config.JunkIncludeDownloadsInstallers);
        }

        private static void OpenRepoUrl()
        {
            try
            {
                Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        private void OnSave(object sender, EventArgs e)
        {
            _config.IncludeHiddenAndSystem = _swHidden.Checked;
            _config.IncludeStoreSystemApps = _swStoreSystem.Checked;
            _config.ScanPortableApps = _swPortable.Checked;
            _config.ScanWinGet = _swWinGet.Checked;
            _config.ComputeMissingSizes = _swSizes.Checked;
            _config.JunkScanEmptyAndOrphanFolders = _swJunkFolders.Checked;
            _config.JunkIncludeDownloadsInstallers = _swJunkInstallers.Checked;
            _config.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
