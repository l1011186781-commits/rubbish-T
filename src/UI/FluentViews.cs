using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace OmniUninstaller
{
    internal class FluentHeroCard : Control
    {
        private string _eyebrow = "可释放总空间";
        private string _totalSizeText = "0 B";
        private string _fileCountText = "0 项";
        private string _elapsedText = "-";
        private string _safeSizeText = "0 B";
        private string _statusSubText = "正在扫描系统缓存、浏览器缓存与大体积无用文件...";
        private float _ringRatio = 0.0f;
        private bool _isBusy = false;
        private float _sweepAngle = -90f;
        private readonly Timer _animTimer;

        private readonly MacButton _btnRescan;
        private readonly MacButton _btnQuickClean;

        public event EventHandler RescanClicked;
        public event EventHandler QuickCleanClicked;

        public bool IsBusy
        {
            get { return _isBusy; }
            set
            {
                _isBusy = value;
                _btnRescan.IsLoading = value;
                _btnRescan.Enabled = !value;
                _animTimer.Enabled = value;
                Invalidate();
            }
        }

        public bool QuickCleanEnabled
        {
            get { return _btnQuickClean.Enabled; }
            set { _btnQuickClean.Enabled = value; }
        }

        public FluentHeroCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            _animTimer = new Timer();
            _animTimer.Interval = 24;
            _animTimer.Tick += delegate
            {
                _sweepAngle = (_sweepAngle + 7.5f) % 360f;
                Invalidate();
            };

            _btnRescan = new MacButton();
            _btnRescan.Text = "重新扫描";
            _btnRescan.Variant = MacButtonVariant.Secondary;
            _btnRescan.IconKind = MacIconKind.Refresh;
            _btnRescan.CornerRadius = 8;
            _btnRescan.Font = DesignTokens.CreateSecondaryFont(true);
            _btnRescan.Click += delegate
            {
                if (RescanClicked != null)
                    RescanClicked(this, EventArgs.Empty);
            };
            Controls.Add(_btnRescan);

            _btnQuickClean = new MacButton();
            _btnQuickClean.Text = "一键安全清理 (0 B)";
            _btnQuickClean.Variant = MacButtonVariant.Primary;
            _btnQuickClean.IconKind = MacIconKind.SparkClean;
            _btnQuickClean.CornerRadius = 8;
            _btnQuickClean.Font = DesignTokens.CreateBodyFont(true);
            _btnQuickClean.Click += delegate
            {
                if (QuickCleanClicked != null)
                    QuickCleanClicked(this, EventArgs.Empty);
            };
            Controls.Add(_btnQuickClean);

            ApplyTheme();
            LayoutButtons();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
                _animTimer.Dispose();
            base.Dispose(disposing);
        }

        public void ApplyTheme()
        {
            ThemePalette pal = DesignTokens.Current;
            _btnRescan.CustomSurfaceColor = pal.CardBg;
            _btnQuickClean.CustomSurfaceColor = pal.CardBg;
            Invalidate();
        }

        public void UpdateMetrics(
            string eyebrow,
            long totalBytes,
            long totalFilesCount,
            long elapsedMs,
            long safeBytes,
            string quickCleanLabelPrefix,
            string statusText)
        {
            _eyebrow = string.IsNullOrEmpty(eyebrow) ? "可释放总空间" : eyebrow;
            _totalSizeText = JunkItem.FormatBytes(totalBytes);
            _fileCountText = string.Format("{0:N0} 项", totalFilesCount);
            _elapsedText = elapsedMs <= 0 ? "-" : (elapsedMs < 1000 ? (elapsedMs + " ms") : string.Format("{0:F1}s", elapsedMs / 1000.0));
            _safeSizeText = JunkItem.FormatBytes(safeBytes);
            _ringRatio = totalBytes > 0 ? Math.Max(0.08f, Math.Min(1f, (float)(safeBytes / (double)totalBytes))) : 0f;
            _statusSubText = statusText ?? "";

            _btnQuickClean.Text = string.Format("{0} ({1})",
                string.IsNullOrEmpty(quickCleanLabelPrefix) ? "一键安全清理" : quickCleanLabelPrefix,
                _safeSizeText);
            _btnQuickClean.Enabled = !_isBusy && safeBytes > 0;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutButtons();
        }

        private void LayoutButtons()
        {
            float scale = DesignTokens.GetDpiScale(this);
            int padRight = DesignTokens.Scale(scale, 22);
            int btnH = DesignTokens.Scale(scale, 38);
            int y = (ClientSize.Height - btnH) / 2;
            int quickW = DesignTokens.Scale(scale, 214);
            int rescanW = DesignTokens.Scale(scale, 110);
            int gap = DesignTokens.Scale(scale, 10);

            _btnQuickClean.SetBounds(Math.Max(10, ClientSize.Width - padRight - quickW), y, quickW, btnH);
            _btnRescan.SetBounds(Math.Max(10, _btnQuickClean.Left - gap - rescanW), y, rescanW, btnH);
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

            RectangleF card = new RectangleF(1f, 1f, Math.Max(10, ClientSize.Width - 2f), Math.Max(10, ClientSize.Height - 2f));
            DesignTokens.DrawGlassCard(g, card, 12f * scale, pal, false);

            if (pal.IsDark)
            {
                GraphicsState st = g.Save();
                using (GraphicsPath clip = DesignTokens.CreateRoundedRect(card, 12f * scale))
                {
                    g.SetClip(clip);
                    RectangleF glowRect = new RectangleF(-30f * scale, -30f * scale, 220f * scale, 180f * scale);
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(glowRect);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            pgb.CenterColor = Color.FromArgb(26, pal.Accent);
                            pgb.SurroundColors = new Color[] { Color.FromArgb(0, pal.Accent) };
                            g.FillEllipse(pgb, glowRect);
                        }
                    }
                }
                g.Restore(st);
            }

            float gaugeSz = 82f * scale;
            float gx = card.X + 22f * scale;
            float gy = card.Y + (card.Height - gaugeSz) / 2f;
            RectangleF gaugeRect = new RectangleF(gx, gy, gaugeSz, gaugeSz);
            float strokeW = 7f * scale;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen glowPen = new Pen(Color.FromArgb(36, pal.Accent), strokeW + 6f * scale))
            using (Pen trackPen = new Pen(pal.IsDark ? Color.FromArgb(38, 46, 58) : pal.SegmentedTrackBg, strokeW))
            using (Pen arcPen = new Pen(_isBusy ? pal.Accent : DesignTokens.LerpColor(pal.Accent, pal.SuccessDot, 0.25f), strokeW))
            {
                arcPen.StartCap = LineCap.Round;
                arcPen.EndCap = LineCap.Round;
                glowPen.StartCap = LineCap.Round;
                glowPen.EndCap = LineCap.Round;

                g.DrawEllipse(trackPen, gaugeRect);
                float startA = _isBusy ? _sweepAngle : -90f;
                float sweepA = _isBusy ? 110f : Math.Max(18f, 360f * (_ringRatio > 0 ? _ringRatio : 0.01f));
                if (_isBusy || _ringRatio > 0f)
                {
                    g.DrawArc(glowPen, gaugeRect, startA, sweepA);
                    g.DrawArc(arcPen, gaugeRect, startA, sweepA);
                }
            }

            using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                string centerPct = _isBusy ? "..." : string.Format("{0:F0}%", _ringRatio * 100f);
                RectangleF cr1 = new RectangleF(gaugeRect.X, gaugeRect.Y + 18f * scale, gaugeRect.Width, 24f * scale);
                RectangleF cr2 = new RectangleF(gaugeRect.X, gaugeRect.Y + 42f * scale, gaugeRect.Width, 16f * scale);
                DesignTokens.DrawText(g, centerPct, DesignTokens.FontMonoBold, pal.TextPrimary, cr1, csf);
                DesignTokens.DrawText(g, _isBusy ? "扫描中" : "安全占比", DesignTokens.FontCaption, pal.TextMuted, cr2, csf);
            }

            float textLeft = gaugeRect.Right + 22f * scale;
            float textRight = Math.Max(textLeft + 100f, _btnRescan.Left - 16f * scale);
            float availW = textRight - textLeft;

            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                float topY = card.Y + 11f * scale;
                DesignTokens.DrawText(g, _eyebrow, DesignTokens.FontCaptionBold, pal.TextSecondary,
                    new RectangleF(textLeft, topY, availW, 18f * scale), lsf);

                RectangleF bigRect = new RectangleF(textLeft, topY + 18f * scale, availW, 38f * scale);
                DesignTokens.DrawText(g, _totalSizeText, DesignTokens.FontHeroMetric, pal.Accent, bigRect, lsf);

                float subY = topY + 58f * scale;
                float cx = textLeft;
                cx = DrawMetricPill(g, "扫描文件数", _fileCountText, pal.TextPrimary, cx, subY, scale, pal);
                cx += 18f * scale;
                cx = DrawMetricPill(g, "耗时", _elapsedText, pal.TextPrimary, cx, subY, scale, pal);
                cx += 18f * scale;
                DrawMetricPill(g, "安全推荐", _safeSizeText, pal.SuccessDot, cx, subY, scale, pal);

                DesignTokens.DrawText(g, _statusSubText, DesignTokens.FontCaption, pal.TextMuted,
                    new RectangleF(textLeft, topY + 82f * scale, availW, 18f * scale), lsf);
            }
        }

        private float DrawMetricPill(Graphics g, string label, string val, Color valColor, float x, float y, float scale, ThemePalette pal)
        {
            Font lf = DesignTokens.FontCaption;
            Font vf = DesignTokens.FontMonoBold;
            SizeF lsz = g.MeasureString(label, lf);
            SizeF vsz = g.MeasureString(val, vf);
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                DesignTokens.DrawText(g, label, lf, pal.TextMuted, new RectangleF(x, y, lsz.Width + 4, 20f * scale), lsf);
                DesignTokens.DrawText(g, val, vf, valColor, new RectangleF(x + lsz.Width + 4f * scale, y - 0.5f * scale, vsz.Width + 6, 20f * scale), lsf);
            }
            return x + lsz.Width + 4f * scale + vsz.Width + 6f;
        }
    }

    internal class FluentGroupedJunkView : Control
    {
        private class GroupBlock
        {
            public JunkCategory Category;
            public string Title;
            public string Subtitle;
            public MacIconKind Icon;
            public bool Expanded;
            public List<JunkItem> Items;
            public long TotalBytes;
            public long CheckedBytes;
            public int CheckedCount;
            public string CachedSizeText;
            public string CachedCountText;
            public float CachedTitleWidth;
            public float CachedSizeWidth;
        }

        private enum RowKind { GroupHeader, ChildItem }

        private class RenderRow
        {
            public RowKind Kind;
            public GroupBlock Group;
            public JunkItem Item;
            public float Y;
            public float Height;
            public float CardTop;
            public float CardBottom;
            public bool IsLastInGroup;
        }

        private readonly Dictionary<JunkCategory, bool> _expandedState = new Dictionary<JunkCategory, bool>();
        private readonly List<GroupBlock> _groups = new List<GroupBlock>();
        private readonly List<RenderRow> _rows = new List<RenderRow>();
        private List<JunkItem> _rawItems = new List<JunkItem>();
        private bool _flatLargeMode = false;

        private JunkItem _selectedItem;
        private int _hoverRowIdx = -1;
        private int _scrollY = 0;
        private int _contentHeight = 0;
        private bool _draggingScrollbar;
        private int _dragStartMouseY;
        private int _dragStartScrollY;
        private float _sbOpacity = 0f;
        private bool _sbHovered;
        private DateTime _lastScrollTime = DateTime.MinValue;
        private readonly Timer _fadeTimer;
        private readonly ToolTip _hoverTip;
        private int _lastTipRow = -1;

        public event EventHandler SelectedItemChanged;
        public event EventHandler ItemCheckedChanged;

        public JunkItem SelectedJunk
        {
            get { return _selectedItem; }
        }

        public bool FlatLargeMode
        {
            get { return _flatLargeMode; }
            set { _flatLargeMode = value; RebuildGroups(); }
        }

        public FluentGroupedJunkView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            UpdateStyles();

            _expandedState[JunkCategory.WindowsCache] = true;
            _expandedState[JunkCategory.AppAndBrowserCache] = true;
            _expandedState[JunkCategory.UselessFolders] = true;
            _expandedState[JunkCategory.RegistryJunk] = true;
            _expandedState[JunkCategory.LargeJunkStorage] = true;

            _fadeTimer = new Timer();
            _fadeTimer.Interval = 30;
            _fadeTimer.Tick += delegate
            {
                bool keep = _draggingScrollbar || _sbHovered || (DateTime.UtcNow - _lastScrollTime).TotalMilliseconds < 900;
                float target = keep ? 1f : 0f;
                float step = keep ? 0.25f : 0.10f;
                if (Math.Abs(_sbOpacity - target) > 0.02f)
                {
                    _sbOpacity += _sbOpacity < target ? step : -step;
                    _sbOpacity = Math.Max(0f, Math.Min(1f, _sbOpacity));
                    InvalidateScrollbar();
                }
                else
                {
                    _sbOpacity = target;
                    InvalidateScrollbar();
                    if (!keep) _fadeTimer.Stop();
                }
            };

            _hoverTip = new ToolTip();
            _hoverTip.InitialDelay = 400;
            _hoverTip.ReshowDelay = 120;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_fadeTimer != null) _fadeTimer.Dispose();
                if (_hoverTip != null) _hoverTip.Dispose();
            }
            base.Dispose(disposing);
        }

        public void SetItems(List<JunkItem> items, bool largeOnlyMode)
        {
            string prevId = _selectedItem != null ? _selectedItem.Id : null;
            _rawItems = items != null ? new List<JunkItem>(items) : new List<JunkItem>();
            _flatLargeMode = largeOnlyMode;
            RebuildGroups();

            _selectedItem = null;
            if (!string.IsNullOrEmpty(prevId))
            {
                for (int i = 0; i < _rawItems.Count; i++)
                {
                    if (string.Equals(_rawItems[i].Id, prevId, StringComparison.Ordinal))
                    {
                        _selectedItem = _rawItems[i];
                        break;
                    }
                }
            }
            if (_selectedItem == null && _groups.Count > 0 && _groups[0].Items.Count > 0)
                _selectedItem = _groups[0].Items[0];

            ClampScroll();
            Invalidate();
            if (SelectedItemChanged != null)
                SelectedItemChanged(this, EventArgs.Empty);
        }

        public void RefreshGroupStats()
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                GroupBlock g = _groups[i];
                long tot = 0;
                long chk = 0;
                int chkCnt = 0;
                foreach (JunkItem it in g.Items)
                {
                    tot += it.SizeBytes;
                    if (it.Checked)
                    {
                        chkCnt++;
                        chk += it.SizeBytes;
                    }
                }
                g.TotalBytes = tot;
                g.CheckedBytes = chk;
                g.CheckedCount = chkCnt;
                g.CachedSizeText = g.Category == JunkCategory.RegistryJunk
                    ? string.Format("{0} 项", g.Items.Count)
                    : JunkItem.FormatBytes(g.TotalBytes);
                g.CachedCountText = string.Format("已选 {0}/{1} 项", g.CheckedCount, g.Items.Count);
                g.CachedSizeWidth = TextRenderer.MeasureText(g.CachedSizeText, DesignTokens.FontMonoBold).Width + 4f;
                if (g.CachedTitleWidth <= 0f && !string.IsNullOrEmpty(g.Title))
                    g.CachedTitleWidth = TextRenderer.MeasureText(g.Title, DesignTokens.FontSection).Width + 4f;
            }
            Invalidate();
        }

        public void ToggleSelectedChecked()
        {
            if (_selectedItem == null)
                return;
            _selectedItem.Checked = !_selectedItem.Checked;
            RefreshGroupStats();
            if (ItemCheckedChanged != null)
                ItemCheckedChanged(this, EventArgs.Empty);
        }

        public void SetExpandedAll(bool expanded)
        {
            _expandedState[JunkCategory.WindowsCache] = expanded;
            _expandedState[JunkCategory.AppAndBrowserCache] = expanded;
            _expandedState[JunkCategory.UselessFolders] = expanded;
            _expandedState[JunkCategory.RegistryJunk] = expanded;
            _expandedState[JunkCategory.LargeJunkStorage] = expanded;
            for (int i = 0; i < _groups.Count; i++)
                _groups[i].Expanded = expanded;
            RebuildRenderRows();
            Invalidate();
        }

        public bool AreAnyCollapsed()
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                if (!_groups[i].Expanded)
                    return true;
            }
            return false;
        }

        public void FocusCategory(JunkCategory targetCategory)
        {
            _expandedState[targetCategory] = true;
            RebuildGroups();

            JunkItem firstInGroup = null;
            for (int i = 0; i < _groups.Count; i++)
            {
                if (_groups[i].Category == targetCategory && _groups[i].Items.Count > 0)
                {
                    firstInGroup = _groups[i].Items[0];
                    break;
                }
            }

            if (firstInGroup != null)
                _selectedItem = firstInGroup;

            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Kind == RowKind.GroupHeader && _rows[i].Group.Category == targetCategory)
                {
                    _scrollY = Math.Max(0, (int)_rows[i].CardTop - 2);
                    ClampScroll();
                    WakeScrollbar();
                    break;
                }
            }

            Invalidate();
            if (SelectedItemChanged != null)
                SelectedItemChanged(this, EventArgs.Empty);
        }

        private void RebuildGroups()
        {
            _groups.Clear();
            JunkCategory[] order = _flatLargeMode
                ? new JunkCategory[] { JunkCategory.LargeJunkStorage }
                : new JunkCategory[]
                {
                    JunkCategory.WindowsCache,
                    JunkCategory.AppAndBrowserCache,
                    JunkCategory.UselessFolders,
                    JunkCategory.RegistryJunk,
                    JunkCategory.LargeJunkStorage
                };

            foreach (JunkCategory cat in order)
            {
                List<JunkItem> matched = new List<JunkItem>();
                foreach (JunkItem it in _rawItems)
                {
                    if (it.Category == cat)
                        matched.Add(it);
                }
                if (matched.Count == 0)
                    continue;

                matched.Sort(delegate(JunkItem a, JunkItem b)
                {
                    int c = b.SizeBytes.CompareTo(a.SizeBytes);
                    if (c != 0) return c;
                    int fc = b.FileCount.CompareTo(a.FileCount);
                    if (fc != 0) return fc;
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });

                GroupBlock gb = new GroupBlock();
                gb.Category = cat;
                gb.Items = matched;
                bool exp;
                gb.Expanded = !_expandedState.TryGetValue(cat, out exp) || exp;
                FillGroupMetadata(gb);
                _groups.Add(gb);
            }

            RefreshGroupStats();
            RebuildRenderRows();
        }

        private static void FillGroupMetadata(GroupBlock gb)
        {
            switch (gb.Category)
            {
                case JunkCategory.WindowsCache:
                    gb.Title = "Windows 系统缓存";
                    gb.Subtitle = "Temp 临时文件、Windows 更新缓存、崩溃转储 CrashDumps、着色器缓存";
                    gb.Icon = MacIconKind.JunkCache;
                    break;
                case JunkCategory.AppAndBrowserCache:
                    gb.Title = "浏览器与开发缓存";
                    gb.Subtitle = "Edge / Chrome GPU 缓存、npm / pip / NuGet 及应用缓存（绝不误删书签与密码）";
                    gb.Icon = MacIconKind.JunkBrowser;
                    break;
                case JunkCategory.UselessFolders:
                    gb.Title = "软件孤儿残留目录";
                    gb.Subtitle = "已卸载软件遗留目录（Program Files / AppData）与长期空文件夹";
                    gb.Icon = MacIconKind.JunkFolder;
                    break;
                case JunkCategory.RegistryJunk:
                    gb.Title = "注册表孤儿残留";
                    gb.Subtitle = "失效卸载项、App Paths、无效自启动与软件遗留注册表（清理前自动备份 .reg）";
                    gb.Icon = MacIconKind.Registry;
                    break;
                case JunkCategory.LargeJunkStorage:
                    gb.Title = "大体积无用文件";
                    gb.Subtitle = "超大 .dmp / .log / .tmp 文件及旧安装包，附体积与安全分级";
                    gb.Icon = MacIconKind.JunkStorage;
                    break;
            }
        }

        private void RebuildRenderRows()
        {
            _rows.Clear();
            float scale = DesignTokens.GetDpiScale(this);
            float headerH = 58f * scale;
            float itemH = 44f * scale;
            float groupGap = 12f * scale;
            float y = 2f * scale;

            for (int gIdx = 0; gIdx < _groups.Count; gIdx++)
            {
                GroupBlock gb = _groups[gIdx];
                float cardTop = y;
                float cardBottom = cardTop + headerH + (gb.Expanded ? (gb.Items.Count * itemH + 4f * scale) : 0f);

                _rows.Add(new RenderRow
                {
                    Kind = RowKind.GroupHeader,
                    Group = gb,
                    Y = y,
                    Height = headerH,
                    CardTop = cardTop,
                    CardBottom = cardBottom
                });
                y += headerH;

                if (gb.Expanded)
                {
                    for (int i = 0; i < gb.Items.Count; i++)
                    {
                        _rows.Add(new RenderRow
                        {
                            Kind = RowKind.ChildItem,
                            Group = gb,
                            Item = gb.Items[i],
                            Y = y,
                            Height = itemH,
                            CardTop = cardTop,
                            CardBottom = cardBottom,
                            IsLastInGroup = (i == gb.Items.Count - 1)
                        });
                        y += itemH;
                    }
                    y += 4f * scale;
                }
                y += groupGap;
            }

            _contentHeight = (int)Math.Ceiling(y);
            ClampScroll();
        }

        private void ClampScroll()
        {
            int maxScroll = Math.Max(0, _contentHeight - ClientSize.Height + 6);
            if (_scrollY < 0) _scrollY = 0;
            if (_scrollY > maxScroll) _scrollY = maxScroll;
        }

        private void WakeScrollbar()
        {
            _lastScrollTime = DateTime.UtcNow;
            if (_sbOpacity < 1f || !_fadeTimer.Enabled)
                _fadeTimer.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RebuildRenderRows();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Space ||
                keyData == Keys.PageUp || keyData == Keys.PageDown)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && _selectedItem != null)
            {
                ToggleSelectedChecked();
                e.Handled = true;
                return;
            }

            List<JunkItem> visibleItems = new List<JunkItem>();
            foreach (RenderRow r in _rows)
            {
                if (r.Kind == RowKind.ChildItem && r.Item != null)
                    visibleItems.Add(r.Item);
            }
            if (visibleItems.Count == 0) return;

            int curIdx = _selectedItem != null ? visibleItems.IndexOf(_selectedItem) : -1;
            int nextIdx = curIdx;
            if (e.KeyCode == Keys.Down) nextIdx = Math.Min(visibleItems.Count - 1, curIdx + 1);
            else if (e.KeyCode == Keys.Up) nextIdx = Math.Max(0, curIdx <= 0 ? 0 : curIdx - 1);
            else if (e.KeyCode == Keys.PageDown) nextIdx = Math.Min(visibleItems.Count - 1, Math.Max(0, curIdx) + 6);
            else if (e.KeyCode == Keys.PageUp) nextIdx = Math.Max(0, Math.Max(0, curIdx) - 6);
            else return;

            if (nextIdx != curIdx && nextIdx >= 0)
            {
                _selectedItem = visibleItems[nextIdx];
                EnsureItemVisible(_selectedItem);
                Invalidate();
                if (SelectedItemChanged != null)
                    SelectedItemChanged(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        private void EnsureItemVisible(JunkItem item)
        {
            foreach (RenderRow r in _rows)
            {
                if (r.Kind == RowKind.ChildItem && r.Item == item)
                {
                    if (r.Y < _scrollY) _scrollY = (int)r.Y;
                    else if (r.Y + r.Height > _scrollY + ClientSize.Height) _scrollY = (int)(r.Y + r.Height - ClientSize.Height + 6);
                    ClampScroll();
                    WakeScrollbar();
                    break;
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float scale = DesignTokens.GetDpiScale(this);
            int step = DesignTokens.Scale(scale, 56);
            _scrollY -= (e.Delta > 0 ? step : -step);
            ClampScroll();
            WakeScrollbar();
            Invalidate();
        }

        private void InvalidateScrollbar()
        {
            float scale = DesignTokens.GetDpiScale(this);
            int w = DesignTokens.Scale(scale, 14);
            Invalidate(new Rectangle(Math.Max(0, ClientSize.Width - w), 0, w, ClientSize.Height));
        }

        private void InvalidateRow(int rowIdx)
        {
            if (rowIdx < 0 || rowIdx >= _rows.Count)
                return;
            RenderRow r = _rows[rowIdx];
            int y = (int)Math.Floor(r.Y - _scrollY) - 2;
            int h = (int)Math.Ceiling(r.Height) + 4;
            if (y + h < 0 || y > ClientSize.Height)
                return;
            Invalidate(new Rectangle(0, y, ClientSize.Width, h));
        }

        private int FindRowIndexAt(float virtualY)
        {
            int lo = 0;
            int hi = _rows.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                RenderRow r = _rows[mid];
                if (virtualY < r.Y)
                    hi = mid - 1;
                else if (virtualY >= r.Y + r.Height)
                    lo = mid + 1;
                else
                    return mid;
            }
            return -1;
        }

        private int FindFirstRowEndingAfter(float virtualTop)
        {
            int lo = 0;
            int hi = _rows.Count - 1;
            int ans = _rows.Count;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                RenderRow r = _rows[mid];
                if (r.Y + r.Height >= virtualTop)
                {
                    ans = mid;
                    hi = mid - 1;
                }
                else
                {
                    lo = mid + 1;
                }
            }
            return ans;
        }

        private int HitTestRow(int mouseY)
        {
            if (_rows.Count == 0) return -1;
            return FindRowIndexAt(mouseY + _scrollY);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float scale = DesignTokens.GetDpiScale(this);
            if (_draggingScrollbar)
            {
                int trackH = Math.Max(20, ClientSize.Height - 16);
                int maxS = Math.Max(1, _contentHeight - ClientSize.Height + 6);
                int dy = e.Y - _dragStartMouseY;
                _scrollY = _dragStartScrollY + (int)(dy * (maxS / (float)trackH));
                ClampScroll();
                Invalidate();
                return;
            }

            bool onSb = e.X >= ClientSize.Width - DesignTokens.Scale(scale, 14);
            if (onSb != _sbHovered)
            {
                _sbHovered = onSb;
                if (onSb) WakeScrollbar();
            }

            int hit = e.X < ClientSize.Width - DesignTokens.Scale(scale, 12) ? HitTestRow(e.Y) : -1;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            if (hit != _hoverRowIdx)
            {
                int old = _hoverRowIdx;
                _hoverRowIdx = hit;
                InvalidateRow(old);
                InvalidateRow(_hoverRowIdx);
            }
            if (hit != _lastTipRow)
            {
                _lastTipRow = hit;
                if (hit >= 0 && _rows[hit].Kind == RowKind.ChildItem && _rows[hit].Item != null)
                {
                    JunkItem ji = _rows[hit].Item;
                    string tip = ji.IsRecycleBin ? ji.Description : ji.Path;
                    _hoverTip.SetToolTip(this, !string.IsNullOrEmpty(tip) ? tip : "");
                }
                else
                {
                    _hoverTip.SetToolTip(this, "");
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _sbHovered = false;
            int old = _hoverRowIdx;
            _hoverRowIdx = -1;
            _lastTipRow = -1;
            _hoverTip.SetToolTip(this, "");
            Cursor = Cursors.Default;
            InvalidateRow(old);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            float scale = DesignTokens.GetDpiScale(this);

            if (e.Button == MouseButtons.Left && e.X >= ClientSize.Width - DesignTokens.Scale(scale, 14) && _contentHeight > ClientSize.Height)
            {
                _draggingScrollbar = true;
                _dragStartMouseY = e.Y;
                _dragStartScrollY = _scrollY;
                WakeScrollbar();
                return;
            }

            int hit = HitTestRow(e.Y);
            if (hit < 0) return;

            RenderRow row = _rows[hit];
            if (row.Kind == RowKind.GroupHeader)
            {
                float cbRight = 44f * scale;
                if (e.Button == MouseButtons.Left && e.X <= cbRight)
                {
                    bool target = row.Group.CheckedCount < row.Group.Items.Count;
                    foreach (JunkItem ji in row.Group.Items)
                        ji.Checked = target;
                    RefreshGroupStats();
                    if (ItemCheckedChanged != null)
                        ItemCheckedChanged(this, EventArgs.Empty);
                }
                else if (e.Button == MouseButtons.Left)
                {
                    row.Group.Expanded = !row.Group.Expanded;
                    _expandedState[row.Group.Category] = row.Group.Expanded;
                    RebuildRenderRows();
                    Invalidate();
                }
            }
            else if (row.Kind == RowKind.ChildItem && row.Item != null)
            {
                JunkItem prevSel = _selectedItem;
                bool selChanged = _selectedItem != row.Item;
                _selectedItem = row.Item;

                float cbRight = 56f * scale;
                if (e.Button == MouseButtons.Left && e.X <= cbRight)
                {
                    row.Item.Checked = !row.Item.Checked;
                    RefreshGroupStats();
                    if (ItemCheckedChanged != null)
                        ItemCheckedChanged(this, EventArgs.Empty);
                }
                else
                {
                    if (selChanged && prevSel != null)
                    {
                        for (int k = Math.Max(0, hit - 40); k < Math.Min(_rows.Count, hit + 40); k++)
                        {
                            if (_rows[k].Item == prevSel) { InvalidateRow(k); break; }
                        }
                    }
                    InvalidateRow(hit);
                }

                if (selChanged && SelectedItemChanged != null)
                    SelectedItemChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            float scale = DesignTokens.GetDpiScale(this);
            int hit = HitTestRow(e.Y);
            if (hit >= 0 && _rows[hit].Kind == RowKind.ChildItem && _rows[hit].Item != null)
            {
                if (e.X > 56f * scale)
                    ToggleSelectedChecked();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _draggingScrollbar = false;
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

            if (_groups.Count == 0 || _rows.Count == 0)
            {
                DesignTokens.DrawText(g, "当前视图暂无符合条件的垃圾清理项", DesignTokens.FontBody, pal.TextMuted,
                    new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), DesignTokens.SfCenterCenterNoWrap);
                return;
            }

            float cardLeft = 2f * scale;
            float cardRightPadding = 12f * scale;
            float cardW = Math.Max(120f, ClientSize.Width - cardLeft - cardRightPadding);
            float cardRad = 10f * scale;

            float clipTop = Math.Max(0f, e.ClipRectangle.Top);
            float clipBottom = Math.Min(ClientSize.Height, e.ClipRectangle.Bottom);

            // Draw only group cards intersecting the viewport; use fast middle-band fill when card extends far beyond top and bottom
            int firstVisible = FindFirstRowEndingAfter(clipTop + _scrollY - 60f);
            GroupBlock prevGroup = null;
            if (firstVisible < _rows.Count)
            {
                RenderRow anchor = _rows[firstVisible];
                prevGroup = anchor.Group;
                DrawGroupCardFast(g, anchor.CardTop - _scrollY, anchor.CardBottom - _scrollY, cardLeft, cardW, cardRad, ClientSize.Height, pal);
            }

            for (int i = firstVisible; i < _rows.Count; i++)
            {
                RenderRow r = _rows[i];
                float top = r.Y - _scrollY;
                if (top > clipBottom)
                    break;
                if (r.Kind == RowKind.GroupHeader && r.Group != prevGroup)
                {
                    prevGroup = r.Group;
                    DrawGroupCardFast(g, r.CardTop - _scrollY, r.CardBottom - _scrollY, cardLeft, cardW, cardRad, ClientSize.Height, pal);
                }
            }

            StringFormat lsf = DesignTokens.SfNearCenterNoWrapEllipsis;
            StringFormat rsf = DesignTokens.SfFarCenterNoWrap;
            StringFormat csf = DesignTokens.SfCenterCenterNoWrap;

            using (Pen hairlinePen = new Pen(pal.Hairline, 1f))
            using (Pen selectedPen = new Pen(pal.TableRowSelectedBorder, 1f))
            using (Pen cbBorderPen = new Pen(pal.StrongHairline, 1.3f))
            using (Pen partialPen = new Pen(pal.TextOnAccent, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                for (int i = firstVisible; i < _rows.Count; i++)
                {
                    RenderRow row = _rows[i];
                    float y = row.Y - _scrollY;
                    if (y > clipBottom)
                        break;
                    if (y + row.Height < clipTop)
                        continue;

                    if (row.Kind == RowKind.GroupHeader)
                    {
                        DrawGroupHeader(g, row.Group, cardLeft, y, cardW, row.Height, i == _hoverRowIdx, scale, pal, lsf, rsf, csf, hairlinePen, cbBorderPen, partialPen);
                    }
                    else
                    {
                        DrawChildRow(g, row.Item, cardLeft, y, cardW, row.Height, row.IsLastInGroup, i == _hoverRowIdx, _selectedItem == row.Item, scale, pal, lsf, rsf, csf, hairlinePen, selectedPen, cbBorderPen, partialPen);
                    }
                }
            }

            if (_contentHeight > ClientSize.Height && _sbOpacity > 0.02f)
            {
                float sbW = 5f * scale;
                float trackX = ClientSize.Width - sbW - 3f * scale;
                float trackH = Math.Max(20f, ClientSize.Height - 12f * scale);
                float thumbH = Math.Max(28f * scale, trackH * (ClientSize.Height / (float)_contentHeight));
                float maxS = Math.Max(1, _contentHeight - ClientSize.Height + 6);
                float thumbY = 6f * scale + (trackH - thumbH) * (_scrollY / maxS);
                int alpha = (int)Math.Round(pal.ScrollbarThumb.A * _sbOpacity);
                RectangleF thumbRect = new RectangleF(trackX, thumbY, sbW, thumbH);
                using (GraphicsPath tp = DesignTokens.CreateRoundedRect(thumbRect, sbW / 2f))
                {
                    g.FillPath(DesignTokens.GetCachedBrush(Color.FromArgb(alpha, pal.ScrollbarThumb)), tp);
                }
            }
        }

        private static void DrawGroupCardFast(Graphics g, float top, float bottom, float cardLeft, float cardW, float cardRad, int viewH, ThemePalette pal)
        {
            if (bottom < 0 || top > viewH)
                return;
            if (top < -24f && bottom > viewH + 24f)
            {
                // Entire viewport sits inside one tall group card: avoid constructing a multi-thousand-pixel GraphicsPath
                RectangleF midRect = new RectangleF(cardLeft, -2f, cardW, viewH + 4f);
                g.FillRectangle(DesignTokens.GetCachedBrush(pal.CardBg), midRect);
                using (Pen bp = new Pen(pal.CardBorder, 1f))
                {
                    g.DrawLine(bp, cardLeft + 0.5f, 0f, cardLeft + 0.5f, viewH);
                    g.DrawLine(bp, cardLeft + cardW - 0.5f, 0f, cardLeft + cardW - 0.5f, viewH);
                }
                return;
            }
            DesignTokens.DrawGlassCard(g, new RectangleF(cardLeft, top, cardW, bottom - top), cardRad, pal, false);
        }

        private static void DrawGroupHeader(
            Graphics g, GroupBlock gb, float x, float y, float w, float h, bool hovered,
            float scale, ThemePalette pal, StringFormat lsf, StringFormat rsf, StringFormat csf,
            Pen hairlinePen, Pen cbBorderPen, Pen partialPen)
        {
            if (hovered)
            {
                using (GraphicsPath hp = DesignTokens.CreateRoundedRect(new RectangleF(x + 2, y + 2, w - 4, h - 4), 8f * scale))
                {
                    g.FillPath(DesignTokens.GetCachedBrush(pal.TableRowHover), hp);
                }
            }

            if (gb.Expanded)
                g.DrawLine(hairlinePen, x + 12f * scale, y + h - 1, x + w - 12f * scale, y + h - 1);

            float cbSz = 16f * scale;
            float cbx = x + 16f * scale;
            float cby = y + (h - cbSz) / 2f;
            bool allChk = gb.CheckedCount == gb.Items.Count && gb.Items.Count > 0;
            bool partialChk = gb.CheckedCount > 0 && gb.CheckedCount < gb.Items.Count;
            DrawCheckbox(g, new RectangleF(cbx, cby, cbSz, cbSz), allChk, partialChk, scale, pal, cbBorderPen, partialPen);

            float iconSz = 17f * scale;
            float ix = cbx + cbSz + 12f * scale;
            float iy = y + (h - iconSz) / 2f;
            Color groupAccent = GetGroupAccent(gb.Category, pal);
            VectorIcons.Draw(g, gb.Icon, new RectangleF(ix, iy, iconSz, iconSz), groupAccent, 1.6f * scale);

            float chevSz = 13f * scale;
            float chevX = x + w - 16f * scale - chevSz;
            VectorIcons.Draw(g, gb.Expanded ? MacIconKind.ChevronDown : MacIconKind.ChevronRight,
                new RectangleF(chevX, y + (h - chevSz) / 2f, chevSz, chevSz), pal.TextSecondary, 1.6f * scale);

            string sizeStr = gb.CachedSizeText ?? "";
            float rightZoneW = Math.Max(78f * scale, gb.CachedSizeWidth + 8f * scale);
            RectangleF sizeRect = new RectangleF(chevX - rightZoneW - 8f * scale, y + 10f * scale, rightZoneW, 20f * scale);
            DesignTokens.DrawText(g, sizeStr, DesignTokens.FontMonoBold, pal.TextPrimary, sizeRect, rsf);

            string cntStr = gb.CachedCountText ?? "";
            RectangleF cntRect = new RectangleF(chevX - 110f * scale - 8f * scale, y + 31f * scale, 110f * scale, 16f * scale);
            DesignTokens.DrawText(g, cntStr, DesignTokens.FontCaption, pal.TextMuted, cntRect, rsf);

            float textLeft = ix + iconSz + 12f * scale;
            float maxTextRight = sizeRect.Left - 10f * scale;
            float titleW = Math.Min(gb.CachedTitleWidth + 2f, Math.Max(80f, maxTextRight - textLeft - 78f * scale));
            DesignTokens.DrawText(g, gb.Title, DesignTokens.FontSection, pal.TextPrimary,
                new RectangleF(textLeft, y + 10f * scale, titleW, 20f * scale), lsf);

            string gBadgeText = GetGroupBadgeText(gb.Category);
            Color gBadgeColor = GetGroupAccent(gb.Category, pal);
            float bw = 64f * scale;
            float bh = 18f * scale;
            RectangleF badgeRect = new RectangleF(textLeft + titleW + 6f * scale, y + 11f * scale, bw, bh);
            if (badgeRect.Right < maxTextRight)
            {
                using (GraphicsPath bp = DesignTokens.CreateRoundedRect(badgeRect, 5f * scale))
                {
                    g.FillPath(DesignTokens.GetCachedBrush(Color.FromArgb(pal.IsDark ? 36 : 22, gBadgeColor)), bp);
                }
                DesignTokens.DrawText(g, gBadgeText, DesignTokens.FontCaptionBold, gBadgeColor, badgeRect, csf);
            }

            DesignTokens.DrawText(g, gb.Subtitle, DesignTokens.FontCaption, pal.TextSecondary,
                new RectangleF(textLeft, y + 31f * scale, Math.Max(60f, cntRect.Left - textLeft - 8f * scale), 17f * scale), lsf);
        }

        private static void DrawChildRow(
            Graphics g, JunkItem it, float x, float y, float w, float h, bool isLast, bool hovered, bool selected,
            float scale, ThemePalette pal, StringFormat lsf, StringFormat rsf, StringFormat csf,
            Pen hairlinePen, Pen selectedPen, Pen cbBorderPen, Pen partialPen)
        {
            RectangleF rowBgRect = new RectangleF(x + 8f * scale, y + 2f * scale, w - 16f * scale, h - 4f * scale);
            if (selected)
            {
                using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowBgRect, 7f * scale))
                {
                    g.FillPath(DesignTokens.GetCachedBrush(pal.TableRowSelected), rp);
                    g.DrawPath(selectedPen, rp);
                }
            }
            else if (hovered)
            {
                using (GraphicsPath rp = DesignTokens.CreateRoundedRect(rowBgRect, 7f * scale))
                {
                    g.FillPath(DesignTokens.GetCachedBrush(pal.TableRowHover), rp);
                }
            }

            if (!isLast && !selected)
                g.DrawLine(hairlinePen, x + 48f * scale, y + h - 1, x + w - 18f * scale, y + h - 1);

            float cbSz = 15f * scale;
            float cbx = x + 32f * scale;
            float cby = y + (h - cbSz) / 2f;
            DrawCheckbox(g, new RectangleF(cbx, cby, cbSz, cbSz), it.Checked, false, scale, pal, cbBorderPen, partialPen);

            Color riskCol = GetRiskColor(it.Risk, pal);
            string riskLabel = GetRiskBadgeLabel(it.Risk);
            float badgeW = 64f * scale;
            float badgeH = 20f * scale;
            float badgeX = x + w - 18f * scale - badgeW;
            RectangleF badgeRect = new RectangleF(badgeX, y + (h - badgeH) / 2f, badgeW, badgeH);
            using (GraphicsPath bp = DesignTokens.CreateRoundedRect(badgeRect, 5f * scale))
            {
                g.FillPath(DesignTokens.GetCachedBrush(Color.FromArgb(pal.IsDark ? 34 : 22, riskCol)), bp);
            }
            DesignTokens.DrawText(g, riskLabel, DesignTokens.FontCaptionBold, riskCol, badgeRect, csf);

            string szStr = it.IsRegistry
                ? (!string.IsNullOrEmpty(it.RegistryValueName) ? "键值残留" : "注册表项")
                : it.GetFormattedSize();
            float szW = 78f * scale;
            RectangleF szRect = new RectangleF(badgeX - szW - 10f * scale, y, szW, h);
            Color szCol = it.IsRegistry ? pal.TextSecondary : (it.SizeBytes >= 100L * 1024 * 1024 ? pal.WarningAmber : pal.TextPrimary);
            DesignTokens.DrawText(g, szStr, it.IsRegistry ? DesignTokens.FontCaption : DesignTokens.FontMonoBold, szCol, szRect, rsf);

            string cntStr = it.IsRegistry
                ? string.Format("{0} 条", Math.Max(1, it.FileCount))
                : (it.IsRecycleBin ? string.Format("{0} 项", it.FileCount) : (it.FileCount + " 文件"));
            float cntW = 64f * scale;
            RectangleF cntRect = new RectangleF(szRect.Left - cntW - 6f * scale, y, cntW, h);
            DesignTokens.DrawText(g, cntStr, DesignTokens.FontMono, pal.TextMuted, cntRect, rsf);

            float nameLeft = cbx + cbSz + 11f * scale;
            float nameRight = cntRect.Left - 8f * scale;
            float nameW = Math.Max(60f, nameRight - nameLeft);
            DesignTokens.DrawText(g, it.Name, DesignTokens.FontBodyBold, pal.TextPrimary,
                new RectangleF(nameLeft, y + 4f * scale, nameW, 20f * scale), lsf);

            string subPath = it.IsRecycleBin
                ? it.Description
                : (it.IsRegistry && !string.IsNullOrEmpty(it.RegistryValueName)
                    ? (it.Path + "  [" + it.RegistryValueName + "]")
                    : it.Path);
            DesignTokens.DrawText(g, subPath, DesignTokens.FontCaption, pal.TextMuted,
                new RectangleF(nameLeft, y + 23f * scale, nameW, 16f * scale), lsf);
        }

        private static void DrawCheckbox(Graphics g, RectangleF rect, bool isChecked, bool isPartial, float scale, ThemePalette pal, Pen cbBorderPen, Pen partialPen)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath cbp = DesignTokens.CreateRoundedRect(rect, 4f * scale))
            {
                if (isChecked || isPartial)
                {
                    g.FillPath(DesignTokens.GetCachedBrush(pal.Accent), cbp);
                    if (isChecked)
                    {
                        RectangleF ck = new RectangleF(rect.X + 2.5f * scale, rect.Y + 2.5f * scale, rect.Width - 5f * scale, rect.Height - 5f * scale);
                        VectorIcons.Draw(g, MacIconKind.Check, ck, pal.TextOnAccent, 1.8f * scale);
                    }
                    else
                    {
                        g.DrawLine(partialPen, rect.X + 3.5f * scale, rect.Y + rect.Height / 2f, rect.Right - 3.5f * scale, rect.Y + rect.Height / 2f);
                    }
                }
                else
                {
                    g.DrawPath(cbBorderPen, cbp);
                }
            }
        }

        internal static Color GetRiskColor(JunkRiskLevel risk, ThemePalette pal)
        {
            switch (risk)
            {
                case JunkRiskLevel.Safe: return pal.SuccessDot;
                case JunkRiskLevel.Review: return pal.WarningAmber;
                case JunkRiskLevel.Caution: return pal.Danger;
                default: return pal.Accent;
            }
        }

        internal static string GetRiskBadgeLabel(JunkRiskLevel risk)
        {
            switch (risk)
            {
                case JunkRiskLevel.Safe: return "安全可删";
                case JunkRiskLevel.Review: return "建议复核";
                case JunkRiskLevel.Caution: return "高风险";
                default: return "建议复核";
            }
        }

        private static string GetGroupBadgeText(JunkCategory cat)
        {
            switch (cat)
            {
                case JunkCategory.WindowsCache: return "安全可删";
                case JunkCategory.AppAndBrowserCache: return "安全可删";
                case JunkCategory.UselessFolders: return "建议复核";
                case JunkCategory.RegistryJunk: return "建议复核";
                case JunkCategory.LargeJunkStorage: return "分级清理";
                default: return "安全可删";
            }
        }

        private static Color GetGroupAccent(JunkCategory cat, ThemePalette pal)
        {
            switch (cat)
            {
                case JunkCategory.WindowsCache: return pal.SuccessDot;
                case JunkCategory.AppAndBrowserCache: return pal.SuccessDot;
                case JunkCategory.UselessFolders: return pal.WarningAmber;
                case JunkCategory.RegistryJunk: return pal.WarningAmber;
                case JunkCategory.LargeJunkStorage: return pal.Accent;
                default: return pal.Accent;
            }
        }
    }

    internal class FluentJunkDetailPanel : Panel
    {
        private class InnerDetailCanvas : Control
        {
            private JunkItem _item;
            private long _totalJunkBytes;
            private int _scrollY;
            private int _contentHeight;
            private RectangleF _btnOpenHit;
            private RectangleF _btnCopyHit;
            private RectangleF _btnToggleHit;
            private int _hoverBtn = 0;

            public event EventHandler OpenFolderRequested;
            public event EventHandler CopyPathRequested;
            public event EventHandler ToggleItemRequested;

            public InnerDetailCanvas()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.ResizeRedraw, true);
                UpdateStyles();
            }

            public void SetData(JunkItem item, long totalBytes)
            {
                _item = item;
                _totalJunkBytes = totalBytes;
                _scrollY = 0;
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                float scale = DesignTokens.GetDpiScale(this);
                _scrollY -= (e.Delta > 0 ? DesignTokens.Scale(scale, 34) : -DesignTokens.Scale(scale, 34));
                int maxS = Math.Max(0, _contentHeight - ClientSize.Height + 12);
                if (_scrollY < 0) _scrollY = 0;
                if (_scrollY > maxS) _scrollY = maxS;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int next = 0;
                if (_item != null)
                {
                    if (_btnOpenHit.Contains(e.Location)) next = 1;
                    else if (_btnCopyHit.Contains(e.Location)) next = 2;
                    else if (_btnToggleHit.Contains(e.Location)) next = 3;
                }
                Cursor = next > 0 ? Cursors.Hand : Cursors.Default;
                if (next != _hoverBtn)
                {
                    _hoverBtn = next;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverBtn = 0;
                Cursor = Cursors.Default;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || _item == null) return;
                if (_btnOpenHit.Contains(e.Location) && OpenFolderRequested != null)
                    OpenFolderRequested(this, EventArgs.Empty);
                else if (_btnCopyHit.Contains(e.Location) && CopyPathRequested != null)
                    CopyPathRequested(this, EventArgs.Empty);
                else if (_btnToggleHit.Contains(e.Location) && ToggleItemRequested != null)
                    ToggleItemRequested(this, EventArgs.Empty);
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

                _btnOpenHit = RectangleF.Empty;
                _btnCopyHit = RectangleF.Empty;
                _btnToggleHit = RectangleF.Empty;

                float pad = 18f * scale;
                float w = Math.Max(80f, ClientSize.Width - pad * 2f);
                float y = 16f * scale - _scrollY;

                using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near })
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (_item == null)
                    {
                        DesignTokens.DrawText(g, "详情与风险提示", DesignTokens.FontSection, pal.TextPrimary, new RectangleF(pad, y, w, 24 * scale), lsf);
                        y += 30 * scale;
                        string hint = "点击左侧任意垃圾或文件项，在此查看完整路径、最近修改时间、空间体积占比、安全等级说明与删除影响告知。";
                        SizeF hsz = g.MeasureString(hint, DesignTokens.FontSecondary, (int)(w - 24 * scale));
                        RectangleF box = new RectangleF(pad, y, w, hsz.Height + 24 * scale);
                        using (GraphicsPath bp = DesignTokens.CreateRoundedRect(box, 8f * scale))
                        using (SolidBrush bb = new SolidBrush(pal.SubtleCardBg))
                        using (Pen bpen = new Pen(pal.Hairline, 1f))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.FillPath(bb, bp);
                            g.DrawPath(bpen, bp);
                        }
                        DesignTokens.DrawText(g, hint, DesignTokens.FontSecondary, pal.TextSecondary,
                            new RectangleF(pad + 12 * scale, y + 12 * scale, w - 24 * scale, hsz.Height + 4), lsf);
                        _contentHeight = (int)(y + box.Height + _scrollY + 12);
                        return;
                    }

                    SizeF tsz = g.MeasureString(_item.Name, DesignTokens.FontSection, (int)w);
                    DesignTokens.DrawText(g, _item.Name, DesignTokens.FontSection, pal.TextPrimary, new RectangleF(pad, y, w, tsz.Height + 4), lsf);
                    y += tsz.Height + 8 * scale;

                    Color riskCol = FluentGroupedJunkView.GetRiskColor(_item.Risk, pal);
                    string badgeTxt = _item.GetCategoryLabel() + "  ·  " + FluentGroupedJunkView.GetRiskBadgeLabel(_item.Risk);
                    SizeF bsz = g.MeasureString(badgeTxt, DesignTokens.FontCaptionBold);
                    float bw = Math.Min(w, bsz.Width + 18 * scale);
                    float bh = 22 * scale;
                    RectangleF badgeRect = new RectangleF(pad, y, bw, bh);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath bp = DesignTokens.CreateRoundedRect(badgeRect, 6f * scale))
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(pal.IsDark ? 34 : 22, riskCol)))
                    {
                        g.FillPath(bb, bp);
                    }
                    DesignTokens.DrawText(g, badgeTxt, DesignTokens.FontCaptionBold, riskCol, badgeRect, csf);
                    y += bh + 14 * scale;

                    double pct = _totalJunkBytes > 0 ? Math.Min(100.0, (_item.SizeBytes / (double)_totalJunkBytes) * 100.0) : 0.0;
                    RectangleF shareCard = new RectangleF(pad, y, w, 62f * scale);
                    using (GraphicsPath sp = DesignTokens.CreateRoundedRect(shareCard, 8f * scale))
                    using (SolidBrush sb = new SolidBrush(pal.SubtleCardBg))
                    using (Pen spen = new Pen(pal.Hairline, 1f))
                    {
                        g.FillPath(sb, sp);
                        g.DrawPath(spen, sp);
                    }
                    float spPad = 12f * scale;
                    if (_item.IsRegistry)
                    {
                        DesignTokens.DrawText(g, "注册表清理保障", DesignTokens.FontCaption, pal.TextSecondary,
                            new RectangleF(shareCard.X + spPad, shareCard.Y + 8 * scale, w * 0.55f, 16 * scale), lsf);
                        using (StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                        {
                            DesignTokens.DrawText(g, string.Format("{0} 条 · 自动备份 .reg", Math.Max(1, _item.FileCount)), DesignTokens.FontMonoBold, pal.Accent,
                                new RectangleF(shareCard.X + spPad, shareCard.Y + 6 * scale, w - spPad * 2f, 20 * scale), rsf);
                        }
                        DesignTokens.DrawText(g, "清理前自动导出注册表分支备份至 %LocalAppData%\\RubbishT\\Backups", DesignTokens.FontCaption, pal.TextMuted,
                            new RectangleF(shareCard.X + spPad, shareCard.Y + 33 * scale, w - spPad * 2f, 18 * scale), lsf);
                    }
                    else
                    {
                        DesignTokens.DrawText(g, "占用空间与体积占比", DesignTokens.FontCaption, pal.TextSecondary,
                            new RectangleF(shareCard.X + spPad, shareCard.Y + 8 * scale, w * 0.55f, 16 * scale), lsf);
                        string shareVal = string.Format("{0}  ({1:F1}%)", _item.GetFormattedSize(), pct);
                        using (StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                        {
                            DesignTokens.DrawText(g, shareVal, DesignTokens.FontMonoBold, pal.Accent,
                                new RectangleF(shareCard.X + spPad, shareCard.Y + 6 * scale, w - spPad * 2f, 20 * scale), rsf);
                        }
                        RectangleF barTrack = new RectangleF(shareCard.X + spPad, shareCard.Y + 38 * scale, w - spPad * 2f, 6f * scale);
                        using (GraphicsPath tp = DesignTokens.CreateRoundedRect(barTrack, 3f * scale))
                        using (SolidBrush tb = new SolidBrush(pal.IsDark ? Color.FromArgb(35, 42, 52) : pal.SegmentedTrackBg))
                        {
                            g.FillPath(tb, tp);
                        }
                        if (pct > 0.4)
                        {
                            float fw = Math.Max(6f * scale, (float)(barTrack.Width * (pct / 100.0)));
                            using (GraphicsPath fp = DesignTokens.CreateRoundedRect(new RectangleF(barTrack.X, barTrack.Y, fw, barTrack.Height), 3f * scale))
                            using (SolidBrush fb = new SolidBrush(riskCol))
                            {
                                g.FillPath(fb, fp);
                            }
                        }
                    }
                    y += shareCard.Height + 12 * scale;

                    ItemAdvisory adv = SafetyAdvisor.EvaluateJunk(_item);
                    y = MacDetailView.DrawAdvisoryCard(g, adv, pad, y, w, scale, pal) + 14 * scale;

                    float pillH = 26f * scale;
                    float gap = 8f * scale;
                    float pw = (w - gap * 2f) / 3f;
                    _btnOpenHit = new RectangleF(pad, y, pw, pillH);
                    _btnCopyHit = new RectangleF(pad + pw + gap, y, pw, pillH);
                    _btnToggleHit = new RectangleF(pad + (pw + gap) * 2f, y, pw, pillH);

                    string openBtnLabel = _item.IsRegistry ? "打开注册表" : "打开目录";
                    DrawInlineAction(g, _btnOpenHit, openBtnLabel, _hoverBtn == 1, !_item.IsRecycleBin, scale, pal, csf);
                    DrawInlineAction(g, _btnCopyHit, "复制路径", _hoverBtn == 2, true, scale, pal, csf);
                    DrawInlineAction(g, _btnToggleHit, _item.Checked ? "取消勾选" : "勾选清理", _hoverBtn == 3, true, scale, pal, csf);
                    y += pillH + 14 * scale;

                    if (_item.IsRegistry)
                    {
                        y = DrawKv(g, "包含条目数", Math.Max(1, _item.FileCount).ToString("N0") + " 条", DesignTokens.FontCaption, DesignTokens.FontMono, pad, y, w, scale, pal);
                        if (!string.IsNullOrEmpty(_item.RegistryValueName))
                        {
                            string valInfo = _item.RegistryValueName;
                            if (_item.AdditionalPaths != null && _item.AdditionalPaths.Count > 0)
                                valInfo += string.Format("\n（及另外 {0} 条失效键值）", _item.AdditionalPaths.Count);
                            y = DrawKv(g, "目标注册表键值", valInfo, DesignTokens.FontCaption, DesignTokens.FontCaption, pad, y, w, scale, pal);
                        }
                        y = DrawKv(g, "完整注册表路径", _item.Path, DesignTokens.FontCaption, DesignTokens.FontCaption, pad, y, w, scale, pal);
                    }
                    else
                    {
                        y = DrawKv(g, "修改时间", string.IsNullOrEmpty(_item.LastModified) ? "-" : _item.LastModified, DesignTokens.FontCaption, DesignTokens.FontMono, pad, y, w, scale, pal);
                        y = DrawKv(g, "包含文件数", _item.FileCount.ToString("N0") + " 个", DesignTokens.FontCaption, DesignTokens.FontMono, pad, y, w, scale, pal);

                        string fullPath = _item.IsRecycleBin
                            ? "系统全盘回收站 (SHEmptyRecycleBin)"
                            : (_item.Path + (!string.IsNullOrEmpty(_item.FilePattern) ? "\\" + _item.FilePattern : ""));
                        if (_item.AdditionalPaths != null && _item.AdditionalPaths.Count > 0)
                            fullPath += string.Format("\n（共包含 {0} 处关联子目录）", _item.AdditionalPaths.Count + 1);
                        y = DrawKv(g, "完整路径", fullPath, DesignTokens.FontCaption, DesignTokens.FontCaption, pad, y, w, scale, pal);
                    }

                    _contentHeight = (int)(y + _scrollY + 10);
                }
            }

            private static void DrawInlineAction(Graphics g, RectangleF r, string text, bool hover, bool enabled, float scale, ThemePalette pal, StringFormat csf)
            {
                Color bg = hover && enabled ? pal.BtnSecondaryHover : pal.BtnSecondaryBg;
                Color fg = enabled ? pal.TextPrimary : pal.TextMuted;
                using (GraphicsPath gp = DesignTokens.CreateRoundedRect(r, 6f * scale))
                using (SolidBrush sb = new SolidBrush(bg))
                using (Pen pb = new Pen(pal.BtnSecondaryBorder, 1f))
                {
                    g.FillPath(sb, gp);
                    g.DrawPath(pb, gp);
                }
                DesignTokens.DrawText(g, text, DesignTokens.FontCaption, fg, r, csf);
            }

            private static float DrawKv(Graphics g, string key, string val, Font kf, Font vf, float x, float y, float w, float scale, ThemePalette pal)
            {
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near })
                {
                    SizeF ksz = g.MeasureString(key, kf, (int)w);
                    DesignTokens.DrawText(g, key, kf, pal.TextMuted, new RectangleF(x, y, w, ksz.Height + 2), sf);
                    y += ksz.Height + 2;

                    SizeF vsz = g.MeasureString(val, vf, (int)w);
                    DesignTokens.DrawText(g, val, vf, pal.TextPrimary, new RectangleF(x, y, w, vsz.Height + 2), sf);
                    y += vsz.Height + 8 * scale;

                    using (Pen div = new Pen(pal.Hairline, 1f))
                    {
                        g.DrawLine(div, x, y - 4f * scale, x + w, y - 4f * scale);
                    }
                    return y;
                }
            }
        }

        private readonly InnerDetailCanvas _canvas;
        private readonly Panel _footer;
        private readonly MacButton _btnCleanNow;
        private string _selectedSizeText = "0 B";
        private string _selectedCountSub = "已选 0 项";

        public event EventHandler CleanNowClicked;
        public event EventHandler OpenFolderClicked;
        public event EventHandler CopyPathClicked;
        public event EventHandler ToggleItemClicked;

        public FluentJunkDetailPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            _canvas = new InnerDetailCanvas();
            _canvas.OpenFolderRequested += delegate { if (OpenFolderClicked != null) OpenFolderClicked(this, EventArgs.Empty); };
            _canvas.CopyPathRequested += delegate { if (CopyPathClicked != null) CopyPathClicked(this, EventArgs.Empty); };
            _canvas.ToggleItemRequested += delegate { if (ToggleItemClicked != null) ToggleItemClicked(this, EventArgs.Empty); };
            Controls.Add(_canvas);

            _footer = new Panel();
            _footer.Paint += OnFooterPaint;
            Controls.Add(_footer);

            _btnCleanNow = new MacButton();
            _btnCleanNow.Text = "立即清理";
            _btnCleanNow.Variant = MacButtonVariant.Primary;
            _btnCleanNow.IconKind = MacIconKind.Sweep;
            _btnCleanNow.CornerRadius = 8;
            _btnCleanNow.Font = DesignTokens.CreateBodyFont(true);
            _btnCleanNow.Click += delegate { if (CleanNowClicked != null) CleanNowClicked(this, EventArgs.Empty); };
            _footer.Controls.Add(_btnCleanNow);

            LayoutParts();
        }

        public void SetSelection(JunkItem item, long totalJunkBytes, long selectedBytes, int selectedCount, bool isBusy)
        {
            _canvas.SetData(item, totalJunkBytes);
            _selectedSizeText = JunkItem.FormatBytes(selectedBytes);
            _selectedCountSub = string.Format("已选 {0} 项", selectedCount);
            _btnCleanNow.IsLoading = isBusy;
            _btnCleanNow.Enabled = !isBusy && selectedCount > 0;
            ThemePalette pal = DesignTokens.Current;
            _footer.BackColor = pal.SubtleCardBg;
            _btnCleanNow.CustomSurfaceColor = pal.SubtleCardBg;
            _footer.Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutParts();
        }

        private void LayoutParts()
        {
            float scale = DesignTokens.GetDpiScale(this);
            int pad = DesignTokens.Scale(scale, 2);
            int footerH = DesignTokens.Scale(scale, 68);
            int innerW = Math.Max(60, ClientSize.Width - pad * 2);
            int innerH = Math.Max(80, ClientSize.Height - pad * 2);

            _canvas.SetBounds(pad, pad, innerW, Math.Max(40, innerH - footerH));
            _footer.SetBounds(pad, pad + Math.Max(40, innerH - footerH), innerW, footerH);

            int btnW = DesignTokens.Scale(scale, 134);
            int btnH = DesignTokens.Scale(scale, 38);
            _btnCleanNow.SetBounds(Math.Max(8, _footer.ClientSize.Width - btnW - DesignTokens.Scale(scale, 16)),
                (_footer.ClientSize.Height - btnH) / 2, btnW, btnH);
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

            RectangleF card = new RectangleF(1f, 1f, Math.Max(10, ClientSize.Width - 2f), Math.Max(10, ClientSize.Height - 2f));
            DesignTokens.DrawGlassCard(g, card, 10f * scale, pal, false);
        }

        private void OnFooterPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(_footer);
            g.Clear(pal.SubtleCardBg);

            using (Pen topLine = new Pen(pal.Hairline, 1f))
            {
                g.DrawLine(topLine, 0, 0, _footer.Width, 0);
            }

            float left = 16f * scale;
            float avail = Math.Max(40f, _btnCleanNow.Left - left - 10f * scale);
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                DesignTokens.DrawText(g, "已选 " + _selectedSizeText, DesignTokens.FontTitle, pal.Accent,
                    new RectangleF(left, 11f * scale, avail, 24f * scale), lsf);
                DesignTokens.DrawText(g, _selectedCountSub, DesignTokens.FontCaption, pal.TextSecondary,
                    new RectangleF(left, 36f * scale, avail, 18f * scale), lsf);
            }
        }
    }

    internal class FluentOverviewView : Panel
    {
        private long _winBytes;
        private long _appBytes;
        private long _folderBytes;
        private long _largeBytes;
        private int _winCount;
        private int _appCount;
        private int _folderCount;
        private int _regCount;
        private int _largeCount;
        private int _softCount;
        private int _orphanCount;

        private readonly MacButton _btnGoJunk;
        private readonly MacButton _btnGoLarge;
        private readonly MacButton _btnGoUninstall;
        private readonly MacButton _btnGoSettings;

        private readonly RectangleF[] _cardRects = new RectangleF[4];
        private int _hoverCard = -1;

        public event EventHandler<string> NavigateRequested;
        public event EventHandler<JunkCategory> CategoryCardClicked;

        public FluentOverviewView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            _btnGoJunk = CreateQuickButton("进入垃圾扫描与分类清理", MacButtonVariant.Primary, MacIconKind.Sweep, "JunkScan");
            _btnGoLarge = CreateQuickButton("排查大体积无用文件", MacButtonVariant.Secondary, MacIconKind.JunkStorage, "LargeFiles");
            _btnGoUninstall = CreateQuickButton("进入全量强力卸载", MacButtonVariant.Secondary, MacIconKind.Trash, "Uninstall");
            _btnGoSettings = CreateQuickButton("白名单与扫描设置", MacButtonVariant.Ghost, MacIconKind.Whitelist, "Settings");
        }

        private MacButton CreateQuickButton(string text, MacButtonVariant variant, MacIconKind icon, string targetKey)
        {
            MacButton b = new MacButton();
            b.Text = text;
            b.Variant = variant;
            b.IconKind = icon;
            b.CornerRadius = 8;
            b.Font = DesignTokens.CreateSecondaryFont(true);
            b.Click += delegate
            {
                if (NavigateRequested != null)
                    NavigateRequested(this, targetKey);
            };
            Controls.Add(b);
            return b;
        }

        public void UpdateSummary(JunkScanSummary js, ScanSummary ss)
        {
            if (js != null)
            {
                _winBytes = js.WindowsCacheBytes; _winCount = js.WindowsCacheCount;
                _appBytes = js.AppCacheBytes; _appCount = js.AppCacheCount;
                _folderBytes = js.UselessFolderBytes; _folderCount = js.UselessFolderCount;
                _regCount = js.RegistryJunkCount;
                _largeBytes = js.LargeStorageBytes; _largeCount = js.LargeStorageCount;
            }
            if (ss != null)
            {
                _softCount = ss.TotalCount;
                _orphanCount = ss.OrphanedCount;
            }
            ThemePalette pal = DesignTokens.Current;
            _btnGoJunk.CustomSurfaceColor = pal.CardBg;
            _btnGoLarge.CustomSurfaceColor = pal.CardBg;
            _btnGoUninstall.CustomSurfaceColor = pal.CardBg;
            _btnGoSettings.CustomSurfaceColor = pal.CardBg;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutQuickActions();
        }

        private void LayoutQuickActions()
        {
            float scale = DesignTokens.GetDpiScale(this);
            int pad = DesignTokens.Scale(scale, 20);
            int top = DesignTokens.Scale(scale, 232);
            int btnH = DesignTokens.Scale(scale, 38);
            int gap = DesignTokens.Scale(scale, 12);
            int avail = Math.Max(300, ClientSize.Width - pad * 2);
            int w = Math.Max(140, (avail - gap * 3) / 4);

            _btnGoJunk.SetBounds(pad, top, w, btnH);
            _btnGoLarge.SetBounds(pad + w + gap, top, w, btnH);
            _btnGoUninstall.SetBounds(pad + (w + gap) * 2, top, w, btnH);
            _btnGoSettings.SetBounds(pad + (w + gap) * 3, top, avail - (w + gap) * 3, btnH);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < _cardRects.Length; i++)
            {
                if (_cardRects[i].Contains(e.Location))
                {
                    hit = i;
                    break;
                }
            }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            if (hit != _hoverCard)
            {
                _hoverCard = hit;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverCard != -1)
            {
                _hoverCard = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < _cardRects.Length; i++)
            {
                if (_cardRects[i].Contains(e.Location))
                {
                    JunkCategory target = JunkCategory.WindowsCache;
                    if (i == 1) target = JunkCategory.AppAndBrowserCache;
                    else if (i == 2) target = JunkCategory.UselessFolders;
                    else if (i == 3) target = JunkCategory.LargeJunkStorage;
                    if (CategoryCardClicked != null)
                        CategoryCardClicked(this, target);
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
            g.Clear(pal.WorkspaceBg);

            float gap = 14f * scale;
            float cardW = Math.Max(140f, (ClientSize.Width - gap * 3f) / 4f);
            float cardH = 152f * scale;
            float y = 6f * scale;

            _cardRects[0] = new RectangleF(0, y, cardW, cardH);
            _cardRects[1] = new RectangleF(cardW + gap, y, cardW, cardH);
            _cardRects[2] = new RectangleF((cardW + gap) * 2f, y, cardW, cardH);
            _cardRects[3] = new RectangleF((cardW + gap) * 3f, y, cardW, cardH);

            DrawOverviewStatCard(g, _cardRects[0], "Windows 系统缓存", JunkItem.FormatBytes(_winBytes),
                string.Format("{0} 项 · 安全可删", _winCount), "包含 Temp、更新缓存、着色器与转储", pal.SuccessDot, MacIconKind.JunkCache, _hoverCard == 0, scale, pal);

            DrawOverviewStatCard(g, _cardRects[1], "浏览器与开发缓存", JunkItem.FormatBytes(_appBytes),
                string.Format("{0} 项 · 保护书签密码", _appCount), "Edge / Chrome、开发及桌面软件缓存", pal.Accent, MacIconKind.JunkBrowser, _hoverCard == 1, scale, pal);

            DrawOverviewStatCard(g, _cardRects[2], "软件孤儿与注册表残留", JunkItem.FormatBytes(_folderBytes),
                string.Format("目录 {0} 项 · 注册表 {1} 项", _folderCount, _regCount),
                "含 AppData 孤儿目录、空目录与失效注册表", pal.WarningAmber, MacIconKind.JunkFolder, _hoverCard == 2, scale, pal);

            DrawOverviewStatCard(g, _cardRects[3], "大体积与软件资产", JunkItem.FormatBytes(_largeBytes),
                string.Format("大文件 {0} 项 · 软件 {1} 款", _largeCount, _softCount),
                _orphanCount > 0 ? string.Format("发现 {0} 个失效软件残留可清理", _orphanCount) : "点击进入大文件清理",
                _orphanCount > 0 ? pal.Danger : pal.SuccessDot, MacIconKind.JunkStorage, _hoverCard == 3, scale, pal);

            RectangleF actionCard = new RectangleF(0, y + cardH + 18f * scale, ClientSize.Width - 2f, 118f * scale);
            DesignTokens.DrawGlassCard(g, actionCard, 10f * scale, pal, false);
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(g, "快捷维护工作流", DesignTokens.FontSection, pal.TextPrimary,
                    new RectangleF(20f * scale, actionCard.Y + 14f * scale, 300f * scale, 22f * scale), lsf);
                DesignTokens.DrawText(g, "建议优先清理「安全可删」系统缓存；卸载未知程序或处理「建议复核 / 高风险」项目前请先核对右侧影响说明。",
                    DesignTokens.FontSecondary, pal.TextSecondary,
                    new RectangleF(20f * scale, actionCard.Y + 38f * scale, Math.Max(120, ClientSize.Width - 40f * scale), 20f * scale), lsf);
            }
        }

        private static void DrawOverviewStatCard(
            Graphics g, RectangleF r, string title, string metric, string subBadge, string desc,
            Color accent, MacIconKind icon, bool hovered, float scale, ThemePalette pal)
        {
            DesignTokens.DrawGlassCard(g, r, 10f * scale, pal, hovered);
            float pad = 16f * scale;
            float iconSz = 18f * scale;
            VectorIcons.Draw(g, icon, new RectangleF(r.X + pad, r.Y + pad, iconSz, iconSz), accent, 1.6f * scale);

            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                DesignTokens.DrawText(g, title, DesignTokens.FontBodyBold, pal.TextPrimary,
                    new RectangleF(r.X + pad + iconSz + 8f * scale, r.Y + pad - 2f, r.Width - pad * 2f - iconSz - 8f * scale, 22f * scale), lsf);

                DesignTokens.DrawText(g, metric, DesignTokens.FontHeroMetric, accent,
                    new RectangleF(r.X + pad, r.Y + 48f * scale, r.Width - pad * 2f, 34f * scale), lsf);

                DesignTokens.DrawText(g, subBadge, DesignTokens.FontCaptionBold, pal.TextPrimary,
                    new RectangleF(r.X + pad, r.Y + 88f * scale, r.Width - pad * 2f, 18f * scale), lsf);

                float descW = hovered ? Math.Max(60f, r.Width - pad * 2f - 76f * scale) : (r.Width - pad * 2f);
                DesignTokens.DrawText(g, desc, DesignTokens.FontCaption, pal.TextSecondary,
                    new RectangleF(r.X + pad, r.Y + 112f * scale, descW, 22f * scale), lsf);

                if (hovered)
                {
                    DesignTokens.DrawText(g, "进入清理 →", DesignTokens.FontCaptionBold, pal.Accent,
                        new RectangleF(r.Right - pad - 74f * scale, r.Y + 112f * scale, 74f * scale, 22f * scale), rsf);
                }
            }
        }
    }

    internal class FluentSettingsView : Panel
    {
        private const string RepoUrl = "https://github.com/l1011186781-commits/rubbish-T";

        private ScanConfig _config;
        private readonly MacCardPanel _cardPolicy;
        private readonly MacCardPanel _cardWhitelist;
        private readonly MacCardPanel _cardAbout;

        private readonly IosToggleSwitch _swHidden;
        private readonly IosToggleSwitch _swStoreSystem;
        private readonly IosToggleSwitch _swPortable;
        private readonly IosToggleSwitch _swWinGet;
        private readonly IosToggleSwitch _swSizes;
        private readonly IosToggleSwitch _swJunkFolders;
        private readonly IosToggleSwitch _swJunkRegistry;
        private readonly IosToggleSwitch _swJunkInstallers;
        private readonly MacSegmentedControl _segThreshold;

        private readonly ListBox _lstWhitelist;
        private readonly MacButton _btnAddWhite;
        private readonly MacButton _btnRemoveWhite;
        private readonly LinkLabel _lnkRepo;
        private readonly MacButton _btnOpenRepo;
        private readonly MacButton _btnSaveAndRescan;

        public event EventHandler SettingsSaved;

        public FluentSettingsView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            _cardPolicy = new MacCardPanel { CornerRadius = 10, DrawShadow = false };
            Controls.Add(_cardPolicy);

            _cardWhitelist = new MacCardPanel { CornerRadius = 10, DrawShadow = false };
            Controls.Add(_cardWhitelist);

            _cardAbout = new MacCardPanel { CornerRadius = 10, DrawShadow = false };
            Controls.Add(_cardAbout);

            _swHidden = AddToggle(_cardPolicy, "包含隐藏与系统组件（SystemComponent=1 / 补丁）");
            _swStoreSystem = AddToggle(_cardPolicy, "包含 Windows 内置 SystemApps 与运行框架");
            _swPortable = AddToggle(_cardPolicy, "扫描绿色/便携版及快捷方式指向软件");
            _swWinGet = AddToggle(_cardPolicy, "调用 WinGet 补充扫描（如已安装 winget）");
            _swSizes = AddToggle(_cardPolicy, "自动估算注册表缺失占用体积的安装目录大小");
            _swJunkFolders = AddToggle(_cardPolicy, "垃圾扫描：检测孤儿残留目录（AppData / Program Files）与空文件夹");
            _swJunkRegistry = AddToggle(_cardPolicy, "垃圾扫描：检测无效卸载项、App Paths 与软件遗留注册表");
            _swJunkInstallers = AddToggle(_cardPolicy, "垃圾扫描：检测下载/桌面中的旧安装包");

            _segThreshold = new MacSegmentedControl();
            _segThreshold.SetSegments(new string[] { "20 MB", "50 MB", "100 MB", "200 MB" }, 1);
            _cardPolicy.Controls.Add(_segThreshold);

            _lstWhitelist = new ListBox();
            _lstWhitelist.BorderStyle = BorderStyle.FixedSingle;
            _lstWhitelist.HorizontalScrollbar = true;
            _cardWhitelist.Controls.Add(_lstWhitelist);

            _btnAddWhite = new MacButton { Text = "添加白名单目录", Variant = MacButtonVariant.Secondary, IconKind = MacIconKind.Folder, CornerRadius = 7 };
            _btnAddWhite.Click += OnAddWhitelist;
            _cardWhitelist.Controls.Add(_btnAddWhite);

            _btnRemoveWhite = new MacButton { Text = "移除选中", Variant = MacButtonVariant.Destructive, IconKind = MacIconKind.Trash, CornerRadius = 7 };
            _btnRemoveWhite.Click += OnRemoveWhitelist;
            _cardWhitelist.Controls.Add(_btnRemoveWhite);

            _lnkRepo = new LinkLabel { Text = RepoUrl, LinkBehavior = LinkBehavior.HoverUnderline };
            _lnkRepo.LinkClicked += delegate { OpenRepoUrl(); };
            _cardAbout.Controls.Add(_lnkRepo);

            _btnOpenRepo = new MacButton { Text = "打开 GitHub", Variant = MacButtonVariant.Secondary, CornerRadius = 7 };
            _btnOpenRepo.Click += delegate { OpenRepoUrl(); };
            _cardAbout.Controls.Add(_btnOpenRepo);

            _btnSaveAndRescan = new MacButton { Text = "保存设置并应用", Variant = MacButtonVariant.Primary, IconKind = MacIconKind.Check, CornerRadius = 8 };
            _btnSaveAndRescan.Click += OnSaveClick;
            Controls.Add(_btnSaveAndRescan);

            _cardPolicy.Paint += OnPolicyPaint;
            _cardWhitelist.Paint += OnWhitelistPaint;
            _cardAbout.Paint += OnAboutPaint;
            ApplyTheme();
        }

        private static IosToggleSwitch AddToggle(Control parent, string text)
        {
            IosToggleSwitch sw = new IosToggleSwitch();
            sw.Text = text;
            sw.Font = DesignTokens.CreateSecondaryFont(false);
            parent.Controls.Add(sw);
            return sw;
        }

        public void LoadConfig(ScanConfig cfg)
        {
            _config = cfg ?? new ScanConfig();
            _swHidden.SetInitialChecked(_config.IncludeHiddenAndSystem);
            _swStoreSystem.SetInitialChecked(_config.IncludeStoreSystemApps);
            _swPortable.SetInitialChecked(_config.ScanPortableApps);
            _swWinGet.SetInitialChecked(_config.ScanWinGet);
            _swSizes.SetInitialChecked(_config.ComputeMissingSizes);
            _swJunkFolders.SetInitialChecked(_config.JunkScanEmptyAndOrphanFolders);
            _swJunkRegistry.SetInitialChecked(_config.JunkScanOrphanRegistry);
            _swJunkInstallers.SetInitialChecked(_config.JunkIncludeDownloadsInstallers);

            int idx = 1;
            if (_config.JunkLargeFileThresholdMB <= 20) idx = 0;
            else if (_config.JunkLargeFileThresholdMB <= 50) idx = 1;
            else if (_config.JunkLargeFileThresholdMB <= 100) idx = 2;
            else idx = 3;
            _segThreshold.SetSegments(new string[] { "20 MB", "50 MB", "100 MB", "200 MB" }, idx);

            _lstWhitelist.Items.Clear();
            if (_config.JunkWhitelist != null)
            {
                foreach (string w in _config.JunkWhitelist)
                    _lstWhitelist.Items.Add(w);
            }
            ApplyTheme();
            LayoutAll();
        }

        public void ApplyTheme()
        {
            ThemePalette pal = DesignTokens.Current;
            BackColor = pal.WorkspaceBg;
            _lstWhitelist.BackColor = pal.SubtleCardBg;
            _lstWhitelist.ForeColor = pal.TextPrimary;
            _lstWhitelist.Font = DesignTokens.CreateSecondaryFont(false);

            _lnkRepo.BackColor = pal.CardBg;
            _lnkRepo.LinkColor = pal.Accent;
            _lnkRepo.ActiveLinkColor = pal.AccentHover;
            _lnkRepo.VisitedLinkColor = pal.Accent;
            _lnkRepo.Font = DesignTokens.CreateSecondaryFont(false);

            _btnAddWhite.CustomSurfaceColor = pal.CardBg;
            _btnRemoveWhite.CustomSurfaceColor = pal.CardBg;
            _btnOpenRepo.CustomSurfaceColor = pal.CardBg;
            _btnSaveAndRescan.CustomSurfaceColor = pal.WorkspaceBg;
            Invalidate(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
        }

        private void LayoutAll()
        {
            float scale = DesignTokens.GetDpiScale(this);
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w < 200 || h < 200) return;

            int gap = DesignTokens.Scale(scale, 14);
            int bottomBarH = DesignTokens.Scale(scale, 52);
            int cardH = Math.Max(260, h - bottomBarH);
            int leftW = (int)(w * 0.52f);
            int rightW = Math.Max(240, w - leftW - gap);

            _cardPolicy.SetBounds(0, 0, leftW, cardH);

            int aboutH = DesignTokens.Scale(scale, 94);
            int whiteH = Math.Max(140, cardH - aboutH - gap);
            _cardWhitelist.SetBounds(leftW + gap, 0, rightW, whiteH);
            _cardAbout.SetBounds(leftW + gap, whiteH + gap, rightW, aboutH);

            int pad = DesignTokens.Scale(scale, 18);
            int y = DesignTokens.Scale(scale, 48);
            int step = DesignTokens.Scale(scale, 34);
            int swW = Math.Max(160, _cardPolicy.ClientSize.Width - pad * 2);
            IosToggleSwitch[] sws = new IosToggleSwitch[]
            {
                _swHidden, _swStoreSystem, _swPortable, _swWinGet, _swSizes, _swJunkFolders, _swJunkRegistry, _swJunkInstallers
            };
            for (int i = 0; i < sws.Length; i++)
            {
                sws[i].SetBounds(pad, y + i * step, swW, DesignTokens.Scale(scale, 28));
            }
            int thY = y + sws.Length * step + DesignTokens.Scale(scale, 26);
            _segThreshold.SetBounds(pad, Math.Min(_cardPolicy.ClientSize.Height - DesignTokens.Scale(scale, 40), thY),
                Math.Min(DesignTokens.Scale(scale, 320), swW), DesignTokens.Scale(scale, 28));

            int wbW = DesignTokens.Scale(scale, 126);
            int listW = Math.Max(120, _cardWhitelist.ClientSize.Width - pad * 2 - wbW - DesignTokens.Scale(scale, 10));
            int listTop = DesignTokens.Scale(scale, 64);
            int listH = Math.Max(80, _cardWhitelist.ClientSize.Height - listTop - pad);
            _lstWhitelist.SetBounds(pad, listTop, listW, listH);
            _btnAddWhite.SetBounds(pad + listW + DesignTokens.Scale(scale, 10), listTop, wbW, DesignTokens.Scale(scale, 34));
            _btnRemoveWhite.SetBounds(pad + listW + DesignTokens.Scale(scale, 10), listTop + DesignTokens.Scale(scale, 42), wbW, DesignTokens.Scale(scale, 34));

            int openW = DesignTokens.Scale(scale, 112);
            _btnOpenRepo.SetBounds(Math.Max(pad, _cardAbout.ClientSize.Width - pad - openW), DesignTokens.Scale(scale, 44), openW, DesignTokens.Scale(scale, 32));
            _lnkRepo.SetBounds(pad, DesignTokens.Scale(scale, 50), Math.Max(100, _btnOpenRepo.Left - pad - 10), DesignTokens.Scale(scale, 22));

            int saveW = DesignTokens.Scale(scale, 160);
            int saveH = DesignTokens.Scale(scale, 38);
            _btnSaveAndRescan.SetBounds(Math.Max(0, w - saveW), cardH + DesignTokens.Scale(scale, 10), saveW, saveH);
        }

        private void OnPolicyPaint(object sender, PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(_cardPolicy);
            float pad = 18f * scale;
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(e.Graphics, "扫描引擎与清理策略", DesignTokens.FontSection, pal.TextPrimary,
                    new RectangleF(pad, 14f * scale, _cardPolicy.ClientSize.Width - pad * 2, 24f * scale), lsf);
                DesignTokens.DrawText(e.Graphics, "大体积文件识别阈值：", DesignTokens.FontCaption, pal.TextSecondary,
                    new RectangleF(pad, _segThreshold.Top - 20f * scale, 220f * scale, 18f * scale), lsf);
            }
        }

        private void OnWhitelistPaint(object sender, PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(_cardWhitelist);
            float pad = 18f * scale;
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(e.Graphics, "清理白名单（永久保护跳过）", DesignTokens.FontSection, pal.TextPrimary,
                    new RectangleF(pad, 14f * scale, _cardWhitelist.ClientSize.Width - pad * 2, 24f * scale), lsf);
                DesignTokens.DrawText(e.Graphics, "添加后，垃圾扫描将自动忽略以下目录及子目录内的所有文件", DesignTokens.FontCaption, pal.TextSecondary,
                    new RectangleF(pad, 38f * scale, _cardWhitelist.ClientSize.Width - pad * 2, 18f * scale), lsf);
            }
        }

        private void OnAboutPaint(object sender, PaintEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            float scale = DesignTokens.GetDpiScale(_cardAbout);
            float pad = 18f * scale;
            using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                DesignTokens.DrawText(e.Graphics, "项目开源地址 (GitHub)", DesignTokens.FontSection, pal.TextPrimary,
                    new RectangleF(pad, 14f * scale, _cardAbout.ClientSize.Width - pad * 2, 22f * scale), lsf);
            }
        }

        private void OnAddWhitelist(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择需要永久排除保护、绝不参与垃圾清理的文件夹";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string norm = PathHelper.NormalizePath(dlg.SelectedPath);
                    if (!string.IsNullOrEmpty(norm) && Directory.Exists(norm))
                    {
                        foreach (object it in _lstWhitelist.Items)
                        {
                            if (string.Equals(it.ToString(), norm, StringComparison.OrdinalIgnoreCase))
                                return;
                        }
                        _lstWhitelist.Items.Add(norm);
                    }
                }
            }
        }

        private void OnRemoveWhitelist(object sender, EventArgs e)
        {
            if (_lstWhitelist.SelectedIndex >= 0)
                _lstWhitelist.Items.RemoveAt(_lstWhitelist.SelectedIndex);
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_config == null) _config = new ScanConfig();
            _config.IncludeHiddenAndSystem = _swHidden.Checked;
            _config.IncludeStoreSystemApps = _swStoreSystem.Checked;
            _config.ScanPortableApps = _swPortable.Checked;
            _config.ScanWinGet = _swWinGet.Checked;
            _config.ComputeMissingSizes = _swSizes.Checked;
            _config.JunkScanEmptyAndOrphanFolders = _swJunkFolders.Checked;
            _config.JunkScanOrphanRegistry = _swJunkRegistry.Checked;
            _config.JunkIncludeDownloadsInstallers = _swJunkInstallers.Checked;

            int[] thVals = new int[] { 20, 50, 100, 200 };
            int idx = Math.Max(0, Math.Min(3, _segThreshold.SelectedIndex));
            _config.JunkLargeFileThresholdMB = thVals[idx];

            _config.JunkWhitelist = new List<string>();
            foreach (object it in _lstWhitelist.Items)
                _config.JunkWhitelist.Add(it.ToString());

            _config.Save();
            if (SettingsSaved != null)
                SettingsSaved(this, EventArgs.Empty);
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
    }
}
