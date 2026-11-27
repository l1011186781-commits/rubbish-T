using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OmniUninstaller
{
    internal sealed class ThemePalette
    {
        public bool IsDark;

        // Surfaces
        public Color WindowBg;
        public Color TitlebarBg;
        public Color SidebarBg;
        public Color WorkspaceBg;
        public Color CardBg;
        public Color SubtleCardBg;
        public Color InputBg;
        public Color InputFocusBg;

        // Borders & Hairlines (1px)
        public Color Hairline;
        public Color StrongHairline;
        public Color CardBorder;
        public Color TopSpecular;

        // Accents
        public Color Accent;
        public Color AccentHover;
        public Color AccentActive;
        public Color AccentSoftFill;
        public Color FocusRing;

        public Color Danger;
        public Color DangerSoftFill;
        public Color DangerSoftHover;
        public Color DangerBorder;

        public Color SwitchOn;
        public Color SwitchOff;
        public Color SuccessDot;
        public Color WarningAmber;

        // Text
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color TextOnAccent;

        // Button Tokens
        public Color BtnSecondaryBg;
        public Color BtnSecondaryHover;
        public Color BtnSecondaryActive;
        public Color BtnSecondaryBorder;
        public Color BtnGhostHover;
        public Color BtnGhostActive;

        // Sidebar & Table Tokens
        public Color SidebarHover;
        public Color SidebarSelected;
        public Color TableHeaderBg;
        public Color TableRowHover;
        public Color TableRowSelected;
        public Color TableRowSelectedBorder;
        public Color SegmentedTrackBg;
        public Color SegmentedThumbBg;
        public Color ScrollbarThumb;
        public Color PopoverBg;
        public Color PopoverShadow;

        public static readonly ThemePalette Light = CreateLight();
        public static readonly ThemePalette Dark = CreateDark();

        private static ThemePalette CreateLight()
        {
            ThemePalette p = new ThemePalette();
            p.IsDark = false;
            p.WindowBg = Color.FromArgb(250, 250, 252);
            p.TitlebarBg = Color.FromArgb(246, 246, 249);
            p.SidebarBg = Color.FromArgb(245, 245, 247);      // #F5F5F7
            p.WorkspaceBg = Color.FromArgb(250, 250, 252);    // #FAFAFC
            p.CardBg = Color.FromArgb(255, 255, 255);         // #FFFFFF
            p.SubtleCardBg = Color.FromArgb(242, 243, 246);
            p.InputBg = Color.FromArgb(235, 236, 240);
            p.InputFocusBg = Color.FromArgb(255, 255, 255);

            p.Hairline = Color.FromArgb(20, 0, 0, 0);         // rgba(0,0,0,0.08)
            p.StrongHairline = Color.FromArgb(30, 0, 0, 0);   // rgba(0,0,0,0.12)
            p.CardBorder = Color.FromArgb(22, 0, 0, 0);
            p.TopSpecular = Color.FromArgb(180, 255, 255, 255);

            p.Accent = Color.FromArgb(0, 122, 255);           // #007AFF
            p.AccentHover = Color.FromArgb(0, 108, 228);
            p.AccentActive = Color.FromArgb(0, 92, 196);
            p.AccentSoftFill = Color.FromArgb(26, 0, 122, 255);
            p.FocusRing = Color.FromArgb(90, 0, 122, 255);    // rgba(0,122,255,0.35)

            p.Danger = Color.FromArgb(255, 59, 48);           // #FF3B30
            p.DangerSoftFill = Color.FromArgb(20, 255, 59, 48);
            p.DangerSoftHover = Color.FromArgb(36, 255, 59, 48);
            p.DangerBorder = Color.FromArgb(72, 255, 59, 48);

            p.SwitchOn = Color.FromArgb(52, 199, 89);         // #34C759
            p.SwitchOff = Color.FromArgb(216, 216, 222);
            p.SuccessDot = Color.FromArgb(52, 199, 89);
            p.WarningAmber = Color.FromArgb(234, 150, 12);

            p.TextPrimary = Color.FromArgb(29, 29, 31);       // #1D1D1F
            p.TextSecondary = Color.FromArgb(108, 108, 114);  // #6C6C72
            p.TextMuted = Color.FromArgb(142, 142, 147);      // #8E8E93
            p.TextOnAccent = Color.White;

            p.BtnSecondaryBg = Color.FromArgb(255, 255, 255);
            p.BtnSecondaryHover = Color.FromArgb(245, 245, 248);
            p.BtnSecondaryActive = Color.FromArgb(234, 235, 240);
            p.BtnSecondaryBorder = Color.FromArgb(26, 0, 0, 0); // rgba(0,0,0,0.10)
            p.BtnGhostHover = Color.FromArgb(15, 0, 0, 0);      // rgba(0,0,0,0.06)
            p.BtnGhostActive = Color.FromArgb(26, 0, 0, 0);

            p.SidebarHover = Color.FromArgb(12, 0, 0, 0);
            p.SidebarSelected = Color.FromArgb(28, 0, 122, 255);
            p.TableHeaderBg = Color.FromArgb(247, 247, 250);
            p.TableRowHover = Color.FromArgb(10, 0, 0, 0);
            p.TableRowSelected = Color.FromArgb(24, 0, 122, 255);
            p.TableRowSelectedBorder = Color.FromArgb(72, 0, 122, 255);
            p.SegmentedTrackBg = Color.FromArgb(234, 235, 240);
            p.SegmentedThumbBg = Color.FromArgb(255, 255, 255);
            p.ScrollbarThumb = Color.FromArgb(72, 0, 0, 0);
            p.PopoverBg = Color.FromArgb(255, 255, 255);
            p.PopoverShadow = Color.FromArgb(30, 0, 0, 0);
            return p;
        }

        private static ThemePalette CreateDark()
        {
            ThemePalette p = new ThemePalette();
            p.IsDark = true;
            p.WindowBg = Color.FromArgb(24, 24, 27);
            p.TitlebarBg = Color.FromArgb(28, 28, 31);
            p.SidebarBg = Color.FromArgb(30, 30, 30);         // #1E1E1E
            p.WorkspaceBg = Color.FromArgb(24, 24, 27);
            p.CardBg = Color.FromArgb(35, 35, 38);
            p.SubtleCardBg = Color.FromArgb(44, 44, 48);
            p.InputBg = Color.FromArgb(40, 40, 44);
            p.InputFocusBg = Color.FromArgb(48, 48, 53);

            p.Hairline = Color.FromArgb(26, 255, 255, 255);   // rgba(255,255,255,0.10)
            p.StrongHairline = Color.FromArgb(40, 255, 255, 255);
            p.CardBorder = Color.FromArgb(28, 255, 255, 255);
            p.TopSpecular = Color.FromArgb(32, 255, 255, 255); // rgba(255,255,255,0.12)

            p.Accent = Color.FromArgb(10, 132, 255);          // #0A84FF
            p.AccentHover = Color.FromArgb(36, 146, 255);
            p.AccentActive = Color.FromArgb(0, 112, 224);
            p.AccentSoftFill = Color.FromArgb(42, 10, 132, 255);
            p.FocusRing = Color.FromArgb(95, 10, 132, 255);

            p.Danger = Color.FromArgb(255, 69, 58);           // #FF453A
            p.DangerSoftFill = Color.FromArgb(34, 255, 69, 58);
            p.DangerSoftHover = Color.FromArgb(56, 255, 69, 58);
            p.DangerBorder = Color.FromArgb(88, 255, 69, 58);

            p.SwitchOn = Color.FromArgb(48, 209, 88);         // #30D158
            p.SwitchOff = Color.FromArgb(62, 62, 68);
            p.SuccessDot = Color.FromArgb(48, 209, 88);
            p.WarningAmber = Color.FromArgb(255, 159, 10);

            p.TextPrimary = Color.FromArgb(245, 245, 247);    // #F5F5F7
            p.TextSecondary = Color.FromArgb(164, 164, 170);
            p.TextMuted = Color.FromArgb(124, 124, 132);
            p.TextOnAccent = Color.White;

            p.BtnSecondaryBg = Color.FromArgb(44, 44, 46);    // #2C2C2E
            p.BtnSecondaryHover = Color.FromArgb(56, 56, 60);
            p.BtnSecondaryActive = Color.FromArgb(66, 66, 70);
            p.BtnSecondaryBorder = Color.FromArgb(32, 255, 255, 255);
            p.BtnGhostHover = Color.FromArgb(20, 255, 255, 255); // rgba(255,255,255,0.08)
            p.BtnGhostActive = Color.FromArgb(34, 255, 255, 255);

            p.SidebarHover = Color.FromArgb(16, 255, 255, 255);
            p.SidebarSelected = Color.FromArgb(42, 10, 132, 255);
            p.TableHeaderBg = Color.FromArgb(32, 32, 36);
            p.TableRowHover = Color.FromArgb(12, 255, 255, 255);
            p.TableRowSelected = Color.FromArgb(42, 10, 132, 255);
            p.TableRowSelectedBorder = Color.FromArgb(95, 10, 132, 255);
            p.SegmentedTrackBg = Color.FromArgb(36, 36, 40);
            p.SegmentedThumbBg = Color.FromArgb(54, 54, 59);
            p.ScrollbarThumb = Color.FromArgb(88, 255, 255, 255);
            p.PopoverBg = Color.FromArgb(40, 40, 44);
            p.PopoverShadow = Color.FromArgb(90, 0, 0, 0);
            return p;
        }
    }

    internal static class DesignTokens
    {
        private static ThemePalette _current = ThemePalette.Light;
        private static string _uiFontFamily;
        private static string _monoFontFamily;

        private static Font _fontTitle;
        private static Font _fontSection;
        private static Font _fontBody;
        private static Font _fontBodyBold;
        private static Font _fontSecondary;
        private static Font _fontSecondaryBold;
        private static Font _fontCaption;
        private static Font _fontCaptionBold;
        private static Font _fontMono;

        public static Font FontTitle { get { return _fontTitle ?? (_fontTitle = CreateTitleFont()); } }
        public static Font FontSection { get { return _fontSection ?? (_fontSection = CreateSectionFont()); } }
        public static Font FontBody { get { return _fontBody ?? (_fontBody = CreateBodyFont(false)); } }
        public static Font FontBodyBold { get { return _fontBodyBold ?? (_fontBodyBold = CreateBodyFont(true)); } }
        public static Font FontSecondary { get { return _fontSecondary ?? (_fontSecondary = CreateSecondaryFont(false)); } }
        public static Font FontSecondaryBold { get { return _fontSecondaryBold ?? (_fontSecondaryBold = CreateSecondaryFont(true)); } }
        public static Font FontCaption { get { return _fontCaption ?? (_fontCaption = CreateCaptionFont(false)); } }
        public static Font FontCaptionBold { get { return _fontCaptionBold ?? (_fontCaptionBold = CreateCaptionFont(true)); } }
        public static Font FontMono { get { return _fontMono ?? (_fontMono = CreateMonoFont()); } }

        public static ThemePalette Current
        {
            get { return _current; }
        }

        public static event EventHandler ThemeChanged;

        public static void SetDarkMode(bool dark)
        {
            ThemePalette target = dark ? ThemePalette.Dark : ThemePalette.Light;
            if (_current != target)
            {
                _current = target;
                if (ThemeChanged != null)
                    ThemeChanged(null, EventArgs.Empty);
            }
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static float GetDpiScale(Control control)
        {
            try
            {
                if (control != null && control.IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(control.Handle);
                    if (dpi >= 96)
                        return dpi / 96.0f;
                }
            }
            catch
            {
            }
            try
            {
                if (control != null)
                {
                    using (Graphics g = control.CreateGraphics())
                    {
                        return Math.Max(1.0f, g.DpiX / 96.0f);
                    }
                }
            }
            catch
            {
            }
            return 1.0f;
        }

        public static int Scale(Control c, int px96)
        {
            return Math.Max(1, (int)Math.Round(px96 * GetDpiScale(c)));
        }

        public static int Scale(float dpiScale, int px96)
        {
            return Math.Max(1, (int)Math.Round(px96 * dpiScale));
        }

        public static string GetUiFontFamily()
        {
            if (_uiFontFamily != null)
                return _uiFontFamily;

            string[] candidates = new string[]
            {
                "Segoe UI Variable Text",
                "Segoe UI Variable",
                "Inter",
                "Microsoft YaHei UI",
                "Segoe UI"
            };
            try
            {
                using (InstalledFontCollection ifc = new InstalledFontCollection())
                {
                    foreach (string name in candidates)
                    {
                        for (int i = 0; i < ifc.Families.Length; i++)
                        {
                            if (string.Equals(ifc.Families[i].Name, name, StringComparison.OrdinalIgnoreCase))
                            {
                                _uiFontFamily = name;
                                return _uiFontFamily;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            _uiFontFamily = "Microsoft YaHei UI";
            return _uiFontFamily;
        }

        public static string GetMonoFontFamily()
        {
            if (_monoFontFamily != null)
                return _monoFontFamily;

            string[] candidates = new string[] { "Cascadia Mono", "Consolas", "Courier New" };
            try
            {
                using (InstalledFontCollection ifc = new InstalledFontCollection())
                {
                    foreach (string name in candidates)
                    {
                        for (int i = 0; i < ifc.Families.Length; i++)
                        {
                            if (string.Equals(ifc.Families[i].Name, name, StringComparison.OrdinalIgnoreCase))
                            {
                                _monoFontFamily = name;
                                return _monoFontFamily;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            _monoFontFamily = "Consolas";
            return _monoFontFamily;
        }

        // Desktop-comfortable typography: 13-14px body (9.75pt), 12px secondary (9pt), 11px caption (8.25pt)
        public static Font CreateTitleFont()
        {
            return new Font(GetUiFontFamily(), 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Font CreateSectionFont()
        {
            return new Font(GetUiFontFamily(), 9.75F, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Font CreateBodyFont(bool bold)
        {
            return new Font(GetUiFontFamily(), 9.75F, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font CreateSecondaryFont(bool bold)
        {
            return new Font(GetUiFontFamily(), 9.0F, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font CreateCaptionFont(bool bold)
        {
            return new Font(GetUiFontFamily(), 8.25F, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font CreateMonoFont()
        {
            return new Font(GetMonoFontFamily(), 9.0F, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Color LerpColor(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            float maxR = Math.Min(rect.Width, rect.Height) / 2.0f;
            float r = Math.Min(Math.Max(0.5f, radius), maxR);
            float d = r * 2.0f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
        {
            if (string.IsNullOrEmpty(text))
                return;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, rect, format);
            }
        }

        public static void DrawSoftCardShadow(Graphics g, RectangleF bounds, float radius)
        {
            ThemePalette pal = Current;
            int baseAlpha = pal.IsDark ? 24 : 9;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 2; i >= 1; i--)
            {
                RectangleF sr = new RectangleF(bounds.X - i * 0.4f, bounds.Y + i * 1.1f, bounds.Width + i * 0.8f, bounds.Height + i * 1.1f);
                using (GraphicsPath sp = CreateRoundedRect(sr, radius + i * 0.5f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(Math.Max(2, baseAlpha - i * 3), 0, 0, 0)))
                {
                    g.FillPath(sb, sp);
                }
            }
        }
    }
}
