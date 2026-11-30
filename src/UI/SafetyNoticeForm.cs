using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OmniUninstaller
{
    public class SafetyNoticeForm : Form
    {
        private MacCaptionButtons _captionBtns;
        private MacCardPanel _card;
        private MacButton _btnConfirm;

        public SafetyNoticeForm()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            InitializeComponent();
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
                float iconSz = 16f * scale;
                VectorIcons.Draw(e.Graphics, MacIconKind.AppLogo, new RectangleF(16 * scale, 12 * scale, iconSz, iconSz), pal.Accent, 1.6f * scale);
                DesignTokens.DrawText(e.Graphics, "rubbish T 安全使用提醒", tf, pal.TextPrimary, new RectangleF(38 * scale, 6 * scale, 260 * scale, 28 * scale), sf);
            }
        }

        private void InitializeComponent()
        {
            Text = "rubbish T 安全使用提醒";
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(500, 296);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = DesignTokens.CreateBodyFont(false);
            BackColor = DesignTokens.Current.WindowBg;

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

            _card = new MacCardPanel();
            _card.CornerRadius = 10;
            _card.Location = new Point(14, 42);
            _card.Size = new Size(472, 196);
            _card.Paint += OnCardPaint;
            Controls.Add(_card);

            _btnConfirm = new MacButton();
            _btnConfirm.Text = "我已知悉，继续使用";
            _btnConfirm.Variant = MacButtonVariant.Primary;
            _btnConfirm.CornerRadius = 8;
            _btnConfirm.ShortcutHint = "Enter";
            _btnConfirm.CustomSurfaceColor = DesignTokens.Current.WindowBg;
            _btnConfirm.Font = DesignTokens.CreateBodyFont(true);
            _btnConfirm.Size = new Size(228, 36);
            _btnConfirm.Location = new Point(ClientSize.Width - 242, ClientSize.Height - 48);
            _btnConfirm.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_btnConfirm);

            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };
        }

        private void OnCardPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(_card);
            float pad = 18f * scale;
            float w = Math.Max(100f, _card.ClientSize.Width - pad * 2);
            float y = 16f * scale;

            using (Font headFont = DesignTokens.CreateSectionFont())
            using (Font bodyFont = DesignTokens.CreateSecondaryFont(false))
            using (Font capFont = DesignTokens.CreateCaptionFont(false))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                float dotSz = 8f * scale;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush db = new SolidBrush(pal.Danger))
                {
                    g.FillEllipse(db, pad, y + 5 * scale, dotSz, dotSz);
                }

                RectangleF headRect = new RectangleF(pad + dotSz + 8 * scale, y, w - dotSz - 8 * scale, 22 * scale);
                DesignTokens.DrawText(g, "请勿随意卸载未知软件或盲删陌生大文件夹", headFont, pal.TextPrimary, headRect, sf);
                y += 28 * scale;

                string intro = "rubbish T 可全量扫描软件及 Windows 系统缓存、应用缓存与疑似无用目录。其中含隐藏的系统运行库、硬件驱动，以及需人工确认的残留目录和大文件。";
                SizeF isz = g.MeasureString(intro, bodyFont, (int)w);
                DesignTokens.DrawText(g, intro, bodyFont, pal.TextSecondary, new RectangleF(pad, y, w, isz.Height + 4), sf);
                y += isz.Height + 12 * scale;

                string tips = "1. 带“隐藏/系统”标签的软件多为 VC++ 运行库、驱动或系统组件，非必要请勿卸载。\r\n" +
                              "2. 垃圾清理已区分“安全可删”与“建议核对/谨慎处理”，删前请先查看右侧影响说明。";
                SizeF tsz = g.MeasureString(tips, capFont, (int)(w - 20 * scale));
                RectangleF tipBox = new RectangleF(pad, y, w, tsz.Height + 16 * scale);
                using (GraphicsPath gp = DesignTokens.CreateRoundedRect(tipBox, 8 * scale))
                using (SolidBrush sb = new SolidBrush(pal.AccentSoftFill))
                using (Pen pb = new Pen(Color.FromArgb(65, pal.Accent), 1f))
                {
                    g.FillPath(sb, gp);
                    g.DrawPath(pb, gp);
                }
                DesignTokens.DrawText(g, tips, capFont, pal.TextPrimary, new RectangleF(pad + 10 * scale, y + 8 * scale, w - 20 * scale, tsz.Height + 2), sf);
            }
        }
    }
}
