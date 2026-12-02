using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OmniUninstaller
{
    internal enum MacButtonVariant
    {
        Primary,
        Secondary,
        Ghost,
        Destructive
    }

    internal class MacButton : Control
    {
        private MacButtonVariant _variant = MacButtonVariant.Secondary;
        private MacIconKind _icon = MacIconKind.None;
        private string _shortcutHint = "";
        private int _cornerRadius = 7;
        private bool _capsule;
        private bool _iconOnly;
        private bool _isHovered;
        private bool _isPressed;
        private bool _keyboardFocus;
        private bool _isLoading;
        private float _hoverAnim;
        private float _spinnerAngle;
        private readonly Timer _animTimer;
        private Color? _customSurfaceColor;

        public MacButtonVariant Variant
        {
            get { return _variant; }
            set { _variant = value; Invalidate(); }
        }

        public MacIconKind IconKind
        {
            get { return _icon; }
            set { _icon = value; Invalidate(); }
        }

        public string ShortcutHint
        {
            get { return _shortcutHint; }
            set { _shortcutHint = value ?? ""; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; Invalidate(); }
        }

        public bool Capsule
        {
            get { return _capsule; }
            set { _capsule = value; Invalidate(); }
        }

        public bool IconOnly
        {
            get { return _iconOnly; }
            set { _iconOnly = value; Invalidate(); }
        }

        public bool IsLoading
        {
            get { return _isLoading; }
            set
            {
                _isLoading = value;
                _animTimer.Enabled = value || (_isHovered ? _hoverAnim < 1f : _hoverAnim > 0f);
                Invalidate();
            }
        }

        public Color? CustomSurfaceColor
        {
            get { return _customSurfaceColor; }
            set { _customSurfaceColor = value; Invalidate(); }
        }

        public MacButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();
            Cursor = Cursors.Hand;
            Size = new Size(100, 30);

            _animTimer = new Timer();
            _animTimer.Interval = 16;
            _animTimer.Tick += OnAnimTick;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
                _animTimer.Dispose();
            base.Dispose(disposing);
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            bool needMore = false;
            float target = _isHovered ? 1f : 0f;
            float step = 0.14f; // ~120ms ease transition at 16ms tick
            if (Math.Abs(_hoverAnim - target) > 0.01f)
            {
                _hoverAnim = _hoverAnim < target
                    ? Math.Min(1f, _hoverAnim + step)
                    : Math.Max(0f, _hoverAnim - step);
                needMore = true;
            }
            else
            {
                _hoverAnim = target;
            }

            if (_isLoading)
            {
                _spinnerAngle = (_spinnerAngle + 14f) % 360f;
                needMore = true;
            }

            Invalidate();
            if (!needMore)
                _animTimer.Stop();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled)
            {
                _isHovered = false;
                _isPressed = false;
                _hoverAnim = 0f;
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Enabled) return;
            _isHovered = true;
            _animTimer.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isHovered = false;
            _isPressed = false;
            _animTimer.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _keyboardFocus = false;
            if (e.Button == MouseButtons.Left && Enabled && !_isLoading)
            {
                _isPressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_isPressed)
            {
                _isPressed = false;
                Invalidate();
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _keyboardFocus = ShowFocusCues && (MouseButtons == MouseButtons.None);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _keyboardFocus = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (Enabled && !_isLoading)
                    OnClick(EventArgs.Empty);
                e.Handled = true;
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

            Color hostBg = _customSurfaceColor.HasValue
                ? _customSurfaceColor.Value
                : (Parent != null ? Parent.BackColor : pal.WorkspaceBg);
            g.Clear(hostBg);

            float margin = 3f * scale; // room for 3px focus ring
            RectangleF rect = new RectangleF(margin, margin, Math.Max(4, ClientSize.Width - margin * 2), Math.Max(4, ClientSize.Height - margin * 2));
            float radius = _capsule ? (rect.Height / 2f) : (_cornerRadius * scale);

            // Keyboard focus-visible outer halo (never shown on mouse clicks)
            if (_keyboardFocus && Focused && Enabled)
            {
                RectangleF ringRect = new RectangleF(rect.X - 1.5f * scale, rect.Y - 1.5f * scale, rect.Width + 3f * scale, rect.Height + 3f * scale);
                using (GraphicsPath rp = DesignTokens.CreateRoundedRect(ringRect, radius + 1.5f * scale))
                using (Pen ringPen = new Pen(pal.FocusRing, 3f * scale))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawPath(ringPen, rp);
                }
            }

            // Active press scale 0.98 around center
            GraphicsState state = g.Save();
            if (_isPressed && Enabled && !_isLoading)
            {
                float cx = rect.X + rect.Width / 2f;
                float cy = rect.Y + rect.Height / 2f;
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(0.98f, 0.98f);
                g.TranslateTransform(-cx, -cy);
            }

            float ease = DesignTokens.EaseOutCubic(_hoverAnim);
            Color fill;
            Color borderColor = Color.Transparent;
            Color topHighlight = Color.Transparent;
            Color fg;
            bool drawShadow = false;

            if (_variant == MacButtonVariant.Primary)
            {
                fill = _isPressed
                    ? pal.AccentActive
                    : DesignTokens.LerpColor(pal.Accent, pal.AccentHover, ease);
                fg = pal.TextOnAccent;
                topHighlight = Color.FromArgb(54, 255, 255, 255); // inset 0 1px 0 rgba(255,255,255,0.2)
                drawShadow = Enabled;
            }
            else if (_variant == MacButtonVariant.Destructive)
            {
                fill = _isPressed
                    ? Color.FromArgb(Math.Min(255, pal.DangerSoftHover.A + 20), pal.Danger)
                    : DesignTokens.LerpColor(pal.DangerSoftFill, pal.DangerSoftHover, ease);
                borderColor = pal.DangerBorder;
                fg = pal.Danger;
            }
            else if (_variant == MacButtonVariant.Ghost)
            {
                fill = _isPressed
                    ? pal.BtnGhostActive
                    : DesignTokens.LerpColor(Color.FromArgb(0, pal.BtnGhostHover), pal.BtnGhostHover, ease);
                fg = ease > 0.2f ? pal.TextPrimary : pal.TextSecondary;
            }
            else // Secondary
            {
                fill = _isPressed
                    ? pal.BtnSecondaryActive
                    : DesignTokens.LerpColor(pal.BtnSecondaryBg, pal.BtnSecondaryHover, ease);
                borderColor = pal.BtnSecondaryBorder;
                topHighlight = pal.TopSpecular;
                fg = pal.TextPrimary;
                drawShadow = Enabled && !pal.IsDark;
            }

            if (!Enabled)
            {
                fill = Color.FromArgb((int)(fill.A * 0.4f), fill);
                fg = Color.FromArgb(102, fg); // 0.4 opacity
                borderColor = Color.FromArgb((int)(borderColor.A * 0.4f), borderColor);
                topHighlight = Color.Transparent;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (drawShadow)
            {
                RectangleF sr = new RectangleF(rect.X, rect.Y + 1.2f * scale, rect.Width, rect.Height);
                int shadowAlpha = (_variant == MacButtonVariant.Primary && pal.IsDark) ? 38 : (_variant == MacButtonVariant.Primary ? 24 : 10);
                Color shadowColor = (_variant == MacButtonVariant.Primary && pal.IsDark)
                    ? Color.FromArgb(Enabled ? shadowAlpha : 12, pal.Accent)
                    : Color.FromArgb(shadowAlpha, 0, 0, 0);
                using (GraphicsPath sp = DesignTokens.CreateRoundedRect(sr, radius))
                using (SolidBrush sb = new SolidBrush(shadowColor))
                {
                    g.FillPath(sb, sp);
                }
            }

            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(rect, radius))
            {
                if (fill.A > 0)
                {
                    using (SolidBrush fb = new SolidBrush(fill))
                    {
                        g.FillPath(fb, bp);
                    }
                }

                // Top 1px inner highlight for macOS tactile feel
                if (topHighlight.A > 0)
                {
                    GraphicsState clipState = g.Save();
                    g.SetClip(bp);
                    using (Pen hp = new Pen(topHighlight, 1f))
                    {
                        g.DrawLine(hp, rect.X + 2, rect.Y + 1, rect.Right - 2, rect.Y + 1);
                    }
                    g.Restore(clipState);
                }

                if (borderColor.A > 0)
                {
                    RectangleF br = new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f);
                    using (GraphicsPath brPath = DesignTokens.CreateRoundedRect(br, Math.Max(0.5f, radius - 0.5f)))
                    using (Pen bpPen = new Pen(borderColor, 1f))
                    {
                        g.DrawPath(bpPen, brPath);
                    }
                }
            }

            if (_isLoading)
            {
                float spinSz = 14f * scale;
                RectangleF spinRect = new RectangleF(
                    rect.X + (rect.Width - spinSz) / 2f,
                    rect.Y + (rect.Height - spinSz) / 2f,
                    spinSz, spinSz);
                using (Pen trackPen = new Pen(Color.FromArgb(65, fg), 1.8f * scale))
                using (Pen arcPen = new Pen(fg, 1.8f * scale))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawEllipse(trackPen, spinRect);
                    g.DrawArc(arcPen, spinRect, _spinnerAngle, 230f);
                }
                g.Restore(state);
                return;
            }

            // Icon + Text + optional ShortcutHint
            float iconSz = 14f * scale;
            float gap = 5f * scale;
            float stroke = 1.6f * scale;

            if (_iconOnly && _icon != MacIconKind.None)
            {
                RectangleF iconRect = new RectangleF(
                    rect.X + (rect.Width - iconSz) / 2f,
                    rect.Y + (rect.Height - iconSz) / 2f,
                    iconSz, iconSz);
                VectorIcons.Draw(g, _icon, iconRect, fg, stroke);
            }
            else if (!string.IsNullOrEmpty(_shortcutHint))
            {
                float padX = 10f * scale;
                float cursorX = rect.X + padX;
                if (_icon != MacIconKind.None)
                {
                    RectangleF iconRect = new RectangleF(cursorX, rect.Y + (rect.Height - iconSz) / 2f, iconSz, iconSz);
                    VectorIcons.Draw(g, _icon, iconRect, fg, stroke);
                    cursorX += iconSz + gap;
                }

                Font hintFont = DesignTokens.FontCaption;
                using (StringFormat lsf = new StringFormat())
                using (StringFormat rsf = new StringFormat())
                {
                    SizeF hintSz = g.MeasureString(_shortcutHint, hintFont, 200, StringFormat.GenericTypographic);
                    float hintW = hintSz.Width + 6f * scale;
                    RectangleF hintRect = new RectangleF(rect.Right - padX - hintW, rect.Y, hintW, rect.Height);
                    Color hintColor = _variant == MacButtonVariant.Primary
                        ? Color.FromArgb(190, pal.TextOnAccent)
                        : (Enabled ? pal.TextMuted : Color.FromArgb(90, pal.TextMuted));
                    rsf.Alignment = StringAlignment.Far;
                    rsf.LineAlignment = StringAlignment.Center;
                    DesignTokens.DrawText(g, _shortcutHint, hintFont, hintColor, hintRect, rsf);

                    RectangleF textRect = new RectangleF(cursorX, rect.Y, Math.Max(10, hintRect.Left - cursorX - 3 * scale), rect.Height);
                    lsf.Alignment = StringAlignment.Near;
                    lsf.LineAlignment = StringAlignment.Center;
                    lsf.Trimming = StringTrimming.EllipsisCharacter;
                    lsf.FormatFlags = StringFormatFlags.NoWrap;
                    DesignTokens.DrawText(g, Text, Font, fg, textRect, lsf);
                }
            }
            else
            {
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.Alignment = StringAlignment.Near;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;

                    SizeF textSz = string.IsNullOrEmpty(Text) ? SizeF.Empty : g.MeasureString(Text, Font, 400, sf);
                    float totalW = textSz.Width + (_icon != MacIconKind.None ? (iconSz + (string.IsNullOrEmpty(Text) ? 0f : gap)) : 0f);
                    float startX = rect.X + Math.Max(5f * scale, (rect.Width - totalW) / 2f);

                    if (_icon != MacIconKind.None)
                    {
                        RectangleF iconRect = new RectangleF(startX, rect.Y + (rect.Height - iconSz) / 2f, iconSz, iconSz);
                        VectorIcons.Draw(g, _icon, iconRect, fg, stroke);
                        startX += iconSz + gap;
                    }

                    if (!string.IsNullOrEmpty(Text))
                    {
                        RectangleF textRect = new RectangleF(startX, rect.Y, Math.Max(4, rect.Right - startX - 3f * scale), rect.Height);
                        DesignTokens.DrawText(g, Text, Font, fg, textRect, sf);
                    }
                }
            }

            g.Restore(state);
        }
    }

    internal class MacSegmentedControl : Control
    {
        private string[] _segments = new string[0];
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;
        private float _thumbPos = 0f;
        private float _targetPos = 0f;
        private readonly Timer _animTimer;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value >= 0 && value < _segments.Length && value != _selectedIndex)
                {
                    _selectedIndex = value;
                    _targetPos = value;
                    _animTimer.Start();
                    Invalidate();
                    if (SelectedIndexChanged != null)
                        SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public MacSegmentedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();
            Cursor = Cursors.Hand;
            _animTimer = new Timer();
            _animTimer.Interval = 16;
            _animTimer.Tick += delegate
            {
                float diff = _targetPos - _thumbPos;
                if (Math.Abs(diff) < 0.015f)
                {
                    _thumbPos = _targetPos;
                    _animTimer.Stop();
                }
                else
                {
                    _thumbPos += diff * 0.28f;
                }
                Invalidate();
            };
        }

        public void SetSegments(string[] labels, int defaultIdx)
        {
            _segments = labels ?? new string[0];
            _selectedIndex = Math.Max(0, Math.Min(defaultIdx, Math.Max(0, _segments.Length - 1)));
            _thumbPos = _selectedIndex;
            _targetPos = _selectedIndex;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
                _animTimer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_segments.Length == 0) return;
            float segW = ClientSize.Width / (float)_segments.Length;
            int idx = Math.Max(0, Math.Min(_segments.Length - 1, (int)(e.X / segW)));
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _segments.Length > 0)
            {
                float segW = ClientSize.Width / (float)_segments.Length;
                int idx = Math.Max(0, Math.Min(_segments.Length - 1, (int)(e.X / segW)));
                SelectedIndex = idx;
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

            if (_segments.Length == 0) return;

            RectangleF track = new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f);
            float rad = 8f * scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (GraphicsPath tp = DesignTokens.CreateRoundedRect(track, rad))
            using (SolidBrush tb = new SolidBrush(pal.SegmentedTrackBg))
            using (Pen tpen = new Pen(pal.Hairline, 1f))
            {
                g.FillPath(tb, tp);
                g.DrawPath(tpen, tp);
            }

            float pad = 2.5f * scale;
            float innerW = track.Width - pad * 2f;
            float segW = innerW / _segments.Length;
            RectangleF thumb = new RectangleF(
                track.X + pad + _thumbPos * segW,
                track.Y + pad,
                segW,
                track.Height - pad * 2f);
            float thumbRad = Math.Max(2f, rad - 2f);

            // Micro shadow under sliding thumb
            RectangleF shadowThumb = new RectangleF(thumb.X, thumb.Y + 1f * scale, thumb.Width, thumb.Height);
            using (GraphicsPath stp = DesignTokens.CreateRoundedRect(shadowThumb, thumbRad))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(pal.IsDark ? 45 : 18, 0, 0, 0)))
            {
                g.FillPath(sb, stp);
            }

            using (GraphicsPath thp = DesignTokens.CreateRoundedRect(thumb, thumbRad))
            using (SolidBrush thb = new SolidBrush(pal.SegmentedThumbBg))
            using (Pen thPen = new Pen(pal.Hairline, 1f))
            {
                g.FillPath(thb, thp);
                g.DrawPath(thPen, thp);
            }

            Font fNormal = DesignTokens.FontCaption;
            Font fBold = DesignTokens.FontCaptionBold;
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                for (int i = 0; i < _segments.Length; i++)
                {
                    RectangleF sr = new RectangleF(track.X + pad + i * segW, track.Y, segW, track.Height);
                    bool active = i == _selectedIndex;
                    Color tc = active ? pal.TextPrimary : (i == _hoverIndex ? pal.TextPrimary : pal.TextSecondary);
                    DesignTokens.DrawText(g, _segments[i], active ? fBold : fNormal, tc, sr, sf);
                }
            }
        }
    }

    internal class IosToggleSwitch : Control
    {
        private bool _checked;
        private bool _isHovered;
        private float _knobPos;
        private readonly Timer _animTimer;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    _animTimer.Start();
                    Invalidate();
                    if (CheckedChanged != null)
                        CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public event EventHandler CheckedChanged;

        public IosToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();
            Cursor = Cursors.Hand;
            Size = new Size(340, 28);
            _animTimer = new Timer();
            _animTimer.Interval = 16;
            _animTimer.Tick += delegate
            {
                float target = _checked ? 1f : 0f;
                float diff = target - _knobPos;
                if (Math.Abs(diff) < 0.02f)
                {
                    _knobPos = target;
                    _animTimer.Stop();
                }
                else
                {
                    _knobPos += diff * 0.30f;
                }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
                _animTimer.Dispose();
            base.Dispose(disposing);
        }

        public void SetInitialChecked(bool value)
        {
            _checked = value;
            _knobPos = value ? 1f : 0f;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _isHovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isHovered = false;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);
            g.Clear(Parent != null ? Parent.BackColor : pal.CardBg);

            // Compact iOS toggle: 36x20 @96dpi on the right or left
            float swW = 36f * scale;
            float swH = 20f * scale;
            float swX = ClientSize.Width - swW - 2f * scale;
            float swY = (ClientSize.Height - swH) / 2f;

            RectangleF track = new RectangleF(swX, swY, swW, swH);
            Color trackColor = DesignTokens.LerpColor(pal.SwitchOff, pal.SwitchOn, _knobPos);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath tp = DesignTokens.CreateRoundedRect(track, swH / 2f))
            using (SolidBrush tb = new SolidBrush(trackColor))
            {
                g.FillPath(tb, tp);
            }

            float pad = 2f * scale;
            float knobD = swH - pad * 2f;
            float travel = swW - pad * 2f - knobD;
            float knobX = swX + pad + _knobPos * travel;
            float knobY = swY + pad;

            using (SolidBrush sb = new SolidBrush(Color.FromArgb(32, 0, 0, 0)))
            {
                g.FillEllipse(sb, knobX, knobY + 1f * scale, knobD, knobD);
            }
            using (SolidBrush kb = new SolidBrush(Color.White))
            {
                g.FillEllipse(kb, knobX, knobY, knobD, knobD);
            }

            RectangleF textRect = new RectangleF(0, 0, Math.Max(40, swX - 12f * scale), ClientSize.Height);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                Color tc = _isHovered ? pal.TextPrimary : pal.TextPrimary;
                DesignTokens.DrawText(g, Text, Font, tc, textRect, sf);
            }
        }
    }

    internal class MacSearchBox : Control
    {
        private readonly TextBox _innerTextBox;
        private readonly MacButton _btnClear;
        private bool _hasFocus;
        private string _placeholderText = "搜索软件名称、发布者、路径或注册表...";

        public string PlaceholderText
        {
            get { return _placeholderText; }
            set { _placeholderText = value ?? ""; Invalidate(); }
        }

        public override string Text
        {
            get { return _innerTextBox.Text; }
            set
            {
                _innerTextBox.Text = value ?? "";
                UpdateState();
            }
        }

        public new event EventHandler TextChanged;

        public MacSearchBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            Cursor = Cursors.IBeam;

            _innerTextBox = new TextBox();
            _innerTextBox.BorderStyle = BorderStyle.None;
            _innerTextBox.Font = DesignTokens.CreateSecondaryFont(false);
            _innerTextBox.Visible = false;
            _innerTextBox.TextChanged += delegate
            {
                UpdateState();
                if (TextChanged != null)
                    TextChanged(this, EventArgs.Empty);
            };
            _innerTextBox.GotFocus += delegate
            {
                _hasFocus = true;
                UpdateState();
                Invalidate();
            };
            _innerTextBox.LostFocus += delegate
            {
                _hasFocus = false;
                UpdateState();
                Invalidate();
            };
            Controls.Add(_innerTextBox);

            _btnClear = new MacButton();
            _btnClear.Variant = MacButtonVariant.Ghost;
            _btnClear.IconKind = MacIconKind.ClearX;
            _btnClear.IconOnly = true;
            _btnClear.CornerRadius = 6;
            _btnClear.Visible = false;
            _btnClear.Click += delegate
            {
                _innerTextBox.Text = "";
                FocusInput();
            };
            Controls.Add(_btnClear);

            Click += delegate { FocusInput(); };
            ApplyTheme();
            LayoutChildren();
        }

        public void ApplyTheme()
        {
            ThemePalette pal = DesignTokens.Current;
            Color bg = _hasFocus ? pal.InputFocusBg : pal.InputBg;
            _innerTextBox.BackColor = bg;
            _innerTextBox.ForeColor = pal.TextPrimary;
            _btnClear.CustomSurfaceColor = bg;
            Invalidate();
        }

        public void FocusInput()
        {
            _hasFocus = true;
            _innerTextBox.Visible = true;
            ApplyTheme();
            _innerTextBox.Focus();
            _innerTextBox.SelectAll();
            Invalidate();
        }

        private void UpdateState()
        {
            bool hasText = !string.IsNullOrEmpty(_innerTextBox.Text);
            bool showInput = _hasFocus || hasText;
            if (_innerTextBox.Visible != showInput)
                _innerTextBox.Visible = showInput;
            _btnClear.Visible = hasText;
            LayoutChildren();
            ApplyTheme();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_innerTextBox == null || _btnClear == null)
                return;

            float scale = DesignTokens.GetDpiScale(this);
            int leftPad = DesignTokens.Scale(scale, 30);
            int clearSz = Math.Max(20, ClientSize.Height - DesignTokens.Scale(scale, 6));
            int rightPad = DesignTokens.Scale(scale, 4);

            _btnClear.Size = new Size(clearSz, clearSz);
            _btnClear.Location = new Point(ClientSize.Width - clearSz - rightPad, (ClientSize.Height - clearSz) / 2);

            int tbH = Math.Max(15, _innerTextBox.PreferredHeight);
            int tbTop = Math.Max(2, (ClientSize.Height - tbH) / 2);
            int rightLimit = _btnClear.Visible ? (_btnClear.Left - 4) : (ClientSize.Width - DesignTokens.Scale(scale, 48));
            _innerTextBox.SetBounds(leftPad, tbTop, Math.Max(40, rightLimit - leftPad), tbH);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);

            g.Clear(Parent != null ? Parent.BackColor : pal.TitlebarBg);

            float m = 2f * scale;
            RectangleF rect = new RectangleF(m, m, Math.Max(4, ClientSize.Width - m * 2), Math.Max(4, ClientSize.Height - m * 2));
            float rad = 8f * scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_hasFocus)
            {
                RectangleF ring = new RectangleF(rect.X - 1.5f * scale, rect.Y - 1.5f * scale, rect.Width + 3f * scale, rect.Height + 3f * scale);
                using (GraphicsPath rp = DesignTokens.CreateRoundedRect(ring, rad + 1.5f * scale))
                using (Pen rpen = new Pen(pal.FocusRing, 3f * scale))
                {
                    g.DrawPath(rpen, rp);
                }
            }

            Color bg = _hasFocus ? pal.InputFocusBg : pal.InputBg;
            Color border = _hasFocus ? pal.Accent : pal.Hairline;
            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(rect, rad))
            using (SolidBrush fb = new SolidBrush(bg))
            using (Pen bpen = new Pen(border, 1f))
            {
                g.FillPath(fb, bp);
                g.DrawPath(bpen, bp);
            }

            float iconSz = 13f * scale;
            RectangleF iconRect = new RectangleF(rect.X + 9f * scale, rect.Y + (rect.Height - iconSz) / 2f, iconSz, iconSz);
            VectorIcons.Draw(g, MacIconKind.Search, iconRect, _hasFocus ? pal.Accent : pal.TextMuted, 1.5f * scale);

            if (!_innerTextBox.Visible)
            {
                Font f = DesignTokens.FontSecondary;
                Font keyFont = DesignTokens.FontCaption;
                using (StringFormat lsf = new StringFormat())
                using (StringFormat rsf = new StringFormat())
                {
                    string hint = "Ctrl+F";
                    SizeF hSz = g.MeasureString(hint, keyFont);
                    RectangleF keyBox = new RectangleF(rect.Right - hSz.Width - 14f * scale, rect.Y + (rect.Height - 18f * scale) / 2f, hSz.Width + 8f * scale, 18f * scale);
                    using (GraphicsPath kp = DesignTokens.CreateRoundedRect(keyBox, 4f * scale))
                    using (Pen kpen = new Pen(pal.Hairline, 1f))
                    {
                        g.DrawPath(kpen, kp);
                    }
                    rsf.Alignment = StringAlignment.Center;
                    rsf.LineAlignment = StringAlignment.Center;
                    DesignTokens.DrawText(g, hint, keyFont, pal.TextMuted, keyBox, rsf);

                    float textLeft = iconRect.Right + 7f * scale;
                    RectangleF phRect = new RectangleF(textLeft, rect.Y, Math.Max(30, keyBox.Left - textLeft - 6f * scale), rect.Height);
                    lsf.Alignment = StringAlignment.Near;
                    lsf.LineAlignment = StringAlignment.Center;
                    lsf.Trimming = StringTrimming.EllipsisCharacter;
                    lsf.FormatFlags = StringFormatFlags.NoWrap;
                    DesignTokens.DrawText(g, PlaceholderText, f, pal.TextMuted, phRect, lsf);
                }
            }
        }
    }

    internal class MacSidebar : Control
    {
        public class SidebarEntry
        {
            public string Key;
            public string Title;
            public MacIconKind Icon;
            public int Count;
            public string BadgeText;
            public bool IsDangerBadge;
        }

        private readonly List<SidebarEntry> _entries = new List<SidebarEntry>();
        private string _selectedKey = "JunkScan";
        private int _hoverIndex = -1;
        private bool _adminHover;
        private bool _isAdmin;

        private string _diskLabel = "本地磁盘 (C:)";
        private double _diskUsedGB = 0;
        private double _diskTotalGB = 0;
        private float _diskUsedRatio = 0f;

        public event EventHandler<string> CategorySelected;
        public event EventHandler AdminClicked;

        public string SelectedKey
        {
            get { return _selectedKey; }
            set { _selectedKey = value; Invalidate(); }
        }

        public bool IsAdmin
        {
            get { return _isAdmin; }
            set { _isAdmin = value; Invalidate(); }
        }

        public MacSidebar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            RefreshDiskUsage();
        }

        private bool _refreshingDisk;

        public void RefreshDiskUsage()
        {
            if (_refreshingDisk)
                return;
            _refreshingDisk = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string lbl = "本地磁盘 (C:)";
                double totalGb = 0;
                double usedGb = 0;
                float ratio = 0f;
                try
                {
                    string sysRoot = System.IO.Path.GetPathRoot(Environment.SystemDirectory);
                    if (string.IsNullOrEmpty(sysRoot))
                        sysRoot = "C:\\";
                    System.IO.DriveInfo di = new System.IO.DriveInfo(sysRoot);
                    if (di.IsReady && di.TotalSize > 0)
                    {
                        long used = Math.Max(0L, di.TotalSize - di.AvailableFreeSpace);
                        totalGb = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                        usedGb = used / (1024.0 * 1024.0 * 1024.0);
                        ratio = Math.Max(0f, Math.Min(1f, (float)(used / (double)di.TotalSize)));
                        string letter = sysRoot.TrimEnd('\\');
                        lbl = string.Format("本地磁盘 ({0})", letter);
                    }
                }
                catch
                {
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _refreshingDisk = false;
                            if (IsDisposed) return;
                            _diskLabel = lbl;
                            _diskTotalGB = totalGb;
                            _diskUsedGB = usedGb;
                            _diskUsedRatio = ratio;
                            Invalidate();
                        });
                        return;
                    }
                }
                catch
                {
                }
                _refreshingDisk = false;
            });
        }

        public void SetEntries(List<SidebarEntry> entries)
        {
            _entries.Clear();
            if (entries != null)
                _entries.AddRange(entries);
            Invalidate();
        }

        private List<RectangleF> ComputeNavRects(float scale)
        {
            List<RectangleF> rects = new List<RectangleF>(_entries.Count);
            float padX = 14f * scale;
            float y = 78f * scale;
            float rowH = 40f * scale;
            float rowGap = 6f * scale;
            float width = Math.Max(40f, ClientSize.Width - padX * 2f - 1f);
            for (int i = 0; i < _entries.Count; i++)
            {
                rects.Add(new RectangleF(padX, y, width, rowH));
                y += rowH + rowGap;
            }
            return rects;
        }

        private RectangleF GetAdminRect(float scale)
        {
            float padX = 14f * scale;
            float h = 30f * scale;
            return new RectangleF(padX, ClientSize.Height - h - 14f * scale, ClientSize.Width - padX * 2f - 1f, h);
        }

        private RectangleF GetDiskCardRect(float scale)
        {
            RectangleF admin = GetAdminRect(scale);
            float h = 68f * scale;
            return new RectangleF(admin.X, admin.Y - h - 10f * scale, admin.Width, h);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float scale = DesignTokens.GetDpiScale(this);
            List<RectangleF> rects = ComputeNavRects(scale);

            int nextHover = -1;
            for (int i = 0; i < rects.Count; i++)
            {
                if (rects[i].Contains(e.Location))
                {
                    nextHover = i;
                    break;
                }
            }
            bool nextAdminHover = !_isAdmin && GetAdminRect(scale).Contains(e.Location);
            Cursor = (nextHover >= 0 || nextAdminHover) ? Cursors.Hand : Cursors.Default;
            if (nextHover != _hoverIndex || nextAdminHover != _adminHover)
            {
                _hoverIndex = nextHover;
                _adminHover = nextAdminHover;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            _adminHover = false;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            float scale = DesignTokens.GetDpiScale(this);
            List<RectangleF> rects = ComputeNavRects(scale);

            for (int i = 0; i < rects.Count; i++)
            {
                if (rects[i].Contains(e.Location))
                {
                    _selectedKey = _entries[i].Key;
                    Invalidate();
                    if (CategorySelected != null)
                        CategorySelected(this, _selectedKey);
                    return;
                }
            }
            if (!_isAdmin && GetAdminRect(scale).Contains(e.Location))
            {
                if (AdminClicked != null)
                    AdminClicked(this, EventArgs.Empty);
                return;
            }
            if (e.Clicks == 1)
            {
                Form host = FindForm();
                if (host != null && host.IsHandleCreated)
                    NativeMethods.BeginWindowDrag(host.Handle);
            }
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            Point pt = PointToClient(Control.MousePosition);
            float scale = DesignTokens.GetDpiScale(this);
            if (pt.Y <= 70f * scale)
            {
                Form host = FindForm();
                if (host != null)
                {
                    host.WindowState = host.WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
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
            g.Clear(pal.SidebarBg);

            using (Pen div = new Pen(pal.Hairline, 1f))
            {
                g.DrawLine(div, ClientSize.Width - 1, 0, ClientSize.Width - 1, ClientSize.Height);
            }

            float padX = 16f * scale;
            float logoSz = 28f * scale;
            float logoY = 18f * scale;
            RectangleF logoRect = new RectangleF(padX, logoY, logoSz, logoSz);
            VectorIcons.Draw(g, MacIconKind.AppLogo, logoRect, pal.Accent, 1.5f * scale);

            Font brandFont = DesignTokens.FontTitle;
            Font subBrandFont = DesignTokens.FontCaption;
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                RectangleF brRect = new RectangleF(logoRect.Right + 10f * scale, logoY - 1f * scale, ClientSize.Width - logoRect.Right - 18f * scale, 18f * scale);
                DesignTokens.DrawText(g, "rubbish T", brandFont, pal.TextPrimary, brRect, lsf);
                RectangleF subRect = new RectangleF(logoRect.Right + 10f * scale, logoY + 16f * scale, ClientSize.Width - logoRect.Right - 18f * scale, 13f * scale);
                DesignTokens.DrawText(g, "FLUENT CLEANER", subBrandFont, pal.TextMuted, subRect, lsf);

                using (Pen hdiv = new Pen(pal.Hairline, 1f))
                {
                    g.DrawLine(hdiv, 14f * scale, 62f * scale, ClientSize.Width - 14f * scale, 62f * scale);
                }

                Font rowFont = DesignTokens.FontBody;
                Font rowBold = DesignTokens.FontBodyBold;
                Font badgeFont = DesignTokens.FontCaption;
                List<RectangleF> rects = ComputeNavRects(scale);
                float iconSz = 16f * scale;

                for (int i = 0; i < _entries.Count; i++)
                {
                    SidebarEntry ent = _entries[i];
                    RectangleF r = rects[i];
                    bool sel = string.Equals(ent.Key, _selectedKey, StringComparison.Ordinal);
                    bool hov = i == _hoverIndex;

                    if (sel || hov)
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (GraphicsPath rp = DesignTokens.CreateRoundedRect(r, 8f * scale))
                        using (SolidBrush sb = new SolidBrush(sel ? pal.SidebarSelected : pal.SidebarHover))
                        {
                            g.FillPath(sb, rp);
                        }
                        if (sel)
                        {
                            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(r, 8f * scale))
                            using (Pen sp = new Pen(Color.FromArgb(85, pal.Accent), 1f))
                            {
                                g.DrawPath(sp, bp);
                            }
                            RectangleF ind = new RectangleF(r.X + 2f * scale, r.Y + 9f * scale, 3f * scale, r.Height - 18f * scale);
                            using (GraphicsPath ip = DesignTokens.CreateRoundedRect(ind, 1.5f * scale))
                            using (SolidBrush ib = new SolidBrush(pal.Accent))
                            {
                                g.FillPath(ib, ip);
                            }
                        }
                    }

                    Color iconColor = sel
                        ? pal.Accent
                        : (ent.IsDangerBadge && ent.Count > 0 ? pal.Danger : pal.TextSecondary);
                    Color textColor = sel ? pal.TextPrimary : (hov ? pal.TextPrimary : pal.TextSecondary);

                    RectangleF ir = new RectangleF(r.X + 12f * scale, r.Y + (r.Height - iconSz) / 2f, iconSz, iconSz);
                    VectorIcons.Draw(g, ent.Icon, ir, iconColor, 1.6f * scale);

                    float textRight = r.Right - 10f * scale;
                    string badgeStr = !string.IsNullOrEmpty(ent.BadgeText)
                        ? ent.BadgeText
                        : (ent.Count > 0 ? ent.Count.ToString() : "");
                    if (!string.IsNullOrEmpty(badgeStr))
                    {
                        SizeF bsz = g.MeasureString(badgeStr, badgeFont);
                        float bw = bsz.Width + 10f * scale;
                        float bh = 18f * scale;
                        RectangleF bRect = new RectangleF(r.Right - bw - 8f * scale, r.Y + (r.Height - bh) / 2f, bw, bh);
                        Color bBg = sel
                            ? Color.FromArgb(40, pal.Accent)
                            : (ent.IsDangerBadge ? pal.DangerSoftFill : pal.SubtleCardBg);
                        Color bFg = sel
                            ? pal.Accent
                            : (ent.IsDangerBadge ? pal.Danger : pal.TextSecondary);
                        using (GraphicsPath bp2 = DesignTokens.CreateRoundedRect(bRect, bh / 2f))
                        using (SolidBrush bb = new SolidBrush(bBg))
                        {
                            g.FillPath(bb, bp2);
                        }
                        using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            DesignTokens.DrawText(g, badgeStr, badgeFont, bFg, bRect, csf);
                        }
                        textRight = bRect.Left - 6f * scale;
                    }

                    float tx = ir.Right + 10f * scale;
                    RectangleF tr = new RectangleF(tx, r.Y, Math.Max(20, textRight - tx), r.Height);
                    lsf.Trimming = StringTrimming.EllipsisCharacter;
                    DesignTokens.DrawText(g, ent.Title, sel ? rowBold : rowFont, textColor, tr, lsf);
                }

                RectangleF diskCard = GetDiskCardRect(scale);
                DesignTokens.DrawGlassCard(g, diskCard, 9f * scale, pal, false);
                float dcPad = 10f * scale;
                string pctStr = _diskTotalGB > 0 ? string.Format("{0:F0}%", _diskUsedRatio * 100f) : "-";
                Color barColor = _diskUsedRatio >= 0.90f ? pal.Danger : (_diskUsedRatio >= 0.78f ? pal.WarningAmber : pal.Accent);

                RectangleF lblRect = new RectangleF(diskCard.X + dcPad, diskCard.Y + 8f * scale, diskCard.Width - dcPad * 2 - 36f * scale, 16f * scale);
                DesignTokens.DrawText(g, _diskLabel, DesignTokens.FontCaptionBold, pal.TextPrimary, lblRect, lsf);
                RectangleF pctRect = new RectangleF(diskCard.Right - dcPad - 40f * scale, diskCard.Y + 8f * scale, 40f * scale, 16f * scale);
                DesignTokens.DrawText(g, pctStr, DesignTokens.FontMono, barColor, pctRect, rsf);

                float barH = 6f * scale;
                RectangleF trackRect = new RectangleF(diskCard.X + dcPad, diskCard.Y + 29f * scale, diskCard.Width - dcPad * 2, barH);
                using (GraphicsPath tp = DesignTokens.CreateRoundedRect(trackRect, barH / 2f))
                using (SolidBrush tb = new SolidBrush(pal.IsDark ? Color.FromArgb(33, 38, 45) : pal.SegmentedTrackBg))
                {
                    g.FillPath(tb, tp);
                }
                if (_diskUsedRatio > 0.01f)
                {
                    float fw = Math.Max(barH, trackRect.Width * _diskUsedRatio);
                    RectangleF fillRect = new RectangleF(trackRect.X, trackRect.Y, fw, barH);
                    using (GraphicsPath fp = DesignTokens.CreateRoundedRect(fillRect, barH / 2f))
                    using (SolidBrush fb = new SolidBrush(barColor))
                    {
                        g.FillPath(fb, fp);
                    }
                }

                string capStr = _diskTotalGB > 0
                    ? string.Format("已用 {0:F0} GB / {1:F0} GB", _diskUsedGB, _diskTotalGB)
                    : "容量读取中...";
                RectangleF capRect = new RectangleF(diskCard.X + dcPad, diskCard.Y + 41f * scale, diskCard.Width - dcPad * 2, 18f * scale);
                DesignTokens.DrawText(g, capStr, DesignTokens.FontMono, pal.TextSecondary, capRect, lsf);

                RectangleF adminRect = GetAdminRect(scale);
                Color adminFill = _adminHover ? pal.BtnSecondaryHover : pal.CardBg;
                using (GraphicsPath ap = DesignTokens.CreateRoundedRect(adminRect, 8f * scale))
                using (SolidBrush ab = new SolidBrush(adminFill))
                using (Pen apen = new Pen(pal.CardBorder, 1f))
                {
                    g.FillPath(ab, ap);
                    g.DrawPath(apen, ap);
                }

                float dotSz = 7f * scale;
                float dotX = adminRect.X + 10f * scale;
                float dotY = adminRect.Y + (adminRect.Height - dotSz) / 2f;
                using (SolidBrush db = new SolidBrush(_isAdmin ? pal.SuccessDot : pal.WarningAmber))
                {
                    g.FillEllipse(db, dotX, dotY, dotSz, dotSz);
                }
                string adminText = _isAdmin ? "已获管理员权限" : "普通权限 · 点击提权";
                RectangleF atr = new RectangleF(dotX + dotSz + 8f * scale, adminRect.Y, adminRect.Right - (dotX + dotSz + 14f * scale), adminRect.Height);
                DesignTokens.DrawText(g, adminText, DesignTokens.FontCaption, pal.TextSecondary, atr, lsf);
            }
        }
    }

    internal class MacContextMenuRenderer : ToolStripProfessionalRenderer
    {
        public MacContextMenuRenderer()
            : base(new MacMenuColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            using (SolidBrush sb = new SolidBrush(pal.PopoverBg))
            {
                e.Graphics.FillRectangle(sb, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            Rectangle r = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            using (Pen p = new Pen(pal.StrongHairline, 1f))
            {
                e.Graphics.DrawRectangle(p, r);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            if (e.Item.Selected && e.Item.Enabled)
            {
                RectangleF r = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 5f))
                using (SolidBrush sb = new SolidBrush(pal.AccentSoftFill))
                {
                    e.Graphics.FillPath(sb, gp);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            e.TextColor = !e.Item.Enabled ? pal.TextMuted : pal.TextPrimary;
            if ((e.TextFormat & TextFormatFlags.Right) == TextFormatFlags.Right ||
                e.Item.IsOnDropDown && e.Text != e.Item.Text)
            {
                e.TextColor = pal.TextMuted;
            }
            base.OnRenderItemText(e);
        }
    }

    internal class MacMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return DesignTokens.Current.PopoverBg; } }
        public override Color ImageMarginGradientBegin { get { return DesignTokens.Current.PopoverBg; } }
        public override Color ImageMarginGradientMiddle { get { return DesignTokens.Current.PopoverBg; } }
        public override Color ImageMarginGradientEnd { get { return DesignTokens.Current.PopoverBg; } }
        public override Color MenuBorder { get { return DesignTokens.Current.StrongHairline; } }
        public override Color SeparatorDark { get { return DesignTokens.Current.Hairline; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
    }
}
