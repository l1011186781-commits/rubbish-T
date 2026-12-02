using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OmniUninstaller
{
    internal class MacCardPanel : Panel
    {
        private int _cornerRadius = 10;
        private bool _drawShadow = true;

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; Invalidate(); }
        }

        public bool DrawShadow
        {
            get { return _drawShadow; }
            set { _drawShadow = value; Invalidate(); }
        }

        public MacCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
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

            int pad = _drawShadow ? DesignTokens.Scale(scale, 2) : 0;
            RectangleF cardRect = new RectangleF(pad, pad, Math.Max(4, ClientSize.Width - pad * 2), Math.Max(4, ClientSize.Height - pad * 2 - (_drawShadow ? 1 : 0)));
            float rad = _cornerRadius * scale;

            if (_drawShadow && !pal.IsDark)
                DesignTokens.DrawSoftCardShadow(g, cardRect, rad);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = DesignTokens.CreateRoundedRect(cardRect, rad))
            using (SolidBrush fb = new SolidBrush(pal.CardBg))
            {
                g.FillPath(fb, gp);
            }

            RectangleF br = new RectangleF(cardRect.X + 0.5f, cardRect.Y + 0.5f, cardRect.Width - 1f, cardRect.Height - 1f);
            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(br, Math.Max(0.5f, rad - 0.5f)))
            using (Pen pen = new Pen(pal.CardBorder, 1f))
            {
                g.DrawPath(pen, bp);
            }

            base.OnPaint(e);
        }
    }

    internal class MacSoftwareListView : Control
    {
        private class ColumnDef
        {
            public string Title;
            public int BaseWidth;
            public StringAlignment Alignment;
            public bool IsMono;
        }

        private readonly ColumnDef[] _columns;
        private readonly List<SoftwareItem> _items = new List<SoftwareItem>();
        private readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        private int _sortColumn = 0;
        private SortOrder _sortOrder = SortOrder.Ascending;
        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private int _scrollY = 0;
        private int _scrollX = 0;
        private bool _draggingScrollbar;
        private int _dragStartMouseY;
        private int _dragStartScrollY;
        private int _resizingColIndex = -1;
        private int _resizeStartX;
        private int _resizeStartWidth;

        // Auto-hiding macOS 6px overlay scrollbar state
        private float _scrollbarOpacity = 0f;
        private bool _scrollbarHovered;
        private DateTime _lastScrollTime = DateTime.MinValue;
        private readonly Timer _scrollFadeTimer;
        private readonly ToolTip _hoverTip;
        private int _lastTipRow = -1;
        private int _lastTipCol = -1;

        public event EventHandler SelectedIndexChanged;

        public int ItemCount
        {
            get { return _items.Count; }
        }

        public SoftwareItem SelectedSoftware
        {
            get
            {
                if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
                    return _items[_selectedIndex];
                return null;
            }
        }

        public MacSoftwareListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();

            _columns = new ColumnDef[]
            {
                new ColumnDef { Title = "软件名称", BaseWidth = 164, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "来源分类", BaseWidth = 88, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "发布者", BaseWidth = 88, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "版本", BaseWidth = 68, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "大小", BaseWidth = 68, Alignment = StringAlignment.Far, IsMono = true },
                new ColumnDef { Title = "安装日期", BaseWidth = 82, Alignment = StringAlignment.Center, IsMono = true },
                new ColumnDef { Title = "安装路径 / 包名", BaseWidth = 150, Alignment = StringAlignment.Near, IsMono = false }
            };

            _scrollFadeTimer = new Timer();
            _scrollFadeTimer.Interval = 30;
            _scrollFadeTimer.Tick += OnScrollFadeTick;

            _hoverTip = new ToolTip();
            _hoverTip.InitialDelay = 400;
            _hoverTip.ReshowDelay = 120;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_scrollFadeTimer != null) _scrollFadeTimer.Dispose();
                if (_hoverTip != null) _hoverTip.Dispose();
                foreach (Bitmap b in _icons.Values)
                {
                    try { b.Dispose(); } catch { }
                }
                _icons.Clear();
            }
            base.Dispose(disposing);
        }

        private void WakeScrollbar()
        {
            _lastScrollTime = DateTime.UtcNow;
            if (_scrollbarOpacity < 1f || !_scrollFadeTimer.Enabled)
                _scrollFadeTimer.Start();
        }

        private void InvalidateScrollbar(float scale)
        {
            int w = DesignTokens.Scale(scale, 18);
            Invalidate(new Rectangle(Math.Max(0, ClientSize.Width - w), 0, w, ClientSize.Height));
        }

        private void OnScrollFadeTick(object sender, EventArgs e)
        {
            bool keepVisible = _draggingScrollbar || _scrollbarHovered ||
                (DateTime.UtcNow - _lastScrollTime).TotalMilliseconds < 900;
            float target = keepVisible ? 1f : 0f;
            float step = keepVisible ? 0.25f : 0.10f;
            float scale = DesignTokens.GetDpiScale(this);

            if (Math.Abs(_scrollbarOpacity - target) > 0.02f)
            {
                _scrollbarOpacity = _scrollbarOpacity < target
                    ? Math.Min(1f, _scrollbarOpacity + step)
                    : Math.Max(0f, _scrollbarOpacity - step);
                InvalidateScrollbar(scale);
            }
            else
            {
                _scrollbarOpacity = target;
                InvalidateScrollbar(scale);
                if (!keepVisible && _scrollbarOpacity <= 0.01f)
                    _scrollFadeTimer.Stop();
            }
        }

        public void SetIcons(Dictionary<string, Bitmap> iconMap)
        {
            foreach (Bitmap b in _icons.Values)
            {
                try { b.Dispose(); } catch { }
            }
            _icons.Clear();
            if (iconMap != null)
            {
                foreach (KeyValuePair<string, Bitmap> kv in iconMap)
                    _icons[kv.Key] = new Bitmap(kv.Value);
            }
            Invalidate();
        }

        public void SetItems(List<SoftwareItem> items)
        {
            string prevId = SelectedSoftware != null ? SelectedSoftware.Id : null;
            _items.Clear();
            if (items != null)
                _items.AddRange(items);

            SortInternal();

            _selectedIndex = -1;
            if (!string.IsNullOrEmpty(prevId))
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (string.Equals(_items[i].Id, prevId, StringComparison.Ordinal))
                    {
                        _selectedIndex = i;
                        break;
                    }
                }
            }

            ClampScroll();
            Invalidate();
            if (SelectedIndexChanged != null)
                SelectedIndexChanged(this, EventArgs.Empty);
        }

        private int GetRowHeight(float scale) { return DesignTokens.Scale(scale, 34); }
        private int GetHeaderHeight(float scale) { return DesignTokens.Scale(scale, 32); }

        private RectangleF GetCardRect(float scale)
        {
            int pad = DesignTokens.Scale(scale, 2);
            return new RectangleF(pad, pad, Math.Max(10, ClientSize.Width - pad * 2), Math.Max(10, ClientSize.Height - pad * 2 - 1));
        }

        private int GetColumnWidth(int idx, float scale, RectangleF cardRect)
        {
            if (idx < _columns.Length - 1)
                return DesignTokens.Scale(scale, _columns[idx].BaseWidth);

            int used = 0;
            for (int i = 0; i < _columns.Length - 1; i++)
                used += DesignTokens.Scale(scale, _columns[i].BaseWidth);
            int baseLast = DesignTokens.Scale(scale, _columns[idx].BaseWidth);
            int availLast = (int)cardRect.Width - used - DesignTokens.Scale(scale, 8);
            return Math.Max(baseLast, availLast);
        }

        private int GetTotalColumnsWidth(float scale, RectangleF cardRect)
        {
            int total = 0;
            for (int i = 0; i < _columns.Length; i++)
                total += GetColumnWidth(i, scale, cardRect);
            return total;
        }

        private void SortInternal()
        {
            _items.Sort(delegate(SoftwareItem a, SoftwareItem b)
            {
                int cmp = 0;
                switch (_sortColumn)
                {
                    case 0: cmp = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); break;
                    case 1: cmp = string.Compare(a.GetSourceCategoryLabel(), b.GetSourceCategoryLabel(), StringComparison.CurrentCultureIgnoreCase); break;
                    case 2: cmp = string.Compare(a.Publisher, b.Publisher, StringComparison.CurrentCultureIgnoreCase); break;
                    case 3: cmp = string.Compare(a.Version, b.Version, StringComparison.CurrentCultureIgnoreCase); break;
                    case 4: cmp = a.EstimatedSizeKB.CompareTo(b.EstimatedSizeKB); break;
                    case 5: cmp = string.Compare(a.InstallDate, b.InstallDate, StringComparison.OrdinalIgnoreCase); break;
                    case 6:
                        string pa = !string.IsNullOrEmpty(a.InstallLocation) ? a.InstallLocation : a.PackageFullName;
                        string pb = !string.IsNullOrEmpty(b.InstallLocation) ? b.InstallLocation : b.PackageFullName;
                        cmp = string.Compare(pa, pb, StringComparison.CurrentCultureIgnoreCase);
                        break;
                }
                if (_sortOrder == SortOrder.Descending)
                    cmp = -cmp;
                return cmp;
            });
        }

        private void ClampScroll()
        {
            float scale = DesignTokens.GetDpiScale(this);
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);
            int viewH = Math.Max(1, (int)card.Height - headerH - 4);
            int totalH = _items.Count * rowH;
            int maxScrollY = Math.Max(0, totalH - viewH);
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScrollY) _scrollY = maxScrollY;

            int totalW = GetTotalColumnsWidth(scale, card);
            int viewW = Math.Max(1, (int)card.Width - 4);
            int maxScrollX = Math.Max(0, totalW - viewW);
            if (_scrollX < 0) _scrollX = 0;
            if (_scrollX > maxScrollX) _scrollX = maxScrollX;
        }

        private void EnsureIndexVisible(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            float scale = DesignTokens.GetDpiScale(this);
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);
            int viewH = Math.Max(rowH, (int)card.Height - headerH - 4);
            int top = index * rowH;
            int bottom = top + rowH;
            if (top < _scrollY) _scrollY = top;
            else if (bottom > _scrollY + viewH) _scrollY = bottom - viewH;
            ClampScroll();
            WakeScrollbar();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ClampScroll();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down ||
                keyData == Keys.PageUp || keyData == Keys.PageDown ||
                keyData == Keys.Home || keyData == Keys.End)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Count == 0) return;

            int next = _selectedIndex;
            float scale = DesignTokens.GetDpiScale(this);
            int pageRows = Math.Max(1, (int)(GetCardRect(scale).Height - GetHeaderHeight(scale)) / GetRowHeight(scale));

            if (e.KeyCode == Keys.Down) next = Math.Min(_items.Count - 1, _selectedIndex + 1);
            else if (e.KeyCode == Keys.Up) next = Math.Max(0, _selectedIndex <= 0 ? 0 : _selectedIndex - 1);
            else if (e.KeyCode == Keys.PageDown) next = Math.Min(_items.Count - 1, (_selectedIndex < 0 ? 0 : _selectedIndex) + pageRows);
            else if (e.KeyCode == Keys.PageUp) next = Math.Max(0, (_selectedIndex < 0 ? 0 : _selectedIndex) - pageRows);
            else if (e.KeyCode == Keys.Home) next = 0;
            else if (e.KeyCode == Keys.End) next = _items.Count - 1;
            else return;

            if (next != _selectedIndex)
            {
                _selectedIndex = next;
                EnsureIndexVisible(_selectedIndex);
                Invalidate();
                if (SelectedIndexChanged != null)
                    SelectedIndexChanged(this, EventArgs.Empty);
            }
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Shift) == Keys.Shift)
            {
                _scrollX -= e.Delta / 2;
            }
            else
            {
                float scale = DesignTokens.GetDpiScale(this);
                int step = GetRowHeight(scale) * 3;
                _scrollY -= (e.Delta > 0 ? step : -step);
            }
            ClampScroll();
            WakeScrollbar();
            Invalidate();
        }

        private void InvalidateRow(int rowIndex, float scale, RectangleF card, int headerH, int rowH)
        {
            if (rowIndex < 0) return;
            int y = (int)Math.Floor(card.Y + headerH + (rowIndex * rowH - _scrollY));
            Rectangle r = new Rectangle((int)card.X, y - 1, (int)card.Width, rowH + 3);
            Invalidate(r);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float scale = DesignTokens.GetDpiScale(this);
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);

            if (_resizingColIndex >= 0)
            {
                int delta = (int)Math.Round((e.X - _resizeStartX) / scale);
                _columns[_resizingColIndex].BaseWidth = Math.Max(48, _resizeStartWidth + delta);
                ClampScroll();
                Invalidate();
                return;
            }

            if (_draggingScrollbar)
            {
                int trackH = Math.Max(20, (int)card.Height - headerH - 8);
                int totalH = _items.Count * rowH;
                int dy = e.Y - _dragStartMouseY;
                _scrollY = _dragStartScrollY + (int)(dy * (totalH / (float)trackH));
                ClampScroll();
                WakeScrollbar();
                Invalidate();
                return;
            }

            bool nearScroll = e.X >= card.Right - DesignTokens.Scale(scale, 18) && e.Y > card.Y + headerH;
            if (nearScroll != _scrollbarHovered)
            {
                _scrollbarHovered = nearScroll;
                WakeScrollbar();
            }

            if (e.Y >= card.Y && e.Y <= card.Y + headerH)
            {
                int divider = HitTestColumnDivider(e.X, scale, card);
                Cursor = divider >= 0 ? Cursors.VSplit : Cursors.Hand;
                if (_hoverIndex != -1)
                {
                    int oldH = _hoverIndex;
                    _hoverIndex = -1;
                    InvalidateRow(oldH, scale, card, headerH, rowH);
                }
                return;
            }

            Cursor = Cursors.Default;
            if (e.X >= card.X && e.X < card.Right - DesignTokens.Scale(scale, 10) &&
                e.Y > card.Y + headerH && e.Y < card.Bottom)
            {
                int idx = ((e.Y - (int)card.Y - headerH) + _scrollY) / rowH;
                if (idx < 0 || idx >= _items.Count) idx = -1;
                if (idx != _hoverIndex)
                {
                    int oldH = _hoverIndex;
                    _hoverIndex = idx;
                    InvalidateRow(oldH, scale, card, headerH, rowH);
                    InvalidateRow(_hoverIndex, scale, card, headerH, rowH);
                }
                int colHit = HitTestColumnHeader(e.X, scale, card);
                if (idx != _lastTipRow || colHit != _lastTipCol)
                {
                    _lastTipRow = idx;
                    _lastTipCol = colHit;
                    if (idx >= 0 && idx < _items.Count && (colHit == 0 || colHit == 2 || colHit == 6))
                    {
                        string cellTip = GetCellText(_items[idx], colHit);
                        if (!string.IsNullOrEmpty(cellTip) && cellTip.Length > 20)
                            _hoverTip.SetToolTip(this, cellTip);
                        else
                            _hoverTip.SetToolTip(this, "");
                    }
                    else
                    {
                        _hoverTip.SetToolTip(this, "");
                    }
                }
            }
            else if (_hoverIndex != -1)
            {
                int oldH = _hoverIndex;
                _hoverIndex = -1;
                _lastTipRow = -1;
                _hoverTip.SetToolTip(this, "");
                InvalidateRow(oldH, scale, card, headerH, rowH);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _scrollbarHovered = false;
            _lastTipRow = -1;
            _hoverTip.SetToolTip(this, "");
            if (_hoverIndex != -1)
            {
                float scale = DesignTokens.GetDpiScale(this);
                int oldH = _hoverIndex;
                _hoverIndex = -1;
                InvalidateRow(oldH, scale, GetCardRect(scale), GetHeaderHeight(scale), GetRowHeight(scale));
            }
            if (_resizingColIndex < 0) Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            float scale = DesignTokens.GetDpiScale(this);
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);

            if (e.Button == MouseButtons.Left)
            {
                if (e.Y >= card.Y && e.Y <= card.Y + headerH && e.X >= card.X && e.X < card.Right)
                {
                    int divider = HitTestColumnDivider(e.X, scale, card);
                    if (divider >= 0)
                    {
                        _resizingColIndex = divider;
                        _resizeStartX = e.X;
                        _resizeStartWidth = _columns[divider].BaseWidth;
                        return;
                    }

                    int colIdx = HitTestColumnHeader(e.X, scale, card);
                    if (colIdx >= 0)
                    {
                        if (_sortColumn == colIdx)
                            _sortOrder = _sortOrder == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
                        else
                        {
                            _sortColumn = colIdx;
                            _sortOrder = SortOrder.Ascending;
                        }
                        string prevId = SelectedSoftware != null ? SelectedSoftware.Id : null;
                        SortInternal();
                        if (!string.IsNullOrEmpty(prevId))
                        {
                            for (int i = 0; i < _items.Count; i++)
                            {
                                if (string.Equals(_items[i].Id, prevId, StringComparison.Ordinal))
                                {
                                    _selectedIndex = i;
                                    break;
                                }
                            }
                        }
                        Invalidate();
                        return;
                    }
                }

                if (e.X >= card.Right - DesignTokens.Scale(scale, 14) && e.Y > card.Y + headerH)
                {
                    int totalH = _items.Count * rowH;
                    int viewH = Math.Max(1, (int)card.Height - headerH - 4);
                    if (totalH > viewH)
                    {
                        _draggingScrollbar = true;
                        _dragStartMouseY = e.Y;
                        _dragStartScrollY = _scrollY;
                        WakeScrollbar();
                        return;
                    }
                }
            }

            if (e.X >= card.X && e.X < card.Right && e.Y > card.Y + headerH && e.Y < card.Bottom)
            {
                int idx = ((e.Y - (int)card.Y - headerH) + _scrollY) / rowH;
                if (idx >= 0 && idx < _items.Count && idx != _selectedIndex)
                {
                    _selectedIndex = idx;
                    Invalidate();
                    if (SelectedIndexChanged != null)
                        SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _draggingScrollbar = false;
            _resizingColIndex = -1;
        }

        private int HitTestColumnDivider(int mouseX, float scale, RectangleF card)
        {
            int x = (int)card.X - _scrollX;
            int tol = DesignTokens.Scale(scale, 5);
            for (int i = 0; i < _columns.Length - 1; i++)
            {
                x += GetColumnWidth(i, scale, card);
                if (Math.Abs(mouseX - x) <= tol)
                    return i;
            }
            return -1;
        }

        private int HitTestColumnHeader(int mouseX, float scale, RectangleF card)
        {
            int x = (int)card.X - _scrollX;
            for (int i = 0; i < _columns.Length; i++)
            {
                int w = GetColumnWidth(i, scale, card);
                if (mouseX >= x && mouseX < x + w)
                    return i;
                x += w;
            }
            return -1;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);
            float rad = 10f * scale;
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);

            g.Clear(Parent != null ? Parent.BackColor : pal.WorkspaceBg);

            if (!pal.IsDark)
                DesignTokens.DrawSoftCardShadow(g, card, rad);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath cardPath = DesignTokens.CreateRoundedRect(card, rad))
            {
                using (SolidBrush cb = new SolidBrush(pal.CardBg))
                {
                    g.FillPath(cb, cardPath);
                }

                GraphicsState clipState = g.Save();
                g.SetClip(cardPath);

                // Table header
                RectangleF hdrRect = new RectangleF(card.X, card.Y, card.Width, headerH);
                using (SolidBrush hb = new SolidBrush(pal.TableHeaderBg))
                {
                    g.FillRectangle(hb, hdrRect);
                }
                using (Pen hLine = new Pen(pal.Hairline, 1f))
                {
                    g.DrawLine(hLine, card.X, hdrRect.Bottom, card.Right, hdrRect.Bottom);
                }

                Font hdrFont = DesignTokens.FontCaptionBold;
                Font bodyFont = DesignTokens.FontBody;
                Font bodyBold = DesignTokens.FontBodyBold;
                Font secFont = DesignTokens.FontSecondary;
                Font monoFont = DesignTokens.FontMono;
                {
                    int colX = (int)card.X - _scrollX;
                    int cellPad = DesignTokens.Scale(scale, 10);
                    for (int c = 0; c < _columns.Length; c++)
                    {
                        int cw = GetColumnWidth(c, scale, card);
                        RectangleF cr = new RectangleF(colX + cellPad, card.Y, Math.Max(8, cw - cellPad * 2), headerH);
                        using (StringFormat sf = new StringFormat { Alignment = _columns[c].Alignment, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        {
                            Color hc = _sortColumn == c ? pal.Accent : pal.TextSecondary;
                            string title = _columns[c].Title + (_sortColumn == c ? (_sortOrder == SortOrder.Ascending ? " ▲" : " ▼") : "");
                            DesignTokens.DrawText(g, title, hdrFont, hc, cr, sf);
                        }
                        if (c < _columns.Length - 1)
                        {
                            using (Pen cp = new Pen(pal.Hairline, 1f))
                            {
                                g.DrawLine(cp, colX + cw, card.Y + 8 * scale, colX + cw, card.Y + headerH - 8 * scale);
                            }
                        }
                        colX += cw;
                    }

                    RectangleF rowsViewport = new RectangleF(card.X + 1, hdrRect.Bottom + 1, card.Width - 2, card.Height - headerH - 2);
                    g.SetClip(rowsViewport, CombineMode.Intersect);

                    if (_items.Count == 0)
                    {
                        using (StringFormat esf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            DesignTokens.DrawText(g, "没有匹配的软件条目", bodyFont, pal.TextMuted, rowsViewport, esf);
                        }
                    }
                    else
                    {
                        float clipTop = Math.Max(rowsViewport.Top, e.ClipRectangle.Top);
                        float clipBottom = Math.Min(rowsViewport.Bottom, e.ClipRectangle.Bottom);
                        int firstRow = Math.Max(0, (int)((clipTop - hdrRect.Bottom + _scrollY) / rowH) - 1);
                        int lastRow = Math.Min(_items.Count - 1, (int)((clipBottom - hdrRect.Bottom + _scrollY) / rowH) + 1);
                        int iconSize = DesignTokens.Scale(scale, 16);

                        using (Pen rdiv = new Pen(pal.Hairline, 1f))
                        using (Pen selBorder = new Pen(pal.TableRowSelectedBorder, 1f))
                        {
                            SolidBrush selBrush = DesignTokens.GetCachedBrush(pal.TableRowSelected);
                            SolidBrush hovBrush = DesignTokens.GetCachedBrush(pal.TableRowHover);

                            for (int r = firstRow; r <= lastRow; r++)
                            {
                                SoftwareItem it = _items[r];
                                float y = hdrRect.Bottom + (r * rowH - _scrollY);
                                RectangleF rowRect = new RectangleF(card.X + 5 * scale, y + 1, card.Width - 10 * scale, rowH - 2);

                                if (r == _selectedIndex)
                                {
                                    using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowRect, 6f * scale))
                                    {
                                        g.FillPath(selBrush, rp);
                                        g.DrawPath(selBorder, rp);
                                    }
                                }
                                else if (r == _hoverIndex)
                                {
                                    using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowRect, 6f * scale))
                                    {
                                        g.FillPath(hovBrush, rp);
                                    }
                                }

                                g.DrawLine(rdiv, card.X + 10 * scale, y + rowH, card.Right - 10 * scale, y + rowH);

                            int cx = (int)card.X - _scrollX;
                            for (int c = 0; c < _columns.Length; c++)
                            {
                                int cw = GetColumnWidth(c, scale, card);
                                float textLeft = cx + cellPad;
                                float textW = Math.Max(4, cw - cellPad * 2);

                                if (c == 0)
                                {
                                    float iy = y + (rowH - iconSize) / 2f;
                                    DrawRowIcon(g, it, textLeft, iy, iconSize, pal);
                                    textLeft += iconSize + DesignTokens.Scale(scale, 8);
                                    textW = Math.Max(4, cw - (textLeft - cx) - cellPad);
                                }

                                string val = GetCellText(it, c);
                                Color cc = GetCellColor(it, c, r == _selectedIndex, pal);
                                Font cf = _columns[c].IsMono ? monoFont : (c == 0 ? bodyBold : secFont);

                                RectangleF cr = new RectangleF(textLeft, y, textW, rowH);
                                StringFormat cellSf = _columns[c].Alignment == StringAlignment.Far
                                    ? DesignTokens.SfFarCenterNoWrap
                                    : (_columns[c].Alignment == StringAlignment.Center
                                        ? DesignTokens.SfCenterCenterNoWrap
                                        : DesignTokens.SfNearCenterNoWrapEllipsis);
                                DesignTokens.DrawText(g, val, cf, cc, cr, cellSf);
                                cx += cw;
                            }
                            }
                        }
                    }

                    // macOS 6px Floating Overlay Scrollbar (fades in on hover/scroll)
                    int totalH = _items.Count * rowH;
                    int viewH = Math.Max(1, (int)card.Height - headerH - 4);
                    if (totalH > viewH && _scrollbarOpacity > 0.02f)
                    {
                        float sbW = 6f * scale;
                        float trackX = card.Right - sbW - 4f * scale;
                        float trackY = hdrRect.Bottom + 4f * scale;
                        float trackH = Math.Max(16f, card.Bottom - trackY - 6f * scale);
                        float thumbH = Math.Max(26f * scale, trackH * (viewH / (float)totalH));
                        float maxScroll = Math.Max(1, totalH - viewH);
                        float thumbY = trackY + (trackH - thumbH) * (_scrollY / maxScroll);
                        int a = (int)Math.Round(pal.ScrollbarThumb.A * _scrollbarOpacity);
                        RectangleF tr = new RectangleF(trackX, thumbY, sbW, thumbH);
                        using (GraphicsPath tp = DesignTokens.CreateRoundedRect(tr, sbW / 2f))
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(a, pal.ScrollbarThumb)))
                        {
                            g.FillPath(tb, tp);
                        }
                    }
                }

                g.Restore(clipState);
            }

            // Outer 1px hairline border
            RectangleF borderRect = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f);
            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(borderRect, Math.Max(0.5f, rad - 0.5f)))
            using (Pen bpen = new Pen(pal.CardBorder, 1f))
            {
                g.DrawPath(bpen, bp);
            }
        }

        private void DrawRowIcon(Graphics g, SoftwareItem it, float x, float y, int size, ThemePalette pal)
        {
            string src = !string.IsNullOrEmpty(it.DisplayIconPath) ? it.DisplayIconPath : it.ExecutablePath;
            Bitmap bmp;
            if (!string.IsNullOrEmpty(src) && _icons.TryGetValue(src, out bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, new RectangleF(x, y, size, size));
                return;
            }
            MacIconKind kind = MacIconKind.Desktop;
            Color c = pal.TextMuted;
            if (it.IsOrphaned) { kind = MacIconKind.WarningOrphan; c = pal.Danger; }
            else if (it.Source == SoftwareSource.StoreAppx) { kind = MacIconKind.StoreBag; c = pal.Accent; }
            else if (it.Source == SoftwareSource.PortableApp) { kind = MacIconKind.PortableBox; c = pal.Accent; }
            else if (it.IsHiddenOrSystem) { kind = MacIconKind.HiddenSystem; }
            VectorIcons.Draw(g, kind, new RectangleF(x + 1, y + 1, size - 2, size - 2), c, 1.4f);
        }

        private static string GetCellText(SoftwareItem it, int col)
        {
            switch (col)
            {
                case 0: return it.Name;
                case 1: return it.GetSourceCategoryLabel();
                case 2: return string.IsNullOrEmpty(it.Publisher) ? "-" : it.Publisher;
                case 3: return string.IsNullOrEmpty(it.Version) ? "-" : it.Version;
                case 4: return it.GetFormattedSize();
                case 5: return string.IsNullOrEmpty(it.InstallDate) ? "-" : it.InstallDate;
                case 6: return !string.IsNullOrEmpty(it.InstallLocation) ? it.InstallLocation : it.PackageFullName;
                default: return "";
            }
        }

        private static Color GetCellColor(SoftwareItem it, int col, bool selected, ThemePalette pal)
        {
            if (it.IsOrphaned)
                return col <= 1 ? pal.Danger : pal.TextSecondary;
            if (col == 0)
                return it.IsHiddenOrSystem && !selected ? pal.TextSecondary : pal.TextPrimary;
            if (col == 1 && (it.Source == SoftwareSource.PortableApp || it.Source == SoftwareSource.StoreAppx))
                return pal.Accent;
            return pal.TextSecondary;
        }
    }

    internal class MacDetailView : Control
    {
        private SoftwareItem _item;
        private int _scrollY;
        private int _contentHeight;
        private float _sbOpacity;
        private DateTime _lastScroll = DateTime.MinValue;
        private readonly Timer _fadeTimer;

        public SoftwareItem Software
        {
            get { return _item; }
            set { _item = value; _scrollY = 0; Invalidate(); }
        }

        public MacDetailView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            _fadeTimer = new Timer();
            _fadeTimer.Interval = 30;
            _fadeTimer.Tick += delegate
            {
                bool active = (DateTime.UtcNow - _lastScroll).TotalMilliseconds < 900;
                float target = active ? 1f : 0f;
                if (Math.Abs(_sbOpacity - target) > 0.02f)
                {
                    _sbOpacity += (target > _sbOpacity ? 0.25f : -0.10f);
                    Invalidate();
                }
                else
                {
                    _sbOpacity = target;
                    Invalidate();
                    if (!active) _fadeTimer.Stop();
                }
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _fadeTimer != null)
                _fadeTimer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float scale = DesignTokens.GetDpiScale(this);
            _scrollY -= (e.Delta > 0 ? DesignTokens.Scale(scale, 34) : -DesignTokens.Scale(scale, 34));
            int maxScroll = Math.Max(0, _contentHeight - ClientSize.Height + 12);
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
            _lastScroll = DateTime.UtcNow;
            _fadeTimer.Start();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);
            g.Clear(pal.CardBg);

            float w = Math.Max(80, ClientSize.Width - DesignTokens.Scale(scale, 14));
            float y = -_scrollY;

            Font titleFont = DesignTokens.FontSection;
            Font bodyFont = DesignTokens.FontBody;
            Font secFont = DesignTokens.FontSecondary;
            Font capFont = DesignTokens.FontCaption;
            Font capBold = DesignTokens.FontCaptionBold;
            Font monoFont = DesignTokens.FontMono;
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                if (_item == null)
                {
                    DesignTokens.DrawText(g, "使用提示与安全须知", titleFont, pal.TextPrimary, new RectangleF(0, y, w, 24 * scale), sf);
                    y += 28 * scale;

                    string warnText = "请勿随意卸载自己不知道的软件（尤其是带“隐藏/系统”标记的系统组件、硬件驱动或运行库），以免导致系统异常。";
                    y = DrawCallout(g, warnText, pal.AccentSoftFill, pal.Accent, secFont, 0, y, w, scale);
                    y += 12 * scale;

                    y = DrawTipRow(g, "Enter", "卸载当前选中软件", capBold, secFont, 0, y, w, scale, pal);
                    y = DrawTipRow(g, "Shift+Del", "强力扫描与残留清理", capBold, secFont, 0, y, w, scale, pal);
                    y = DrawTipRow(g, "Ctrl+F", "聚焦顶部搜索框", capBold, secFont, 0, y, w, scale, pal);
                    y = DrawTipRow(g, "F5", "重新扫描全盘软件", capBold, secFont, 0, y, w, scale, pal);

                    _contentHeight = (int)(y + _scrollY + 8);
                    return;
                }

                SizeF tsz = g.MeasureString(_item.Name, titleFont, (int)w, sf);
                DesignTokens.DrawText(g, _item.Name, titleFont, pal.TextPrimary, new RectangleF(0, y, w, tsz.Height + 4), sf);
                y += tsz.Height + 6 * scale;

                string pill = _item.GetSourceCategoryLabel() + "  ·  " + _item.SourceDetail;
                Color pillFill = _item.IsOrphaned ? pal.DangerSoftFill : (_item.IsHiddenOrSystem ? pal.SubtleCardBg : pal.AccentSoftFill);
                Color pillFg = _item.IsOrphaned ? pal.Danger : (_item.IsHiddenOrSystem ? pal.TextSecondary : pal.Accent);
                SizeF psz = g.MeasureString(pill, capBold, (int)(w - 16 * scale));
                float ph = psz.Height + 8 * scale;
                RectangleF pr = new RectangleF(0, y, Math.Min(w, psz.Width + 16 * scale), ph);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath pp = DesignTokens.CreateRoundedRect(pr, 6f * scale))
                using (SolidBrush pb = new SolidBrush(pillFill))
                {
                    g.FillPath(pb, pp);
                }
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    DesignTokens.DrawText(g, pill, capBold, pillFg, pr, csf);
                }
                y += ph + 10 * scale;

                if (_item.IsOrphaned)
                {
                    y = DrawCallout(g, "异常状态：" + _item.OrphanReason, pal.DangerSoftFill, pal.Danger, capFont, 0, y, w, scale) + 8 * scale;
                }
                else if (_item.IsHiddenOrSystem)
                {
                    y = DrawCallout(g, "隐藏/系统标记：" + _item.HiddenReason, pal.SubtleCardBg, pal.StrongHairline, capFont, 0, y, w, scale) + 8 * scale;
                }

                ItemAdvisory adv = SafetyAdvisor.EvaluateSoftware(_item);
                y = DrawAdvisoryCard(g, adv, 0, y, w, scale, pal) + 10 * scale;

                y = DrawKv(g, "发布者", string.IsNullOrEmpty(_item.Publisher) ? "-" : _item.Publisher, capFont, secFont, 0, y, w, scale, pal);
                y = DrawKv(g, "版本", string.IsNullOrEmpty(_item.Version) ? "-" : _item.Version, capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "估计大小", _item.GetFormattedSize(), capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "安装日期", string.IsNullOrEmpty(_item.InstallDate) ? "-" : _item.InstallDate, capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "安装目录", string.IsNullOrEmpty(_item.InstallLocation) ? "-" : _item.InstallLocation, capFont, capFont, 0, y, w, scale, pal);
                if (!string.IsNullOrEmpty(_item.ExecutablePath))
                    y = DrawKv(g, "主程序", _item.ExecutablePath, capFont, capFont, 0, y, w, scale, pal);
                if (!string.IsNullOrEmpty(_item.RegistryKeyPath))
                    y = DrawKv(g, "注册表路径", _item.RegistryKeyPath, capFont, capFont, 0, y, w, scale, pal);
                if (!string.IsNullOrEmpty(_item.PackageFullName))
                    y = DrawKv(g, "包标识", _item.PackageFullName, capFont, capFont, 0, y, w, scale, pal);
                if (!string.IsNullOrEmpty(_item.ProductCode))
                    y = DrawKv(g, "MSI 代码", _item.ProductCode, capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "卸载命令", string.IsNullOrEmpty(_item.UninstallCommand) ? "(无原生卸载命令)" : _item.UninstallCommand, capFont, capFont, 0, y, w, scale, pal);
                if (!string.IsNullOrEmpty(_item.QuietUninstallCommand))
                    y = DrawKv(g, "静默卸载", _item.QuietUninstallCommand, capFont, capFont, 0, y, w, scale, pal);
                if (_item.ExtraSources != null && _item.ExtraSources.Count > 0)
                    y = DrawKv(g, "关联来源", string.Join("; ", _item.ExtraSources.ToArray()), capFont, capFont, 0, y, w, scale, pal);
                if (_item.ShortcutPaths != null && _item.ShortcutPaths.Count > 0)
                    y = DrawKv(g, "快捷方式", string.Join("\n", _item.ShortcutPaths.ToArray()), capFont, capFont, 0, y, w, scale, pal);

                _contentHeight = (int)(y + _scrollY + 8);

                if (_contentHeight > ClientSize.Height && _sbOpacity > 0.02f)
                {
                    float sbW = 5f * scale;
                    float trackH = Math.Max(16, ClientSize.Height - 8);
                    float thumbH = Math.Max(22f * scale, trackH * (ClientSize.Height / (float)_contentHeight));
                    float maxS = Math.Max(1, _contentHeight - ClientSize.Height + 12);
                    float thumbY = 4 + (trackH - thumbH) * (_scrollY / maxS);
                    int a = (int)Math.Round(pal.ScrollbarThumb.A * _sbOpacity);
                    RectangleF tr = new RectangleF(ClientSize.Width - sbW - 2f, thumbY, sbW, thumbH);
                    using (GraphicsPath tp = DesignTokens.CreateRoundedRect(tr, sbW / 2f))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(a, pal.ScrollbarThumb)))
                    {
                        g.FillPath(tb, tp);
                    }
                }
            }
        }

        internal static float DrawAdvisoryCard(Graphics g, ItemAdvisory adv, float x, float y, float w, float scale, ThemePalette pal)
        {
            if (adv == null)
                return y;

            Color accent;
            switch (adv.Verdict)
            {
                case SafetyVerdict.WorryFree: accent = pal.SuccessDot; break;
                case SafetyVerdict.ConfirmFirst: accent = pal.WarningAmber; break;
                default: accent = pal.Danger; break;
            }
            Color bg = Color.FromArgb(pal.IsDark ? 34 : 18, accent.R, accent.G, accent.B);
            Color border = Color.FromArgb(pal.IsDark ? 95 : 75, accent.R, accent.G, accent.B);

            Font capFont = DesignTokens.FontCaption;
            Font capBold = DesignTokens.FontCaptionBold;
            Font headFont = DesignTokens.FontSecondaryBold;

            float padX = 10f * scale;
            float padY = 8f * scale;
            float innerW = Math.Max(40f, w - padX * 2f);
            float dotSz = 8f * scale;

            string sType = "类型：" + adv.ItemType;
            string sCons = "后果：" + adv.Consequence;
            string sRec = "结论：" + adv.Recommendation;

            float hTitle = g.MeasureString(adv.VerdictTitle, headFont, (int)(innerW - dotSz - 8 * scale)).Height;
            float hType = g.MeasureString(sType, capFont, (int)innerW).Height;
            float hCons = g.MeasureString(sCons, capFont, (int)innerW).Height;
            float hRec = g.MeasureString(sRec, capBold, (int)innerW).Height;

            float cardH = padY + hTitle + 8f * scale + hType + 4f * scale + hCons + 4f * scale + hRec + padY;
            RectangleF r = new RectangleF(x, y, w, cardH);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 8f * scale))
            using (SolidBrush fb = new SolidBrush(bg))
            using (Pen pb = new Pen(border, 1f))
            {
                g.FillPath(fb, gp);
                g.DrawPath(pb, gp);
            }

            float curY = y + padY;
            using (SolidBrush db = new SolidBrush(accent))
            {
                g.FillEllipse(db, x + padX, curY + (hTitle - dotSz) / 2f, dotSz, dotSz);
            }
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                DesignTokens.DrawText(g, adv.VerdictTitle, headFont, accent,
                    new RectangleF(x + padX + dotSz + 7f * scale, curY, innerW - dotSz - 7f * scale, hTitle + 2), sf);
                curY += hTitle + 4f * scale;

                using (Pen sep = new Pen(Color.FromArgb(40, accent), 1f))
                {
                    g.DrawLine(sep, x + padX, curY, x + w - padX, curY);
                }
                curY += 4f * scale;

                DesignTokens.DrawText(g, sType, capFont, pal.TextPrimary, new RectangleF(x + padX, curY, innerW, hType + 2), sf);
                curY += hType + 4f * scale;
                DesignTokens.DrawText(g, sCons, capFont, pal.TextSecondary, new RectangleF(x + padX, curY, innerW, hCons + 2), sf);
                curY += hCons + 4f * scale;
                DesignTokens.DrawText(g, sRec, capBold, pal.TextPrimary, new RectangleF(x + padX, curY, innerW, hRec + 2), sf);
            }

            return y + cardH;
        }

        private float DrawCallout(Graphics g, string text, Color bg, Color borderAccent, Font font, float x, float y, float w, float scale)
        {
            SizeF sz = g.MeasureString(text, font, (int)(w - 20 * scale));
            float h = sz.Height + 14 * scale;
            RectangleF r = new RectangleF(x, y, w, h);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 8f * scale))
            using (SolidBrush fb = new SolidBrush(bg))
            using (Pen pb = new Pen(Color.FromArgb(65, borderAccent), 1f))
            {
                g.FillPath(fb, gp);
                g.DrawPath(pb, gp);
            }
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                DesignTokens.DrawText(g, text, font, DesignTokens.Current.TextPrimary, new RectangleF(x + 10 * scale, y + 7 * scale, w - 20 * scale, sz.Height + 2), sf);
            }
            return y + h;
        }

        private float DrawTipRow(Graphics g, string key, string desc, Font keyFont, Font descFont, float x, float y, float w, float scale, ThemePalette pal)
        {
            float kw = 72f * scale;
            RectangleF kr = new RectangleF(x, y + 2, kw, 20 * scale);
            using (GraphicsPath kp = DesignTokens.CreateRoundedRect(kr, 5f * scale))
            using (SolidBrush kb = new SolidBrush(pal.SubtleCardBg))
            using (Pen kpen = new Pen(pal.Hairline, 1f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(kb, kp);
                g.DrawPath(kpen, kp);
            }
            using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(g, key, keyFont, pal.TextSecondary, kr, csf);
            }
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(g, desc, descFont, pal.TextSecondary, new RectangleF(x + kw + 10 * scale, y, w - kw - 10 * scale, 24 * scale), lsf);
            }
            return y + 28 * scale;
        }

        private float DrawKv(Graphics g, string key, string val, Font keyFont, Font valFont, float x, float y, float w, float scale, ThemePalette pal)
        {
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                SizeF ksz = g.MeasureString(key, keyFont, (int)w);
                DesignTokens.DrawText(g, key, keyFont, pal.TextMuted, new RectangleF(x, y, w, ksz.Height + 2), sf);
                y += ksz.Height + 1;

                SizeF vsz = g.MeasureString(val, valFont, (int)w);
                DesignTokens.DrawText(g, val, valFont, pal.TextPrimary, new RectangleF(x, y, w, vsz.Height + 2), sf);
                y += vsz.Height + 7 * scale;

                using (Pen div = new Pen(pal.Hairline, 1f))
                {
                    g.DrawLine(div, x, y - 3.5f * scale, x + w, y - 3.5f * scale);
                }
                return y;
            }
        }
    }

    internal class MacCaptionButtons : Control
    {
        private int _hoverIdx = -1; // 0=min, 1=max, 2=close
        private bool _showMinMax = true;

        public bool ShowMinMax
        {
            get { return _showMinMax; }
            set { _showMinMax = value; Invalidate(); }
        }

        public MacCaptionButtons()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            Cursor = Cursors.Hand;
        }

        private int GetButtonCount() { return _showMinMax ? 3 : 1; }

        private RectangleF GetBtnRect(int idx, float scale)
        {
            int count = GetButtonCount();
            float bw = (ClientSize.Width - 4 * scale) / (float)count;
            float bh = Math.Min(ClientSize.Height - 8 * scale, 28f * scale);
            float by = (ClientSize.Height - bh) / 2f;
            return new RectangleF(idx * bw, by, bw - 2 * scale, bh);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float scale = DesignTokens.GetDpiScale(this);
            int next = -1;
            int count = GetButtonCount();
            for (int i = 0; i < count; i++)
            {
                if (GetBtnRect(i, scale).Contains(e.Location))
                {
                    next = i;
                    break;
                }
            }
            if (next != _hoverIdx)
            {
                _hoverIdx = next;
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
            Form f = FindForm();
            if (f == null) return;
            float scale = DesignTokens.GetDpiScale(this);
            int count = GetButtonCount();
            for (int i = 0; i < count; i++)
            {
                if (GetBtnRect(i, scale).Contains(e.Location))
                {
                    if (!_showMinMax)
                    {
                        f.Close();
                    }
                    else if (i == 0)
                    {
                        f.WindowState = FormWindowState.Minimized;
                    }
                    else if (i == 1)
                    {
                        f.WindowState = f.WindowState == FormWindowState.Maximized
                            ? FormWindowState.Normal
                            : FormWindowState.Maximized;
                        Invalidate();
                    }
                    else if (i == 2)
                    {
                        f.Close();
                    }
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
            g.Clear(Parent != null ? Parent.BackColor : pal.TitlebarBg);

            Form f = FindForm();
            bool isMax = f != null && f.WindowState == FormWindowState.Maximized;
            int count = GetButtonCount();
            float iconSz = 11f * scale;

            for (int i = 0; i < count; i++)
            {
                RectangleF r = GetBtnRect(i, scale);
                bool hov = i == _hoverIdx;
                bool isClose = (!_showMinMax && i == 0) || (_showMinMax && i == 2);

                if (hov)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Color bg = isClose ? pal.Danger : pal.BtnGhostHover;
                    using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 6f * scale))
                    using (SolidBrush sb = new SolidBrush(bg))
                    {
                        g.FillPath(sb, gp);
                    }
                }

                MacIconKind kind = isClose
                    ? MacIconKind.WinClose
                    : (i == 0 ? MacIconKind.WinMinimize : (isMax ? MacIconKind.WinRestore : MacIconKind.WinMaximize));
                Color ic = (hov && isClose) ? Color.White : (hov ? pal.TextPrimary : pal.TextSecondary);
                RectangleF ir = new RectangleF(r.X + (r.Width - iconSz) / 2f, r.Y + (r.Height - iconSz) / 2f, iconSz, iconSz);
                VectorIcons.Draw(g, kind, ir, ic, 1.35f * scale);
            }
        }
    }

    internal class MacStatusBar : Control
    {
        private string _statusText = "就绪";
        private string _statsText = "";
        private bool _isBusy;
        private float _animPhase;
        private readonly Timer _animTimer;

        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value ?? ""; Invalidate(); }
        }

        public string StatsText
        {
            get { return _statsText; }
            set { _statsText = value ?? ""; Invalidate(); }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            set { _isBusy = value; _animTimer.Enabled = value; Invalidate(); }
        }

        public MacStatusBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            _animTimer = new Timer();
            _animTimer.Interval = 30;
            _animTimer.Tick += delegate
            {
                _animPhase += 0.045f;
                if (_animPhase > 1.3f) _animPhase = -0.3f;
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
                _animTimer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(this);

            g.Clear(pal.TitlebarBg);
            using (Pen topLine = new Pen(pal.Hairline, 1f))
            {
                g.DrawLine(topLine, 0, 0, ClientSize.Width, 0);
            }

            float padX = 14f * scale;
            float rightCursor = ClientSize.Width - padX;

            Font capFont = DesignTokens.FontCaption;
            Font monoFont = DesignTokens.FontMono;
            {
                if (!string.IsNullOrEmpty(_statsText))
                {
                    SizeF ssz = g.MeasureString(_statsText, monoFont);
                    RectangleF sr = new RectangleF(rightCursor - ssz.Width - 6, 0, ssz.Width + 6, ClientSize.Height);
                    using (StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                    {
                        DesignTokens.DrawText(g, _statsText, monoFont, pal.TextSecondary, sr, rsf);
                    }
                    rightCursor = sr.Left - 14f * scale;
                }

                if (_isBusy)
                {
                    float pw = 96f * scale;
                    float ph = 4f * scale;
                    float px = rightCursor - pw;
                    float py = (ClientSize.Height - ph) / 2f;
                    RectangleF track = new RectangleF(px, py, pw, ph);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath tp = DesignTokens.CreateRoundedRect(track, ph / 2f))
                    using (SolidBrush tb = new SolidBrush(pal.Hairline))
                    {
                        g.FillPath(tb, tp);
                        GraphicsState st = g.Save();
                        g.SetClip(tp);
                        RectangleF seg = new RectangleF(px + _animPhase * pw, py, pw * 0.36f, ph);
                        using (GraphicsPath sp = DesignTokens.CreateRoundedRect(seg, ph / 2f))
                        using (SolidBrush sb = new SolidBrush(pal.Accent))
                        {
                            g.FillPath(sb, sp);
                        }
                        g.Restore(st);
                    }
                    rightCursor = px - 12f * scale;
                }

                RectangleF lr = new RectangleF(padX, 0, Math.Max(40, rightCursor - padX), ClientSize.Height);
                using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    DesignTokens.DrawText(g, _statusText, capFont, pal.TextSecondary, lr, lsf);
                }
            }
        }
    }
}
