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
    public static readonly Color Divider = Color.FromArgb(33, 46, 68);
    public static readonly Color Action = Color.FromArgb(25, 103, 98);
    public static readonly Color ActionHover = Color.FromArgb(29, 129, 120);
    public static readonly Color Active = Color.FromArgb(137, 224, 197);
    public static readonly Color ActiveBackground = Color.FromArgb(24, 53, 60);
    public static readonly Color Night = Color.FromArgb(16, 26, 46);
    public static readonly Color Error = Color.FromArgb(255, 157, 165);
    public static readonly Color ErrorBackground = Color.FromArgb(62, 28, 38);
    public static readonly Color Warning = Color.FromArgb(247, 202, 118);
    public static readonly Color WarningBackground = Color.FromArgb(56, 46, 26);
    private static readonly Color Hover = Color.FromArgb(32, 48, 73);

    public static Color ResolveParentBackground(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is DashboardCard)
                return Surface;
            if (parent.BackColor != Color.Transparent && parent.BackColor.A == 255)
                return parent.BackColor;
        }
        return Background;
    }

    public static Label Label(string text, float points = 10, bool strong = false, Color? color = null) => new()
    {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = color ?? Ink, BackColor = Color.Transparent,
        Font = new Font("Segoe UI", points, strong ? FontStyle.Bold : FontStyle.Regular),
        Margin = new Padding(0, 3, 0, 3)
    };

    public static Panel DividerLine() => new()
    {
        Dock = DockStyle.Top,
        Height = 1,
        BackColor = Divider,
        Margin = new Padding(0, 8, 0, 8)
    };

    public static void StyleButton(Button button, bool primary = false, bool subtle = false)
    {
        button.AutoSize = true;
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        void UpdateColor()
        {
            button.BackColor = primary && button.Enabled ? Action : (subtle ? Surface : Input);
            button.ForeColor = button.Enabled ? Ink : Muted;
            button.Invalidate();
        }
        button.EnabledChanged += (_, _) => UpdateColor();
        button.MouseEnter += (_, _) => button.Invalidate();
        button.MouseLeave += (_, _) => button.Invalidate();
        button.GotFocus += (_, _) => button.Invalidate();
        button.LostFocus += (_, _) => button.Invalidate();
        UpdateColor();
        button.MinimumSize = new Size(0, subtle ? 30 : 35);
        button.Padding = subtle ? new Padding(9, 1, 9, 1) : new Padding(12, 1, 12, 1);
        button.Margin = new Padding(0, 2, 7, 2);
        button.Paint += (_, e) =>
        {
            using var clear = new SolidBrush(ResolveParentBackground(button));
            e.Graphics.FillRectangle(clear, button.ClientRectangle);
            var hover = button.Enabled && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
            var background = primary && button.Enabled
                ? (hover ? ActionHover : Action)
                : subtle
                    ? (hover ? Hover : Surface)
                    : (hover ? Hover : Input);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(.5f, .5f, Math.Max(1, button.Width - 1.5f), Math.Max(1, button.Height - 1.5f));
            using var shape = Rounded(rect, 8);
            using var fill = new SolidBrush(background);
            e.Graphics.FillPath(fill, shape);
            if (!primary || !button.Enabled || button.Focused)
            {
                var borderColor = button.Focused ? Active : (subtle ? (hover ? Border : Color.Transparent) : Border);
                if (borderColor != Color.Transparent)
                {
                    using var outline = new Pen(borderColor);
                    e.Graphics.DrawPath(outline, shape);
                }
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle, button.Enabled ? Ink : Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (button.RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : 0));
        };
    }

    public static void StyleTabButton(Button button, Func<bool> isActive)
    {
        button.AutoSize = true;
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        button.MinimumSize = new Size(84, 32);
        button.Padding = new Padding(14, 2, 14, 2);
        button.Margin = new Padding(2, 0, 2, 0);
        button.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        button.MouseEnter += (_, _) => button.Invalidate();
        button.MouseLeave += (_, _) => button.Invalidate();
        button.GotFocus += (_, _) => button.Invalidate();
        button.LostFocus += (_, _) => button.Invalidate();
        button.Paint += (_, e) =>
        {
            using var clear = new SolidBrush(Input);
            e.Graphics.FillRectangle(clear, button.ClientRectangle);
            var active = isActive();
            var hover = button.Enabled && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(.5f, .5f, Math.Max(1, button.Width - 1.5f), Math.Max(1, button.Height - 1.5f));
            using var shape = Rounded(rect, 8);
            var fillColor = active ? ActiveBackground : (hover ? Hover : Input);
            using var fill = new SolidBrush(fillColor);
            e.Graphics.FillPath(fill, shape);
            if (active || button.Focused)
            {
                using var outline = new Pen(button.Focused ? Active : Color.FromArgb(42, 118, 108));
                e.Graphics.DrawPath(outline, shape);
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle,
                active ? Active : (hover ? Ink : Muted),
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
            using var surface = new SolidBrush(ResolveParentBackground(box));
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

internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        AutoSize = false;
        Size = new Size(42, 24);
        MinimumSize = new Size(42, 24);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var clear = new SolidBrush(DashboardTheme.ResolveParentBackground(this));
        e.Graphics.FillRectangle(clear, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f;
        var trackW = Math.Min(Width - 2f, 38f * scale);
        var trackH = Math.Min(Height - 2f, 20f * scale);
        var x = (Width - trackW) / 2f;
        var y = (Height - trackH) / 2f;
        var trackRect = new RectangleF(x, y, trackW, trackH);
        using var trackPath = DashboardTheme.Rounded(trackRect, trackH / 2f);
        var trackColor = Checked
            ? (Enabled ? DashboardTheme.Action : DashboardTheme.ActiveBackground)
            : DashboardTheme.Input;
        using var trackFill = new SolidBrush(trackColor);
        e.Graphics.FillPath(trackFill, trackPath);
        var borderColor = Focused ? DashboardTheme.Active : (Checked ? DashboardTheme.ActionHover : DashboardTheme.Border);
        using var trackPen = new Pen(borderColor, 1f);
        e.Graphics.DrawPath(trackPen, trackPath);
        var pad = 2.5f * scale;
        var knobSize = trackH - pad * 2f;
        var rtl = RightToLeft == RightToLeft.Yes;
        var onRight = rtl ? !Checked : Checked;
        var knobX = onRight ? (x + trackW - pad - knobSize) : (x + pad);
        var knobRect = new RectangleF(knobX, y + pad, knobSize, knobSize);
        var knobColor = Enabled ? (Checked ? DashboardTheme.Active : DashboardTheme.Muted) : DashboardTheme.Border;
        using var knobFill = new SolidBrush(knobColor);
        e.Graphics.FillEllipse(knobFill, knobRect);
    }
}

internal sealed class StatusPill : Control
{
    private Color dotColor = DashboardTheme.Muted;
    private Color pillBack = DashboardTheme.Input;
    private Color pillBorder = DashboardTheme.Border;
    private Color textColor = DashboardTheme.Muted;

    public StatusPill()
    {
        DoubleBuffered = true;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        Height = 28;
        Margin = new Padding(8, 0, 8, 0);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public void SetState(string text, Color accent, Color background, Color? border = null)
    {
        Text = text;
        dotColor = accent;
        textColor = accent;
        pillBack = background;
        pillBorder = border ?? Color.FromArgb(43, 57, 80);
        UpdatePreferredWidth();
        Invalidate();
    }

    private void UpdatePreferredWidth()
    {
        var scale = DeviceDpi / 96f;
        var measured = TextRenderer.MeasureText(Text, Font);
        Width = Math.Max((int)(72 * scale), measured.Width + (int)(32 * scale));
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        UpdatePreferredWidth();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var clear = new SolidBrush(DashboardTheme.ResolveParentBackground(this));
        e.Graphics.FillRectangle(clear, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(.5f, .5f, Math.Max(1, Width - 1.5f), Math.Max(1, Height - 1.5f));
        using var shape = DashboardTheme.Rounded(rect, rect.Height / 2f);
        using var fill = new SolidBrush(pillBack);
        using var border = new Pen(pillBorder);
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(border, shape);
        var scale = DeviceDpi / 96f;
        var dot = 7f * scale;
        var rtl = RightToLeft == RightToLeft.Yes;
        var dotX = rtl ? Width - 11f * scale - dot : 11f * scale;
        var dotY = (Height - dot) / 2f;
        using var dotBrush = new SolidBrush(dotColor);
        e.Graphics.FillEllipse(dotBrush, dotX, dotY, dot, dot);
        var textBounds = rtl
            ? new Rectangle((int)(8 * scale), 0, Math.Max(1, Width - (int)(26 * scale)), Height)
            : new Rectangle((int)(22 * scale), 0, Math.Max(1, Width - (int)(30 * scale)), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, textColor,
            L.Leading | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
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
        Padding = new Padding(18, 14, 18, 14);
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
