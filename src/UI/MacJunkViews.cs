using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OmniUninstaller
{
    internal class MacJunkListView : Control
    {
        private class ColumnDef
        {
            public string Title;
            public int BaseWidth;
            public StringAlignment Alignment;
            public bool IsMono;
        }

        private readonly ColumnDef[] _columns;
        private readonly List<JunkItem> _items = new List<JunkItem>();

        private int _sortColumn = 3; // Default sorted by SizeBytes descending
        private SortOrder _sortOrder = SortOrder.Descending;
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

        private float _scrollbarOpacity = 0f;
        private bool _scrollbarHovered;
        private DateTime _lastScrollTime = DateTime.MinValue;
        private readonly Timer _scrollFadeTimer;

        public event EventHandler SelectedIndexChanged;
        public event EventHandler ItemCheckedChanged;

        public int ItemCount
        {
            get { return _items.Count; }
        }

        public JunkItem SelectedJunk
        {
            get
            {
                if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
                    return _items[_selectedIndex];
                return null;
            }
        }

        public MacJunkListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();

            _columns = new ColumnDef[]
            {
                new ColumnDef { Title = "清理项目", BaseWidth = 224, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "垃圾分类", BaseWidth = 108, Alignment = StringAlignment.Near, IsMono = false },
                new ColumnDef { Title = "清理建议", BaseWidth = 84, Alignment = StringAlignment.Center, IsMono = false },
                new ColumnDef { Title = "占用空间", BaseWidth = 88, Alignment = StringAlignment.Far, IsMono = true },
                new ColumnDef { Title = "文件数", BaseWidth = 62, Alignment = StringAlignment.Center, IsMono = true },
                new ColumnDef { Title = "位置路径与说明", BaseWidth = 164, Alignment = StringAlignment.Near, IsMono = false }
            };

            _scrollFadeTimer = new Timer();
            _scrollFadeTimer.Interval = 30;
            _scrollFadeTimer.Tick += OnScrollFadeTick;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _scrollFadeTimer != null)
                _scrollFadeTimer.Dispose();
            base.Dispose(disposing);
        }

        private void WakeScrollbar()
        {
            _lastScrollTime = DateTime.UtcNow;
            if (_scrollbarOpacity < 1f || !_scrollFadeTimer.Enabled)
                _scrollFadeTimer.Start();
        }

        private void OnScrollFadeTick(object sender, EventArgs e)
        {
            bool keepVisible = _draggingScrollbar || _scrollbarHovered ||
                (DateTime.UtcNow - _lastScrollTime).TotalMilliseconds < 900;
            float target = keepVisible ? 1f : 0f;
            float step = keepVisible ? 0.25f : 0.10f;

            if (Math.Abs(_scrollbarOpacity - target) > 0.02f)
            {
                _scrollbarOpacity = _scrollbarOpacity < target
                    ? Math.Min(1f, _scrollbarOpacity + step)
                    : Math.Max(0f, _scrollbarOpacity - step);
                Invalidate();
            }
            else
            {
                _scrollbarOpacity = target;
                Invalidate();
                if (!keepVisible && _scrollbarOpacity <= 0.01f)
                    _scrollFadeTimer.Stop();
            }
        }

        public void SetItems(List<JunkItem> items)
        {
            string prevId = SelectedJunk != null ? SelectedJunk.Id : null;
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
            if (_selectedIndex < 0 && _items.Count > 0)
                _selectedIndex = 0;

            ClampScroll();
            Invalidate();
            if (SelectedIndexChanged != null)
                SelectedIndexChanged(this, EventArgs.Empty);
        }

        public void ToggleSelectedChecked()
        {
            if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
            {
                _items[_selectedIndex].Checked = !_items[_selectedIndex].Checked;
                InvalidateRow(_selectedIndex);
                if (ItemCheckedChanged != null)
                    ItemCheckedChanged(this, EventArgs.Empty);
            }
        }

        private int GetRowHeight(float scale) { return DesignTokens.Scale(scale, 36); }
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
            _items.Sort(delegate(JunkItem a, JunkItem b)
            {
                int cmp = 0;
                switch (_sortColumn)
                {
                    case 0: cmp = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); break;
                    case 1: cmp = a.Category.CompareTo(b.Category); break;
                    case 2: cmp = a.Risk.CompareTo(b.Risk); break;
                    case 3: cmp = a.SizeBytes.CompareTo(b.SizeBytes); break;
                    case 4: cmp = a.FileCount.CompareTo(b.FileCount); break;
                    case 5: cmp = string.Compare(a.Path, b.Path, StringComparison.CurrentCultureIgnoreCase); break;
                }
                if (_sortOrder == SortOrder.Descending)
                    cmp = -cmp;
                if (cmp == 0)
                    cmp = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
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

        private void InvalidateRow(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            float scale = DesignTokens.GetDpiScale(this);
            RectangleF card = GetCardRect(scale);
            int headerH = GetHeaderHeight(scale);
            int rowH = GetRowHeight(scale);
            int y = (int)card.Y + headerH + (index * rowH - _scrollY);
            if (y + rowH < card.Y + headerH || y > card.Bottom) return;
            Invalidate(new Rectangle((int)card.X, y - 1, (int)card.Width, rowH + 3));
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
                keyData == Keys.Home || keyData == Keys.End || keyData == Keys.Space)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Count == 0) return;

            if (e.KeyCode == Keys.Space)
            {
                ToggleSelectedChecked();
                e.Handled = true;
                return;
            }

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
                EnsureIndexVisible(next);
                Invalidate();
                if (SelectedIndexChanged != null)
                    SelectedIndexChanged(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float scale = DesignTokens.GetDpiScale(this);
            int step = DesignTokens.Scale(scale, 36) * 2;
            if (ModifierKeys == Keys.Shift)
                _scrollX -= (e.Delta > 0 ? step : -step);
            else
                _scrollY -= (e.Delta > 0 ? step : -step);
            ClampScroll();
            WakeScrollbar();
            Invalidate();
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
                int dx = (int)Math.Round((e.X - _resizeStartX) / scale);
                _columns[_resizingColIndex].BaseWidth = Math.Max(52, _resizeStartWidth + dx);
                ClampScroll();
                Invalidate();
                return;
            }

            if (_draggingScrollbar)
            {
                int totalH = _items.Count * rowH;
                int viewH = Math.Max(1, (int)card.Height - headerH - 4);
                int maxScroll = Math.Max(1, totalH - viewH);
                int thumbH = Math.Max(26, (int)(viewH * (viewH / (float)Math.Max(1, totalH))));
                int trackH = Math.Max(1, viewH - thumbH);
                int dy = e.Y - _dragStartMouseY;
                _scrollY = _dragStartScrollY + (int)(dy * (maxScroll / (float)trackH));
                ClampScroll();
                Invalidate();
                return;
            }

            bool onSb = e.X >= card.Right - DesignTokens.Scale(scale, 14) && e.Y > card.Y + headerH;
            if (onSb != _scrollbarHovered)
            {
                _scrollbarHovered = onSb;
                if (onSb) WakeScrollbar();
            }

            if (e.Y >= card.Y && e.Y <= card.Y + headerH)
            {
                int div = HitTestColumnDivider(e.X, scale, card);
                Cursor = div >= 0 ? Cursors.VSplit : Cursors.Hand;
                if (_hoverIndex != -1)
                {
                    int oldHover = _hoverIndex;
                    _hoverIndex = -1;
                    InvalidateRow(oldHover);
                }
                return;
            }

            Cursor = Cursors.Default;
            if (e.X >= card.X && e.X < card.Right && e.Y > card.Y + headerH && e.Y < card.Bottom)
            {
                int idx = ((e.Y - (int)card.Y - headerH) + _scrollY) / rowH;
                if (idx < 0 || idx >= _items.Count) idx = -1;
                if (idx != _hoverIndex)
                {
                    int oldHover = _hoverIndex;
                    _hoverIndex = idx;
                    InvalidateRow(oldHover);
                    InvalidateRow(_hoverIndex);
                }
            }
            else if (_hoverIndex != -1)
            {
                int oldHover = _hoverIndex;
                _hoverIndex = -1;
                InvalidateRow(oldHover);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _scrollbarHovered = false;
            if (_hoverIndex != -1)
            {
                int oldHover = _hoverIndex;
                _hoverIndex = -1;
                InvalidateRow(oldHover);
            }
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
                if (e.Y >= card.Y && e.Y <= card.Y + headerH)
                {
                    int div = HitTestColumnDivider(e.X, scale, card);
                    if (div >= 0)
                    {
                        _resizingColIndex = div;
                        _resizeStartX = e.X;
                        _resizeStartWidth = _columns[div].BaseWidth;
                        return;
                    }

                    int col = HitTestColumnHeader(e.X, scale, card);
                    if (col >= 0)
                    {
                        if (_sortColumn == col)
                            _sortOrder = _sortOrder == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
                        else
                        {
                            _sortColumn = col;
                            _sortOrder = col == 3 ? SortOrder.Descending : SortOrder.Ascending;
                        }
                        JunkItem prev = SelectedJunk;
                        SortInternal();
                        if (prev != null)
                        {
                            for (int i = 0; i < _items.Count; i++)
                            {
                                if (string.Equals(_items[i].Id, prev.Id, StringComparison.Ordinal))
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
                if (idx >= 0 && idx < _items.Count)
                {
                    bool selectionChanged = idx != _selectedIndex;
                    _selectedIndex = idx;

                    // Left checkbox zone click toggles Checked directly
                    int cbRight = (int)card.X - _scrollX + DesignTokens.Scale(scale, 34);
                    if (e.Button == MouseButtons.Left && e.X <= cbRight)
                    {
                        _items[idx].Checked = !_items[idx].Checked;
                        InvalidateRow(idx);
                        if (ItemCheckedChanged != null)
                            ItemCheckedChanged(this, EventArgs.Empty);
                    }

                    if (selectionChanged)
                    {
                        Invalidate();
                        if (SelectedIndexChanged != null)
                            SelectedIndexChanged(this, EventArgs.Empty);
                    }
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left)
            {
                float scale = DesignTokens.GetDpiScale(this);
                RectangleF card = GetCardRect(scale);
                int headerH = GetHeaderHeight(scale);
                if (e.Y > card.Y + headerH && _selectedIndex >= 0 && _selectedIndex < _items.Count)
                {
                    int cbRight = (int)card.X - _scrollX + DesignTokens.Scale(scale, 34);
                    if (e.X > cbRight)
                        ToggleSelectedChecked();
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
                Font capBold = DesignTokens.FontCaptionBold;
                Font monoFont = DesignTokens.FontMono;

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
                        DesignTokens.DrawText(g, "当前分类下未扫描到垃圾或无用文件", bodyFont, pal.TextMuted, rowsViewport, esf);
                    }
                }
                else
                {
                    float clipTop = Math.Max(rowsViewport.Top, e.ClipRectangle.Top);
                    float clipBottom = Math.Min(rowsViewport.Bottom, e.ClipRectangle.Bottom);
                    int firstRow = Math.Max(0, (int)((clipTop - hdrRect.Bottom + _scrollY) / rowH) - 1);
                    int lastRow = Math.Min(_items.Count - 1, (int)((clipBottom - hdrRect.Bottom + _scrollY) / rowH) + 1);
                    float cbSize = 15f * scale;
                    float iconSz = 14f * scale;

                    for (int r = firstRow; r <= lastRow; r++)
                    {
                        JunkItem it = _items[r];
                        float y = hdrRect.Bottom + (r * rowH - _scrollY);
                        RectangleF rowRect = new RectangleF(card.X + 5 * scale, y + 1, card.Width - 10 * scale, rowH - 2);

                        if (r == _selectedIndex)
                        {
                            using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowRect, 6f * scale))
                            using (SolidBrush sb = new SolidBrush(pal.TableRowSelected))
                            using (Pen sp = new Pen(pal.TableRowSelectedBorder, 1f))
                            {
                                g.FillPath(sb, rp);
                                g.DrawPath(sp, rp);
                            }
                        }
                        else if (r == _hoverIndex)
                        {
                            using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowRect, 6f * scale))
                            using (SolidBrush hb2 = new SolidBrush(pal.TableRowHover))
                            {
                                g.FillPath(hb2, rp);
                            }
                        }

                        using (Pen rdiv = new Pen(pal.Hairline, 1f))
                        {
                            g.DrawLine(rdiv, card.X + 10 * scale, y + rowH, card.Right - 10 * scale, y + rowH);
                        }

                        int cx = (int)card.X - _scrollX;
                        for (int c = 0; c < _columns.Length; c++)
                        {
                            int cw = GetColumnWidth(c, scale, card);
                            float textLeft = cx + cellPad;
                            float textW = Math.Max(4, cw - cellPad * 2);

                            if (c == 0)
                            {
                                float cbx = textLeft;
                                float cby = y + (rowH - cbSize) / 2f;
                                RectangleF cbRect = new RectangleF(cbx, cby, cbSize, cbSize);
                                using (GraphicsPath cbp = DesignTokens.CreateRoundedRect(cbRect, 4f * scale))
                                {
                                    if (it.Checked)
                                    {
                                        using (SolidBrush cbb = new SolidBrush(pal.Accent))
                                            g.FillPath(cbb, cbp);
                                        RectangleF ckRect = new RectangleF(cbx + 2.5f * scale, cby + 2.5f * scale, cbSize - 5f * scale, cbSize - 5f * scale);
                                        VectorIcons.Draw(g, MacIconKind.Check, ckRect, Color.White, 1.7f * scale);
                                    }
                                    else
                                    {
                                        using (Pen cbpen = new Pen(pal.StrongHairline, 1.2f))
                                            g.DrawPath(cbpen, cbp);
                                    }
                                }

                                float ix = cbRect.Right + 8f * scale;
                                float iy = y + (rowH - iconSz) / 2f;
                                VectorIcons.Draw(g, GetJunkIcon(it), new RectangleF(ix, iy, iconSz, iconSz), GetRiskAccent(it.Risk, pal), 1.4f * scale);

                                textLeft = ix + iconSz + 7f * scale;
                                textW = Math.Max(4, cw - (textLeft - cx) - cellPad);
                            }
                            else if (c == 2)
                            {
                                // Draw clean risk pill badge
                                Color riskColor = GetRiskAccent(it.Risk, pal);
                                Color riskBg = GetRiskSoftFill(it.Risk, pal);
                                string riskText = it.GetRiskLabel();
                                float pw = Math.Min(cw - 12 * scale, 64f * scale);
                                float ph = 20f * scale;
                                RectangleF pr = new RectangleF(cx + (cw - pw) / 2f, y + (rowH - ph) / 2f, pw, ph);
                                using (GraphicsPath pp = DesignTokens.CreateRoundedRect(pr, 5f * scale))
                                using (SolidBrush pb = new SolidBrush(riskBg))
                                {
                                    g.FillPath(pb, pp);
                                }
                                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                {
                                    DesignTokens.DrawText(g, riskText, capBold, riskColor, pr, csf);
                                }
                                cx += cw;
                                continue;
                            }

                            string val = GetCellText(it, c);
                            Color cc = GetCellColor(it, c, pal);
                            Font cf = _columns[c].IsMono ? monoFont : (c == 0 ? bodyBold : secFont);

                            RectangleF cr = new RectangleF(textLeft, y, textW, rowH);
                            using (StringFormat sf = new StringFormat { Alignment = _columns[c].Alignment, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                            {
                                DesignTokens.DrawText(g, val, cf, cc, cr, sf);
                            }
                            cx += cw;
                        }
                    }
                }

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

                g.Restore(clipState);
            }

            RectangleF borderRect = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f);
            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(borderRect, Math.Max(0.5f, rad - 0.5f)))
            using (Pen bpen = new Pen(pal.CardBorder, 1f))
            {
                g.DrawPath(bpen, bp);
            }
        }

        private static MacIconKind GetJunkIcon(JunkItem it)
        {
            if (it.IsRecycleBin) return MacIconKind.JunkAll;
            switch (it.Category)
            {
                case JunkCategory.WindowsCache: return MacIconKind.JunkCache;
                case JunkCategory.AppAndBrowserCache: return MacIconKind.JunkBrowser;
                case JunkCategory.UselessFolders: return MacIconKind.JunkFolder;
                case JunkCategory.LargeJunkStorage: return MacIconKind.JunkStorage;
                default: return MacIconKind.JunkAll;
            }
        }

        internal static Color GetRiskAccent(JunkRiskLevel risk, ThemePalette pal)
        {
            switch (risk)
            {
                case JunkRiskLevel.Safe: return pal.SuccessDot;
                case JunkRiskLevel.Review: return pal.WarningAmber;
                case JunkRiskLevel.Caution: return pal.Danger;
                default: return pal.Accent;
            }
        }

        internal static Color GetRiskSoftFill(JunkRiskLevel risk, ThemePalette pal)
        {
            Color c = GetRiskAccent(risk, pal);
            return Color.FromArgb(pal.IsDark ? 42 : 24, c.R, c.G, c.B);
        }

        private static string GetCellText(JunkItem it, int col)
        {
            switch (col)
            {
                case 0: return it.Name;
                case 1: return it.GetCategoryLabel();
                case 2: return it.GetRiskLabel();
                case 3: return it.GetFormattedSize();
                case 4: return it.IsRecycleBin ? it.FileCount.ToString() : (it.FileCount == 0 && it.IsDirectory ? "0" : it.FileCount.ToString());
                case 5: return it.IsRecycleBin ? it.Description : (it.Path + (!string.IsNullOrEmpty(it.FilePattern) ? " (" + it.FilePattern + ")" : ""));
                default: return "";
            }
        }

        private static Color GetCellColor(JunkItem it, int col, ThemePalette pal)
        {
            if (col == 0) return pal.TextPrimary;
            if (col == 3) return it.SizeBytes >= 100L * 1024 * 1024 ? pal.Danger : pal.TextPrimary;
            return pal.TextSecondary;
        }
    }

    internal class MacJunkDetailView : Control
    {
        private JunkItem _item;
        private int _scrollY;
        private int _contentHeight;
        private float _sbOpacity;
        private DateTime _lastScroll = DateTime.MinValue;
        private readonly Timer _fadeTimer;

        public JunkItem JunkItem
        {
            get { return _item; }
            set { _item = value; _scrollY = 0; Invalidate(); }
        }

        public MacJunkDetailView()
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
            Font secFont = DesignTokens.FontSecondary;
            Font capFont = DesignTokens.FontCaption;
            Font capBold = DesignTokens.FontCaptionBold;
            Font monoFont = DesignTokens.FontMono;

            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
            {
                if (_item == null)
                {
                    DesignTokens.DrawText(g, "垃圾与存储清理说明", titleFont, pal.TextPrimary, new RectangleF(0, y, w, 24 * scale), sf);
                    y += 28 * scale;

                    string guide = "rubbish T 会扫描系统缓存、应用与浏览器缓存、疑似孤儿空目录及大体积垃圾，并清楚标注每项风险等级与删除影响。\n\n“安全可删”项默认勾选；“建议核对”与“谨慎处理”项默认不勾选，请查看详情确认后再清理。";
                    y = DrawCallout(g, guide, pal.AccentSoftFill, pal.Accent, secFont, 0, y, w, scale) + 12 * scale;
                    y = DrawKv(g, "快捷键提示", "Space 勾选/取消 · Del 一键清理已选 · F5 重新扫描垃圾", capBold, capFont, 0, y, w, scale, pal);
                    _contentHeight = (int)(y + _scrollY + 8);
                    return;
                }

                SizeF tsz = g.MeasureString(_item.Name, titleFont, (int)w, sf);
                DesignTokens.DrawText(g, _item.Name, titleFont, pal.TextPrimary, new RectangleF(0, y, w, tsz.Height + 4), sf);
                y += tsz.Height + 6 * scale;

                string pill = _item.GetCategoryLabel() + "  ·  " + _item.GetRiskLabel();
                Color pillFg = MacJunkListView.GetRiskAccent(_item.Risk, pal);
                Color pillBg = MacJunkListView.GetRiskSoftFill(_item.Risk, pal);
                SizeF psz = g.MeasureString(pill, capBold, (int)(w - 16 * scale));
                float ph = psz.Height + 8 * scale;
                RectangleF pr = new RectangleF(0, y, Math.Min(w, psz.Width + 16 * scale), ph);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath pp = DesignTokens.CreateRoundedRect(pr, 6f * scale))
                using (SolidBrush pb = new SolidBrush(pillBg))
                {
                    g.FillPath(pb, pp);
                }
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    DesignTokens.DrawText(g, pill, capBold, pillFg, pr, csf);
                }
                y += ph + 10 * scale;

                // Clear structured type + consequence + worry-free verdict card
                ItemAdvisory adv = SafetyAdvisor.EvaluateJunk(_item);
                y = MacDetailView.DrawAdvisoryCard(g, adv, 0, y, w, scale, pal) + 10 * scale;

                if (_item.RequiresAdmin)
                {
                    y = DrawCallout(g, "系统权限提示：此位置属于受保护系统区域，清理时将自动申请管理员权限。", pal.AccentSoftFill, pal.Accent, capFont, 0, y, w, scale) + 10 * scale;
                }

                y = DrawKv(g, "预计释放空间", _item.GetFormattedSize(), capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "包含文件数量", _item.FileCount + " 个", capFont, monoFont, 0, y, w, scale, pal);
                y = DrawKv(g, "最近修改日期", string.IsNullOrEmpty(_item.LastModified) ? "-" : _item.LastModified, capFont, monoFont, 0, y, w, scale, pal);
                string dispPath = _item.IsRecycleBin
                    ? "系统全盘回收站 (SHEmptyRecycleBin)"
                    : (_item.Path + (!string.IsNullOrEmpty(_item.FilePattern) ? "\\" + _item.FilePattern : ""));
                if (_item.AdditionalPaths != null && _item.AdditionalPaths.Count > 0)
                    dispPath += string.Format("\n（及同软件关联缓存子目录共 {0} 处）", _item.AdditionalPaths.Count + 1);
                y = DrawKv(g, "存储位置", dispPath, capFont, capFont, 0, y, w, scale, pal);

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
}
