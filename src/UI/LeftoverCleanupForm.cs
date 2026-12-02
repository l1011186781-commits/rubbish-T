using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OmniUninstaller
{
    public class LeftoverCleanupForm : Form
    {
        private readonly SoftwareItem _software;
        private readonly List<LeftoverItem> _leftovers;

        private MacCaptionButtons _captionBtns;
        private MacCardPanel _cardList;
        private ListView _listView;
        private IosToggleSwitch _swRecycleBin;
        private IosToggleSwitch _swBackupReg;
        private MacButton _btnSelectAll;
        private MacButton _btnSelectNone;
        private MacButton _btnExecute;
        private MacButton _btnClose;

        public bool DidCleanAny { get; private set; }

        public LeftoverCleanupForm(SoftwareItem software, List<LeftoverItem> leftovers)
        {
            _software = software;
            _leftovers = leftovers;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            InitializeComponent();
            PopulateItems();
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
                VectorIcons.Draw(e.Graphics, MacIconKind.SparkClean, new RectangleF(16 * scale, 13 * scale, iconSz, iconSz), pal.Danger, 1.55f * scale);
                string title = "残留扫描与强力清理 - " + (_software != null ? _software.Name : "");
                DesignTokens.DrawText(e.Graphics, title, tf, pal.TextPrimary, new RectangleF(38 * scale, 6 * scale, ClientSize.Width - 140 * scale, 28 * scale), sf);
            }
        }

        private void InitializeComponent()
        {
            ThemePalette pal = DesignTokens.Current;
            Text = "残留扫描与强力清理 - " + (_software != null ? _software.Name : "");
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(780, 524);
            MinimumSize = new Size(640, 440);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = DesignTokens.CreateBodyFont(false);
            BackColor = pal.WindowBg;
            ForeColor = pal.TextPrimary;

            _captionBtns = new MacCaptionButtons();
            _captionBtns.ShowMinMax = true;
            _captionBtns.Size = new Size(92, 34);
            _captionBtns.Location = new Point(ClientSize.Width - 98, 4);
            _captionBtns.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_captionBtns);

            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 42)
                    NativeMethods.BeginWindowDrag(Handle);
            };

            Label lblTip = new Label();
            lblTip.Text = "请核对以下检测到的程序目录、数据目录、快捷方式及注册表项。默认不勾选 AppData 数据目录，以防误删个人配置。";
            lblTip.Font = DesignTokens.CreateCaptionFont(false);
            lblTip.ForeColor = pal.TextSecondary;
            lblTip.BackColor = pal.WindowBg;
            lblTip.Location = new Point(16, 42);
            lblTip.Size = new Size(748, 22);
            lblTip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(lblTip);

            _cardList = new MacCardPanel();
            _cardList.CornerRadius = 10;
            _cardList.Location = new Point(14, 68);
            _cardList.Size = new Size(752, 332);
            _cardList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_cardList);

            _listView = new ListView();
            _listView.Location = new Point(6, 6);
            _listView.Size = new Size(740, 320);
            _listView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _listView.View = View.Details;
            _listView.CheckBoxes = true;
            _listView.FullRowSelect = true;
            _listView.BorderStyle = BorderStyle.None;
            _listView.BackColor = pal.CardBg;
            _listView.ForeColor = pal.TextPrimary;
            _listView.OwnerDraw = true;
            _listView.DrawColumnHeader += OnDrawColumnHeader;
            _listView.DrawItem += delegate { };
            _listView.DrawSubItem += OnDrawSubItem;
            _listView.Columns.Add("类型", 124);
            _listView.Columns.Add("路径", 410);
            _listView.Columns.Add("说明", 200);
            _listView.Resize += delegate
            {
                if (_listView.Columns.Count == 3 && _listView.ClientSize.Width > 540)
                    _listView.Columns[2].Width = _listView.ClientSize.Width - _listView.Columns[0].Width - _listView.Columns[1].Width;
            };
            _cardList.Controls.Add(_listView);

            _swRecycleBin = new IosToggleSwitch();
            _swRecycleBin.Text = "文件与文件夹移入回收站（安全可恢复）";
            _swRecycleBin.SetInitialChecked(true);
            _swRecycleBin.Font = DesignTokens.CreateSecondaryFont(false);
            _swRecycleBin.Location = new Point(16, 412);
            _swRecycleBin.Size = new Size(340, 26);
            _swRecycleBin.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(_swRecycleBin);

            _swBackupReg = new IosToggleSwitch();
            _swBackupReg.Text = "删除注册表前自动备份 .reg 文件";
            _swBackupReg.SetInitialChecked(true);
            _swBackupReg.Font = DesignTokens.CreateSecondaryFont(false);
            _swBackupReg.Location = new Point(386, 412);
            _swBackupReg.Size = new Size(320, 26);
            _swBackupReg.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(_swBackupReg);

            _btnSelectAll = new MacButton();
            _btnSelectAll.Text = "全选";
            _btnSelectAll.Variant = MacButtonVariant.Secondary;
            _btnSelectAll.CornerRadius = 7;
            _btnSelectAll.Font = DesignTokens.CreateSecondaryFont(false);
            _btnSelectAll.Location = new Point(14, 474);
            _btnSelectAll.Size = new Size(78, 32);
            _btnSelectAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _btnSelectAll.Click += delegate { SetAllChecked(true); };
            Controls.Add(_btnSelectAll);

            _btnSelectNone = new MacButton();
            _btnSelectNone.Text = "全不选";
            _btnSelectNone.Variant = MacButtonVariant.Secondary;
            _btnSelectNone.CornerRadius = 7;
            _btnSelectNone.Font = DesignTokens.CreateSecondaryFont(false);
            _btnSelectNone.Location = new Point(98, 474);
            _btnSelectNone.Size = new Size(84, 32);
            _btnSelectNone.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _btnSelectNone.Click += delegate { SetAllChecked(false); };
            Controls.Add(_btnSelectNone);

            _btnExecute = new MacButton();
            _btnExecute.Text = "清理勾选项";
            _btnExecute.Variant = MacButtonVariant.Destructive;
            _btnExecute.IconKind = MacIconKind.SparkClean;
            _btnExecute.CornerRadius = 8;
            _btnExecute.Font = DesignTokens.CreateBodyFont(true);
            _btnExecute.Location = new Point(536, 472);
            _btnExecute.Size = new Size(132, 34);
            _btnExecute.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _btnExecute.Click += OnExecuteClean;
            Controls.Add(_btnExecute);

            _btnClose = new MacButton();
            _btnClose.Text = "关闭";
            _btnClose.Variant = MacButtonVariant.Secondary;
            _btnClose.CornerRadius = 8;
            _btnClose.Font = DesignTokens.CreateBodyFont(false);
            _btnClose.Location = new Point(674, 472);
            _btnClose.Size = new Size(92, 34);
            _btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _btnClose.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(_btnClose);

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

        private void OnDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            using (SolidBrush bg = new SolidBrush(pal.TableHeaderBg))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }
            using (Pen div = new Pen(pal.Hairline, 1f))
            {
                e.Graphics.DrawLine(div, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
            using (Font f = DesignTokens.CreateCaptionFont(true))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
            {
                RectangleF tr = new RectangleF(e.Bounds.X + 8, e.Bounds.Y, Math.Max(4, e.Bounds.Width - 12), e.Bounds.Height);
                DesignTokens.DrawText(e.Graphics, e.Header.Text, f, pal.TextSecondary, tr, sf);
            }
        }

        private void OnDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            ThemePalette pal = DesignTokens.Current;
            bool selected = (e.ItemState & ListViewItemStates.Selected) != 0;
            Color rowBg = selected ? pal.TableRowSelected : pal.CardBg;
            using (SolidBrush bg = new SolidBrush(rowBg))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }
            using (Pen div = new Pen(pal.Hairline, 1f))
            {
                e.Graphics.DrawLine(div, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            float textLeft = e.Bounds.X + 8;
            if (e.ColumnIndex == 0)
            {
                float boxSz = 14f;
                RectangleF box = new RectangleF(e.Bounds.X + 6, e.Bounds.Y + (e.Bounds.Height - boxSz) / 2f, boxSz, boxSz);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath bp = DesignTokens.CreateRoundedRect(box, 4f))
                using (SolidBrush fb = new SolidBrush(e.Item.Checked ? pal.Accent : pal.SubtleCardBg))
                using (Pen pb = new Pen(e.Item.Checked ? pal.Accent : pal.StrongHairline, 1f))
                {
                    e.Graphics.FillPath(fb, bp);
                    e.Graphics.DrawPath(pb, bp);
                }
                if (e.Item.Checked)
                {
                    using (Pen p = new Pen(Color.White, 1.6f))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        e.Graphics.DrawLines(p, new PointF[]
                        {
                            new PointF(box.X + 3f, box.Y + 7f),
                            new PointF(box.X + 6f, box.Y + 10.5f),
                            new PointF(box.X + 11f, box.Y + 4f)
                        });
                    }
                }
                textLeft = box.Right + 8;
            }

            using (Font f = DesignTokens.CreateCaptionFont(e.ColumnIndex == 0))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap })
            {
                RectangleF tr = new RectangleF(textLeft, e.Bounds.Y, Math.Max(4, e.Bounds.Right - textLeft - 6), e.Bounds.Height);
                Color tc = e.ColumnIndex == 0 ? pal.TextPrimary : pal.TextSecondary;
                DesignTokens.DrawText(e.Graphics, e.SubItem.Text, f, tc, tr, sf);
            }
        }

        private void PopulateItems()
        {
            _listView.Items.Clear();
            foreach (LeftoverItem it in _leftovers)
            {
                ListViewItem lvi = new ListViewItem(it.GetKindLabel());
                string dispPath = it.Kind == LeftoverType.RegistryValue && !string.IsNullOrEmpty(it.ValueName)
                    ? (it.Path + "  [" + it.ValueName + "]")
                    : it.Path;
                lvi.SubItems.Add(dispPath);
                string note = it.Reason;
                if (it.SizeBytes > 0)
                    note = note + string.Format(" ({0:F1} MB)", it.SizeBytes / (1024.0 * 1024.0));
                lvi.SubItems.Add(note);
                lvi.Checked = it.SelectedByDefault;
                lvi.Tag = it;
                _listView.Items.Add(lvi);
            }
        }

        private void SetAllChecked(bool state)
        {
            foreach (ListViewItem lvi in _listView.Items)
                lvi.Checked = state;
        }

        private void OnExecuteClean(object sender, EventArgs e)
        {
            List<LeftoverItem> selected = new List<LeftoverItem>();
            foreach (ListViewItem lvi in _listView.Items)
            {
                if (lvi.Checked && lvi.Tag is LeftoverItem)
                    selected.Add((LeftoverItem)lvi.Tag);
            }

            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请至少勾选一项要清理的内容。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                string.Format("确定要清理选中的 {0} 项痕迹吗？\n删除方式: {1}",
                    selected.Count,
                    _swRecycleBin.Checked ? "移至回收站" : "永久删除"),
                "确认强力清理",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
                return;

            string backupPath;
            List<string> errors;
            LeftoverScanner.CleanLeftovers(selected, _swRecycleBin.Checked, _swBackupReg.Checked, out backupPath, out errors);
            DidCleanAny = true;

            if (errors.Count == 0)
            {
                string msg = "已清理完成所选残留项。";
                if (!string.IsNullOrEmpty(backupPath))
                    msg += "\n注册表备份已保存至:\n" + backupPath;
                MessageBox.Show(this, msg, "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                MessageBox.Show(
                    this,
                    "部分项目未能清理（可能正在运行或需要管理员权限）：\n\n" + string.Join("\n", errors.ToArray()),
                    "部分清理完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                DialogResult = DialogResult.OK;
                Close();
            }
        }
    }
}
