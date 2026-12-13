// ModernUi.cs - Windows 11 Dark Dashboard theme, custom double-buffered controls & DWM dark titlebar
// C# 5 compatible (.NET Framework 4.x csc.exe), zero NuGet, zero CS1690 public primitive fields on Controls.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal static class DarkTheme
    {
        public static readonly Color Bg = Color.FromArgb(15, 23, 42);          // #0F172A
        public static readonly Color HeaderBg = Color.FromArgb(17, 26, 46);    // #111A2E
        public static readonly Color SidebarBg = Color.FromArgb(20, 29, 47);   // #141D2F
        public static readonly Color CardBg = Color.FromArgb(26, 36, 56);      // #1A2438
        public static readonly Color CardBorder = Color.FromArgb(42, 55, 82);  // #2A3752
        public static readonly Color InputBg = Color.FromArgb(17, 24, 39);     // #111827
        public static readonly Color HoverBg = Color.FromArgb(35, 48, 74);     // #23304A
        public static readonly Color Accent = Color.FromArgb(59, 130, 246);    // #3B82F6
        public static readonly Color AccentHover = Color.FromArgb(37, 99, 235);// #2563EB
        public static readonly Color Success = Color.FromArgb(16, 185, 129);   // #10B981
        public static readonly Color Danger = Color.FromArgb(239, 68, 68);     // #EF4444
        public static readonly Color Warning = Color.FromArgb(245, 158, 11);   // #F59E0B
        public static readonly Color Text = Color.FromArgb(241, 245, 249);     // #F1F5F9
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);    // #94A3B8
        public static readonly Color SoftSuccessBg = Color.FromArgb(16, 55, 46);
        public static readonly Color SoftDangerBg = Color.FromArgb(64, 28, 36);
        public static readonly Color SoftWarnBg = Color.FromArgb(62, 46, 20);
        public static readonly Color SoftNeutralBg = Color.FromArgb(32, 44, 68);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int dark = 1;
                // Windows 11 / Win10 20H1+: attr 20; earlier Win10 builds: attr 19
                if (DwmSetWindowAttribute(form.Handle, 20, ref dark, 4) != 0)
                    DwmSetWindowAttribute(form.Handle, 19, ref dark, 4);

                int captionColor = ToColorRef(HeaderBg);
                DwmSetWindowAttribute(form.Handle, 35, ref captionColor, 4);

                int borderColor = ToColorRef(CardBorder);
                DwmSetWindowAttribute(form.Handle, 34, ref borderColor, 4);
            }
            catch { }
        }

        static int ToColorRef(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }

        public static GraphicsPath CreateRoundRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0 || rect.Width <= 0 || rect.Height <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            Rectangle arc = new Rectangle(rect.X, rect.Y, d, d);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = rect.X;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal enum DarkButtonKind
    {
        Primary = 0,
        Secondary = 1,
        Danger = 2,
        Ghost = 3
    }

    internal sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    internal sealed class DarkCard : Panel
    {
        int radius = 10;
        Color fillColor = DarkTheme.CardBg;
        Color borderColor = DarkTheme.CardBorder;

        public DarkCard()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }

        public int CornerRadius { get { return radius; } set { radius = value; Invalidate(); } }
        public Color FillColor { get { return fillColor; } set { fillColor = value; Invalidate(); } }
        public Color BorderColor { get { return borderColor; } set { borderColor = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = DarkTheme.CreateRoundRect(rect, radius))
            using (SolidBrush fill = new SolidBrush(fillColor))
            using (Pen pen = new Pen(borderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class PillBadge : Control
    {
        Color pillBg = DarkTheme.SoftNeutralBg;
        Color pillFg = DarkTheme.Text;
        Color dotColor = DarkTheme.Success;
        bool showDot = true;

        public PillBadge()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
            Size = new Size(120, 26);
        }

        public Color PillBg { get { return pillBg; } set { pillBg = value; Invalidate(); } }
        public Color PillFg { get { return pillFg; } set { pillFg = value; Invalidate(); } }
        public Color DotColor { get { return dotColor; } set { dotColor = value; Invalidate(); } }
        public bool ShowDot { get { return showDot; } set { showDot = value; Invalidate(); } }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = DarkTheme.CreateRoundRect(rect, Height / 2))
            using (SolidBrush bg = new SolidBrush(pillBg))
            {
                e.Graphics.FillPath(bg, path);
            }

            int textLeft = 10;
            if (showDot)
            {
                int dotSize = 8;
                int dy = (Height - dotSize) / 2;
                using (SolidBrush db = new SolidBrush(dotColor))
                {
                    e.Graphics.FillEllipse(db, 10, dy, dotSize, dotSize);
                }
                textLeft = 22;
            }

            Rectangle textRect = new Rectangle(textLeft, 0, Math.Max(4, Width - textLeft - 8), Height);
            TextRenderer.DrawText(
                e.Graphics,
                Text ?? "",
                Font,
                textRect,
                pillFg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class SidebarButton : Control
    {
        bool selected;
        bool hovered;
        string glyphText = "";

        public SidebarButton()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Size = new Size(160, 42);
            BackColor = DarkTheme.SidebarBg;
            ForeColor = DarkTheme.Muted;
        }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        public string GlyphText
        {
            get { return glyphText; }
            set { glyphText = value ?? ""; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(DarkTheme.SidebarBg);

            Rectangle pill = new Rectangle(8, 2, Width - 16, Height - 4);
            if (selected || hovered)
            {
                Color bg = selected ? DarkTheme.HoverBg : Color.FromArgb(26, 37, 58);
                using (GraphicsPath path = DarkTheme.CreateRoundRect(pill, 8))
                using (SolidBrush b = new SolidBrush(bg))
                {
                    g.FillPath(b, path);
                }
            }

            if (selected)
            {
                using (GraphicsPath bar = DarkTheme.CreateRoundRect(new Rectangle(8, 9, 4, Height - 18), 2))
                using (SolidBrush acc = new SolidBrush(DarkTheme.Accent))
                {
                    g.FillPath(acc, bar);
                }
            }

            Color fg = selected ? DarkTheme.Text : (hovered ? DarkTheme.Text : DarkTheme.Muted);
            int textX = 20;
            if (!string.IsNullOrEmpty(glyphText))
            {
                Rectangle gr = new Rectangle(18, 0, 22, Height);
                TextRenderer.DrawText(g, glyphText, Font, gr, selected ? DarkTheme.Accent : fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                textX = 42;
            }
            Rectangle tr = new Rectangle(textX, 0, Math.Max(4, Width - textX - 12), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, tr, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class DarkButton : Button
    {
        DarkButtonKind kind = DarkButtonKind.Secondary;
        bool hovered;

        public DarkButton()
        {
            DoubleBuffered = true;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            ApplyPalette();
        }

        public DarkButtonKind Kind
        {
            get { return kind; }
            set { kind = value; ApplyPalette(); }
        }

        void ApplyPalette()
        {
            if (!Enabled)
            {
                BackColor = Color.FromArgb(30, 41, 59);
                ForeColor = Color.FromArgb(100, 116, 139);
                FlatAppearance.BorderColor = DarkTheme.CardBorder;
                FlatAppearance.BorderSize = 1;
                return;
            }

            switch (kind)
            {
                case DarkButtonKind.Primary:
                    BackColor = hovered ? DarkTheme.AccentHover : DarkTheme.Accent;
                    ForeColor = Color.White;
                    FlatAppearance.BorderColor = hovered ? DarkTheme.AccentHover : DarkTheme.Accent;
                    FlatAppearance.BorderSize = 1;
                    break;
                case DarkButtonKind.Danger:
                    BackColor = hovered ? Color.FromArgb(185, 28, 28) : Color.FromArgb(127, 29, 29);
                    ForeColor = Color.FromArgb(254, 226, 226);
                    FlatAppearance.BorderColor = DarkTheme.Danger;
                    FlatAppearance.BorderSize = 1;
                    break;
                case DarkButtonKind.Ghost:
                    BackColor = hovered ? DarkTheme.HoverBg : DarkTheme.HeaderBg;
                    ForeColor = DarkTheme.Text;
                    FlatAppearance.BorderColor = DarkTheme.CardBorder;
                    FlatAppearance.BorderSize = 1;
                    break;
                default:
                    BackColor = hovered ? DarkTheme.HoverBg : Color.FromArgb(30, 41, 64);
                    ForeColor = DarkTheme.Text;
                    FlatAppearance.BorderColor = DarkTheme.CardBorder;
                    FlatAppearance.BorderSize = 1;
                    break;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; ApplyPalette(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; ApplyPalette(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); ApplyPalette(); }
    }

    internal sealed class DarkComboBox : ComboBox
    {
        const int WM_PAINT = 0x000F;

        public DarkComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = DarkTheme.InputBg;
            ForeColor = DarkTheme.Text;
            ItemHeight = 22;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color bg = sel ? DarkTheme.AccentHover : DarkTheme.InputBg;
            using (SolidBrush b = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(b, e.Bounds);
            }
            string txt = Convert.ToString(Items[e.Index]);
            Rectangle tr = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(4, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, txt, Font, tr, DarkTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT)
            {
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
                    using (Pen border = new Pen(Focused ? DarkTheme.Accent : DarkTheme.CardBorder, 1f))
                    {
                        g.DrawRectangle(border, box);
                    }
                    // Paint crisp dark chevron button area on the right
                    Rectangle arrowBox = new Rectangle(Width - 22, 1, 21, Height - 2);
                    using (SolidBrush ab = new SolidBrush(DarkTheme.InputBg))
                    {
                        g.FillRectangle(ab, arrowBox);
                    }
                    int cx = Width - 12;
                    int cy = Height / 2;
                    Point[] tri = new Point[]
                    {
                        new Point(cx - 4, cy - 2),
                        new Point(cx + 4, cy - 2),
                        new Point(cx, cy + 3)
                    };
                    using (SolidBrush tb = new SolidBrush(Enabled ? DarkTheme.Muted : Color.FromArgb(71, 85, 105)))
                    {
                        g.FillPolygon(tb, tri);
                    }
                }
            }
        }
    }

    internal sealed class DarkTextBox : Panel
    {
        const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        readonly TextBox inner;
        string placeholderText = "";

        public DarkTextBox()
        {
            DoubleBuffered = true;
            BackColor = DarkTheme.InputBg;
            Padding = new Padding(8, 5, 8, 5);
            Size = new Size(200, 28);

            inner = new TextBox();
            inner.BorderStyle = BorderStyle.None;
            inner.BackColor = DarkTheme.InputBg;
            inner.ForeColor = DarkTheme.Text;
            inner.Dock = DockStyle.Fill;
            inner.GotFocus += delegate { Invalidate(); };
            inner.LostFocus += delegate { Invalidate(); };
            inner.TextChanged += delegate { OnTextChanged(EventArgs.Empty); };
            inner.HandleCreated += delegate { ApplyPlaceholder(); };
            Controls.Add(inner);

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        public override string Text
        {
            get { return inner.Text; }
            set { inner.Text = value ?? ""; }
        }

        public string PlaceholderText
        {
            get { return placeholderText; }
            set
            {
                placeholderText = value ?? "";
                ApplyPlaceholder();
            }
        }

        public bool UseSystemPasswordChar
        {
            get { return inner.UseSystemPasswordChar; }
            set { inner.UseSystemPasswordChar = value; }
        }

        public TextBox InnerTextBox { get { return inner; } }

        void ApplyPlaceholder()
        {
            try
            {
                if (inner != null && inner.IsHandleCreated)
                    SendMessage(inner.Handle, EM_SETCUEBANNER, (IntPtr)1, placeholderText);
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = DarkTheme.CreateRoundRect(rect, 6))
            using (SolidBrush bg = new SolidBrush(DarkTheme.InputBg))
            using (Pen pen = new Pen(inner.Focused ? DarkTheme.Accent : DarkTheme.CardBorder, 1f))
            {
                e.Graphics.FillPath(bg, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class AccountRowItem
    {
        public RobloxAccount Account;
        public string BadgeText;
        public int BadgeKind; // 0=neutral, 1=green, 2=amber, 3=red
        public string MetaText; // e.g. "420 MB • 12m"
    }

    internal sealed class DarkAccountListBox : ListBox
    {
        public event Action<int> ItemCheckToggled;

        public DarkAccountListBox()
        {
            DoubleBuffered = true;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 36;
            BorderStyle = BorderStyle.None;
            BackColor = DarkTheme.CardBg;
            ForeColor = DarkTheme.Text;
            IntegralHeight = false;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (SolidBrush bg = new SolidBrush(DarkTheme.CardBg))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                return;
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(DarkTheme.CardBg))
                e.Graphics.FillRectangle(bg, e.Bounds);

            AccountRowItem row = Items[e.Index] as AccountRowItem;
            if (row == null || row.Account == null) return;

            bool isSelected = (e.State & DrawItemState.Selected) != 0;
            Rectangle cardRect = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, Math.Max(10, e.Bounds.Width - 6), e.Bounds.Height - 4);
            using (GraphicsPath p = DarkTheme.CreateRoundRect(cardRect, 6))
            using (SolidBrush rowFill = new SolidBrush(isSelected ? DarkTheme.HoverBg : DarkTheme.InputBg))
            using (Pen rowBorder = new Pen(isSelected ? DarkTheme.Accent : DarkTheme.CardBorder, 1f))
            {
                e.Graphics.FillPath(rowFill, p);
                e.Graphics.DrawPath(rowBorder, p);
            }

            // Custom checkbox
            Rectangle chk = new Rectangle(cardRect.X + 10, cardRect.Y + (cardRect.Height - 16) / 2, 16, 16);
            using (GraphicsPath cp = DarkTheme.CreateRoundRect(chk, 4))
            {
                if (row.Account.Checked)
                {
                    using (SolidBrush cb = new SolidBrush(DarkTheme.Accent))
                        e.Graphics.FillPath(cb, cp);
                    using (Pen checkPen = new Pen(Color.White, 2f))
                    {
                        e.Graphics.DrawLine(checkPen, chk.X + 3, chk.Y + 8, chk.X + 6, chk.Y + 12);
                        e.Graphics.DrawLine(checkPen, chk.X + 6, chk.Y + 12, chk.X + 12, chk.Y + 4);
                    }
                }
                else
                {
                    using (Pen border = new Pen(DarkTheme.Muted, 1.4f))
                        e.Graphics.DrawPath(border, cp);
                }
            }

            // Status pill on the right
            int pillW = 92;
            Rectangle pill = new Rectangle(cardRect.Right - pillW - 8, cardRect.Y + (cardRect.Height - 22) / 2, pillW, 22);
            Color pillBg = DarkTheme.SoftNeutralBg;
            Color pillFg = DarkTheme.Muted;
            if (row.BadgeKind == 1) { pillBg = DarkTheme.SoftSuccessBg; pillFg = DarkTheme.Success; }
            else if (row.BadgeKind == 2) { pillBg = DarkTheme.SoftWarnBg; pillFg = DarkTheme.Warning; }
            else if (row.BadgeKind == 3) { pillBg = DarkTheme.SoftDangerBg; pillFg = DarkTheme.Danger; }

            using (GraphicsPath pp = DarkTheme.CreateRoundRect(pill, 11))
            using (SolidBrush pb = new SolidBrush(pillBg))
                e.Graphics.FillPath(pb, pp);

            using (Font pillFont = new Font(Font.FontFamily, 8.3f, FontStyle.Bold))
            {
                TextRenderer.DrawText(e.Graphics, row.BadgeText ?? "พร้อมเปิด", pillFont, pill, pillFg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            int rightEdge = pill.Left - 8;
            if (!string.IsNullOrEmpty(row.MetaText))
            {
                using (Font metaFont = new Font(Font.FontFamily, 8.2f))
                {
                    Size measured = TextRenderer.MeasureText(e.Graphics, row.MetaText, metaFont,
                        new Size(140, cardRect.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    int metaW = Math.Min(138, Math.Max(40, measured.Width + 2));
                    int metaX = Math.Max(chk.Right + 110, pill.Left - metaW - 8);
                    metaW = Math.Max(0, pill.Left - metaX - 8);
                    if (metaW >= 32)
                    {
                        Rectangle metaRect = new Rectangle(metaX, cardRect.Y, metaW, cardRect.Height);
                        Color metaColor = row.BadgeKind == 3
                            ? DarkTheme.Danger
                            : (row.BadgeKind == 2 ? DarkTheme.Warning : DarkTheme.Muted);
                        TextRenderer.DrawText(e.Graphics, row.MetaText, metaFont, metaRect, metaColor,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        rightEdge = metaRect.Left - 8;
                    }
                }
            }

            // Account label
            int textX = chk.Right + 10;
            int textW = Math.Max(20, rightEdge - textX);
            Rectangle textRect = new Rectangle(textX, cardRect.Y, textW, cardRect.Height);
            TextRenderer.DrawText(e.Graphics, row.Account.DisplayLabel(), Font, textRect, DarkTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int idx = IndexFromPoint(e.Location);
            if (idx >= 0 && idx < Items.Count)
            {
                SelectedIndex = idx;
                if (e.Button == MouseButtons.Left && ItemCheckToggled != null)
                    ItemCheckToggled(idx);
            }
            else if (e.Button == MouseButtons.Right)
            {
                SelectedIndex = -1;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && SelectedIndex >= 0 && SelectedIndex < Items.Count)
            {
                if (ItemCheckToggled != null) ItemCheckToggled(SelectedIndex);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }
    }

    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder { get { return DarkTheme.CardBorder; } }
        public override Color MenuItemBorder { get { return DarkTheme.CardBorder; } }
        public override Color MenuItemSelected { get { return DarkTheme.HoverBg; } }
        public override Color MenuItemSelectedGradientBegin { get { return DarkTheme.HoverBg; } }
        public override Color MenuItemSelectedGradientEnd { get { return DarkTheme.HoverBg; } }
        public override Color MenuStripGradientBegin { get { return DarkTheme.CardBg; } }
        public override Color MenuStripGradientEnd { get { return DarkTheme.CardBg; } }
        public override Color ToolStripDropDownBackground { get { return DarkTheme.CardBg; } }
        public override Color ImageMarginGradientBegin { get { return DarkTheme.CardBg; } }
        public override Color ImageMarginGradientMiddle { get { return DarkTheme.CardBg; } }
        public override Color ImageMarginGradientEnd { get { return DarkTheme.CardBg; } }
        public override Color SeparatorDark { get { return DarkTheme.CardBorder; } }
        public override Color SeparatorLight { get { return DarkTheme.CardBorder; } }
        public override Color CheckBackground { get { return DarkTheme.SoftSuccessBg; } }
        public override Color CheckSelectedBackground { get { return DarkTheme.SoftSuccessBg; } }
    }

    internal sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        public DarkToolStripRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? DarkTheme.Text : DarkTheme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(e.ImageRectangle.X + 2, e.ImageRectangle.Y + 2, 14, 14);
            using (GraphicsPath p = DarkTheme.CreateRoundRect(r, 3))
            using (SolidBrush b = new SolidBrush(DarkTheme.Accent))
                e.Graphics.FillPath(b, p);
            using (Pen pen = new Pen(Color.White, 1.8f))
            {
                e.Graphics.DrawLine(pen, r.X + 3, r.Y + 7, r.X + 6, r.Y + 10);
                e.Graphics.DrawLine(pen, r.X + 6, r.Y + 10, r.X + 11, r.Y + 4);
            }
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = (e.Item != null && !e.Item.Enabled) ? DarkTheme.Muted : DarkTheme.Text;
            base.OnRenderArrow(e);
        }
    }
}
