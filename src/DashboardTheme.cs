using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LinkTunnel;

internal static class DashboardTheme
{
    public const string AppName = "Hummingbird";
    public static readonly Color Background = Color.FromArgb(12, 19, 34);
    public static readonly Color Surface = Color.FromArgb(20, 30, 49);
    public static readonly Color Input = Color.FromArgb(15, 23, 40);
    public static readonly Color Ink = Color.FromArgb(232, 237, 248);
    public static readonly Color Muted = Color.FromArgb(157, 174, 201);
    public static readonly Color Border = Color.FromArgb(43, 57, 80);
    public static readonly Color Action = Color.FromArgb(25, 103, 98);
    public static readonly Color Active = Color.FromArgb(137, 224, 197);
    public static readonly Color ActiveBackground = Color.FromArgb(24, 53, 60);
    public static readonly Color Night = Color.FromArgb(16, 26, 46);
    public static readonly Color Error = Color.FromArgb(255, 157, 165);
    private static readonly Color Hover = Color.FromArgb(32, 48, 73);

    public static Label Label(string text, float points = 10, bool strong = false, Color? color = null) => new()
    {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = color ?? Ink, BackColor = Color.Transparent,
        Font = new Font("Segoe UI", points, strong ? FontStyle.Bold : FontStyle.Regular),
        Margin = new Padding(0, 3, 0, 3)
    };

    public static void StyleButton(Button button, bool primary = false)
    {
        button.AutoSize = true;
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(27, 129, 120) : Hover;
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(17, 91, 90) : Border;
        void UpdateColor()
        {
            button.BackColor = primary && button.Enabled ? Action : Input;
            button.ForeColor = button.Enabled ? Ink : Muted;
        }
        button.EnabledChanged += (_, _) => UpdateColor();
        UpdateColor();
        button.MinimumSize = new Size(0, 35);
        button.Padding = new Padding(11, 1, 11, 1);
        button.Margin = new Padding(0, 2, 7, 2);
        button.Paint += (_, e) =>
        {
            var hover = button.Enabled && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
            var background = primary && button.Enabled ? (hover ? Color.FromArgb(27, 129, 120) : Action)
                : (hover ? Hover : Input);
            using var fill = new SolidBrush(background);
            e.Graphics.FillRectangle(fill, button.ClientRectangle);
            if (!primary || !button.Enabled || button.Focused)
            {
                using var outline = new Pen(button.Focused ? Active : Border);
                e.Graphics.DrawRectangle(outline, 0, 0, button.Width - 1, button.Height - 1);
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle, button.Enabled ? Ink : Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (button.RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : 0));
        };
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0)
            return path;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Icon LoadIcon(int size)
    {
        using var stream = typeof(DashboardTheme).Assembly.GetManifestResourceStream("Hummingbird.ico");
        return stream is null ? (Icon)SystemIcons.Application.Clone() : new Icon(stream, size, size);
    }

    public static void StyleWindow(Form form)
    {
        form.BackColor = Background;
        form.ForeColor = Ink;
        form.HandleCreated += (_, _) =>
        {
            var dark = 1;
            DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return;
            var caption = ColorTranslator.ToWin32(Background);
            var text = ColorTranslator.ToWin32(Ink);
            var border = ColorTranslator.ToWin32(Border);
            DwmSetWindowAttribute(form.Handle, 34, ref border, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));
        };
    }

    public static void StyleInput(Control control)
    {
        control.BackColor = Input;
        control.ForeColor = Ink;
        control.HandleCreated += (_, _) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
    }

    public static void StyleDropdown(ComboBox box)
    {
        StyleInput(box);
        box.FlatStyle = FlatStyle.Flat;
        box.DrawMode = DrawMode.OwnerDrawFixed;
        box.ItemHeight = 22;
        box.DrawItem += (_, e) =>
        {
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using var brush = new SolidBrush(selected ? Hover : Input);
            e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index < 0 || e.Index >= box.Items.Count)
                return;
            var bounds = Rectangle.Inflate(e.Bounds, -5, 0);
            TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), box.Font, bounds,
                box.Enabled ? Ink : Muted, L.Leading | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    public static void StyleCheckBox(CheckBox box)
    {
        box.FlatStyle = FlatStyle.Flat;
        box.FlatAppearance.BorderColor = Muted;
        box.FlatAppearance.CheckedBackColor = ActiveBackground;
        box.ForeColor = Ink;
        box.BackColor = Color.Transparent;
        box.Paint += (_, e) =>
        {
            using var surface = new SolidBrush(box.Parent is DashboardCard ? Surface : Background);
            e.Graphics.FillRectangle(surface, box.ClientRectangle);
            var scale = box.DeviceDpi / 96f;
            var size = (int)(13 * scale);
            var rtl = box.RightToLeft == RightToLeft.Yes;
            var bounds = new Rectangle(rtl ? box.Width - size - 1 : 0, (box.Height - size) / 2, size, size);
            using var outline = new Pen(box.Focused ? Active : Muted);
            using var fill = new SolidBrush(box.Checked ? ActiveBackground : Input);
            e.Graphics.FillRectangle(fill, bounds);
            e.Graphics.DrawRectangle(outline, bounds);
            if (box.Checked)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var check = new Pen(Active, 1.6f * scale);
                e.Graphics.DrawLines(check, new[] { new PointF(bounds.Left + 3 * scale, bounds.Top + 7 * scale),
                    new PointF(bounds.Left + 5.5f * scale, bounds.Top + 9.5f * scale),
                    new PointF(bounds.Left + 10.5f * scale, bounds.Top + 3.5f * scale) });
            }
            var gap = size + (int)(6 * scale);
            var text = rtl ? Rectangle.FromLTRB(0, 0, box.Width - gap, box.Height)
                : Rectangle.FromLTRB(gap, 0, box.Width, box.Height);
            TextRenderer.DrawText(e.Graphics, box.Text, box.Font, text, box.Enabled ? Ink : Muted,
                L.Leading | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        };
    }

    public static void StyleMenu(ContextMenuStrip menu)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Ink;
        menu.ShowImageMargin = false;
        menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors());
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Border;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Surface;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string subAppName, string? subIdList);
}

internal sealed class DarkDropdown : ComboBox
{
    private const int WmPaint = 0x000F;
    private const int WmPrint = 0x0317;
    private const int WmPrintClient = 0x0318;

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg == WmPaint)
        {
            using var graphics = Graphics.FromHwnd(Handle);
            PaintField(graphics);
        }
        else if (message.Msg is WmPrint or WmPrintClient && message.WParam != IntPtr.Zero)
        {
            using var graphics = Graphics.FromHdc(message.WParam);
            PaintField(graphics);
        }
    }

    private void PaintField(Graphics graphics)
    {
        if (Width < 2 || Height < 2)
            return;
        using var fill = new SolidBrush(DashboardTheme.Input);
        graphics.FillRectangle(fill, ClientRectangle);
        using var border = new Pen(Focused ? DashboardTheme.Active : DashboardTheme.Border);
        graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        var scale = DeviceDpi / 96f;
        var rtl = RightToLeft == RightToLeft.Yes;
        var arrowX = rtl ? 13 * scale : Width - 13 * scale;
        var arrowY = Height / 2f;
        using var arrow = new Pen(Enabled ? DashboardTheme.Ink : DashboardTheme.Muted, 1.3f * scale);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.DrawLines(arrow, new[] { new PointF(arrowX - 4 * scale, arrowY - 2 * scale),
            new PointF(arrowX, arrowY + 2 * scale), new PointF(arrowX + 4 * scale, arrowY - 2 * scale) });
        var text = new Rectangle((int)((rtl ? 26 : 8) * scale), 0, Math.Max(1, Width - (int)(34 * scale)), Height);
        TextRenderer.DrawText(graphics, Text, Font, text, Enabled ? DashboardTheme.Ink : DashboardTheme.Muted,
            L.Leading | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class DashboardCard : TableLayoutPanel
{
    public DashboardCard(int columns, int rows)
    {
        ColumnCount = columns;
        RowCount = rows;
        Dock = DockStyle.Fill;
        BackColor = DashboardTheme.Background;
        Padding = new Padding(17, 13, 17, 13);
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (Width < 2 || Height < 2)
            return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = DashboardTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 14);
        using var brush = new SolidBrush(DashboardTheme.Surface);
        using var border = new Pen(DashboardTheme.Border);
        e.Graphics.FillPath(brush, shape);
        e.Graphics.DrawPath(border, shape);
    }
}
