using System;
using System.Collections.Generic;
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
            p.WindowBg = Color.FromArgb(13, 17, 23);          // #0D1117 深海墨蓝底色
            p.TitlebarBg = Color.FromArgb(13, 17, 23);        // #0D1117
            p.SidebarBg = Color.FromArgb(10, 14, 20);         // #0A0E14 导航层
            p.WorkspaceBg = Color.FromArgb(13, 17, 23);       // #0D1117 主工作区
            p.CardBg = Color.FromArgb(22, 27, 34);            // #161B22 磨砂卡片容器
            p.SubtleCardBg = Color.FromArgb(28, 34, 43);      // #1C222B 次级底层
            p.InputBg = Color.FromArgb(22, 27, 34);
            p.InputFocusBg = Color.FromArgb(30, 37, 47);

            p.Hairline = Color.FromArgb(26, 240, 246, 252);   // 1px 细微边框
            p.StrongHairline = Color.FromArgb(46, 240, 246, 252);
            p.CardBorder = Color.FromArgb(34, 240, 246, 252);
            p.TopSpecular = Color.FromArgb(24, 255, 255, 255);

            p.Accent = Color.FromArgb(0, 210, 255);           // #00D2FF 电光青蓝
            p.AccentHover = Color.FromArgb(56, 222, 255);
            p.AccentActive = Color.FromArgb(0, 180, 220);
            p.AccentSoftFill = Color.FromArgb(28, 0, 210, 255);
            p.FocusRing = Color.FromArgb(90, 0, 210, 255);

            p.Danger = Color.FromArgb(239, 68, 68);           // #EF4444 高风险红
            p.DangerSoftFill = Color.FromArgb(28, 239, 68, 68);
            p.DangerSoftHover = Color.FromArgb(46, 239, 68, 68);
            p.DangerBorder = Color.FromArgb(88, 239, 68, 68);

            p.SwitchOn = Color.FromArgb(16, 185, 129);        // #10B981 安全翡翠绿
            p.SwitchOff = Color.FromArgb(48, 54, 61);
            p.SuccessDot = Color.FromArgb(16, 185, 129);      // #10B981
            p.WarningAmber = Color.FromArgb(245, 158, 11);    // #F59E0B 谨慎琥珀黄

            p.TextPrimary = Color.FromArgb(240, 246, 252);    // #F0F6FC
            p.TextSecondary = Color.FromArgb(139, 148, 158);  // #8B949E
            p.TextMuted = Color.FromArgb(110, 118, 129);      // #6E7681
            p.TextOnAccent = Color.FromArgb(6, 19, 27);       // 高对比深墨文字配电光青蓝主按钮

            p.BtnSecondaryBg = Color.FromArgb(33, 38, 45);    // #21262D
            p.BtnSecondaryHover = Color.FromArgb(44, 51, 61);
            p.BtnSecondaryActive = Color.FromArgb(52, 60, 72);
            p.BtnSecondaryBorder = Color.FromArgb(38, 240, 246, 252);
            p.BtnGhostHover = Color.FromArgb(22, 240, 246, 252);
            p.BtnGhostActive = Color.FromArgb(36, 240, 246, 252);

            p.SidebarHover = Color.FromArgb(18, 240, 246, 252);
            p.SidebarSelected = Color.FromArgb(28, 0, 210, 255);
            p.TableHeaderBg = Color.FromArgb(20, 25, 32);
            p.TableRowHover = Color.FromArgb(14, 240, 246, 252);
            p.TableRowSelected = Color.FromArgb(28, 0, 210, 255);
            p.TableRowSelectedBorder = Color.FromArgb(95, 0, 210, 255);
            p.SegmentedTrackBg = Color.FromArgb(22, 27, 34);
            p.SegmentedThumbBg = Color.FromArgb(38, 45, 56);
            p.ScrollbarThumb = Color.FromArgb(80, 240, 246, 252);
            p.PopoverBg = Color.FromArgb(26, 32, 41);
            p.PopoverShadow = Color.FromArgb(110, 0, 0, 0);
            return p;
        }
    }

    internal static class DesignTokens
    {
        private static ThemePalette _current = ThemePalette.Dark;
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
        private static Font _fontMonoBold;
        private static Font _fontHeroMetric;

        public static Font FontTitle { get { return _fontTitle ?? (_fontTitle = CreateTitleFont()); } }
        public static Font FontSection { get { return _fontSection ?? (_fontSection = CreateSectionFont()); } }
        public static Font FontBody { get { return _fontBody ?? (_fontBody = CreateBodyFont(false)); } }
        public static Font FontBodyBold { get { return _fontBodyBold ?? (_fontBodyBold = CreateBodyFont(true)); } }
        public static Font FontSecondary { get { return _fontSecondary ?? (_fontSecondary = CreateSecondaryFont(false)); } }
        public static Font FontSecondaryBold { get { return _fontSecondaryBold ?? (_fontSecondaryBold = CreateSecondaryFont(true)); } }
        public static Font FontCaption { get { return _fontCaption ?? (_fontCaption = CreateCaptionFont(false)); } }
        public static Font FontCaptionBold { get { return _fontCaptionBold ?? (_fontCaptionBold = CreateCaptionFont(true)); } }
        public static Font FontMono { get { return _fontMono ?? (_fontMono = CreateMonoFont()); } }
        public static Font FontMonoBold { get { return _fontMonoBold ?? (_fontMonoBold = CreateMonoBoldFont()); } }
        public static Font FontHeroMetric { get { return _fontHeroMetric ?? (_fontHeroMetric = CreateHeroMetricFont()); } }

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

        public static Font CreateMonoBoldFont()
        {
            return new Font(GetMonoFontFamily(), 9.5F, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Font CreateHeroMetricFont()
        {
            return new Font(GetMonoFontFamily(), 21.0F, FontStyle.Bold, GraphicsUnit.Point);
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

        [ThreadStatic]
        private static Dictionary<int, SolidBrush> _tlsBrushCache;

        private static StringFormat _sfNearCenterNoWrapEllipsis;
        private static StringFormat _sfFarCenterNoWrap;
        private static StringFormat _sfCenterCenterNoWrap;
        private static StringFormat _sfNearWrap;

        public static StringFormat SfNearCenterNoWrapEllipsis
        {
            get { return _sfNearCenterNoWrapEllipsis ?? (_sfNearCenterNoWrapEllipsis = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }); }
        }

        public static StringFormat SfFarCenterNoWrap
        {
            get { return _sfFarCenterNoWrap ?? (_sfFarCenterNoWrap = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }); }
        }

        public static StringFormat SfCenterCenterNoWrap
        {
            get { return _sfCenterCenterNoWrap ?? (_sfCenterCenterNoWrap = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }); }
        }

        public static StringFormat SfNearWrap
        {
            get { return _sfNearWrap ?? (_sfNearWrap = new StringFormat { Alignment = StringAlignment.Near }); }
        }

        public static SolidBrush GetCachedBrush(Color color)
        {
            if (_tlsBrushCache == null)
                _tlsBrushCache = new Dictionary<int, SolidBrush>(64);
            int key = color.ToArgb();
            SolidBrush b;
            if (_tlsBrushCache.TryGetValue(key, out b))
                return b;
            if (_tlsBrushCache.Count >= 128)
            {
                foreach (SolidBrush old in _tlsBrushCache.Values)
                {
                    try { old.Dispose(); } catch { }
                }
                _tlsBrushCache.Clear();
            }
            b = new SolidBrush(color);
            _tlsBrushCache[key] = b;
            return b;
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
        {
            if (string.IsNullOrEmpty(text))
                return;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.DrawString(text, font, GetCachedBrush(color), rect, format);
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

        public static void DrawGlassCard(Graphics g, RectangleF rect, float radius, ThemePalette pal, bool highlightAccent)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = CreateRoundedRect(rect, radius))
            using (SolidBrush fb = new SolidBrush(pal.CardBg))
            {
                g.FillPath(fb, gp);
                GraphicsState st = g.Save();
                g.SetClip(gp);
                using (Pen tp = new Pen(pal.TopSpecular, 1f))
                {
                    g.DrawLine(tp, rect.X + 4, rect.Y + 1, rect.Right - 4, rect.Y + 1);
                }
                g.Restore(st);
            }
            RectangleF br = new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f);
            Color borderColor = highlightAccent ? Color.FromArgb(110, pal.Accent) : pal.CardBorder;
            using (GraphicsPath bp = CreateRoundedRect(br, Math.Max(0.5f, radius - 0.5f)))
            using (Pen pen = new Pen(borderColor, 1f))
            {
                g.DrawPath(pen, bp);
            }
        }
    }
}
