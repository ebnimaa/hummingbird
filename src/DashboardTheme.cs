using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LinkTunnel;

internal static class DashboardTheme
{
    public const string AppName = "Hummingbird";
    public static readonly Color Background = Color.FromArgb(13, 23, 39);
    public static readonly Color Rail = Color.FromArgb(17, 30, 48);
    public static readonly Color Surface = Color.FromArgb(23, 38, 58);
    public static readonly Color Inset = Color.FromArgb(18, 33, 52);
    public static readonly Color Input = Color.FromArgb(16, 29, 47);
    public static readonly Color Ink = Color.FromArgb(238, 246, 252);
    public static readonly Color Muted = Color.FromArgb(167, 187, 204);
    public static readonly Color Border = Color.FromArgb(49, 71, 94);
    public static readonly Color Divider = Color.FromArgb(40, 59, 79);
    public static readonly Color Action = Color.FromArgb(120, 221, 213);
    public static readonly Color ActionHover = Color.FromArgb(159, 239, 229);
    public static readonly Color Active = Color.FromArgb(132, 232, 198);
    public static readonly Color ActiveBackground = Color.FromArgb(26, 65, 66);
    public static readonly Color Night = Color.FromArgb(19, 34, 53);
    public static readonly Color Error = Color.FromArgb(255, 157, 165);
    public static readonly Color ErrorBackground = Color.FromArgb(62, 28, 38);
    public static readonly Color Warning = Color.FromArgb(247, 202, 118);
    public static readonly Color WarningBackground = Color.FromArgb(56, 46, 26);
    private static readonly Color Hover = Color.FromArgb(39, 62, 82);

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

    public static void StyleButton(Button button, bool primary = false, bool subtle = false)
    {
        var hoverTransition = new UiTransition(button);
        var pressed = false;
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        void UpdateColor()
        {
            button.BackColor = primary && button.Enabled ? Action : (subtle ? Surface : Input);
            button.ForeColor = button.Enabled ? (primary ? Background : Ink) : Muted;
            button.Invalidate();
        }
        button.EnabledChanged += (_, _) => UpdateColor();
        button.MouseEnter += (_, _) => hoverTransition.SetTarget(button.Enabled ? 1 : 0);
        button.MouseLeave += (_, _) => { hoverTransition.SetTarget(0); pressed = false; };
        button.MouseDown += (_, e) => { pressed = e.Button == MouseButtons.Left; button.Invalidate(); };
        button.MouseUp += (_, _) => { pressed = false; button.Invalidate(); };
        button.EnabledChanged += (_, _) => { if (!button.Enabled) hoverTransition.SetTarget(0); };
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
            var hover = button.Enabled ? hoverTransition.Value : 0;
            var background = primary && button.Enabled
                ? Mix(Action, ActionHover, hover)
                : subtle
                    ? Mix(Surface, Hover, hover)
                    : Mix(Input, Hover, hover);
            if (pressed && button.Enabled)
                background = Mix(background, Night, .18f);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(.5f, .5f, Math.Max(1, button.Width - 1.5f), Math.Max(1, button.Height - 1.5f));
            using var shape = Rounded(rect, 7);
            using var fill = new SolidBrush(background);
            e.Graphics.FillPath(fill, shape);
            if (!primary || !button.Enabled || button.Focused)
            {
                var borderColor = button.Focused ? Active : (subtle ? (hover > 0 ? Border : Color.Transparent) : Border);
                if (borderColor != Color.Transparent)
                {
                    using var outline = new Pen(borderColor);
                    e.Graphics.DrawPath(outline, shape);
                }
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle, button.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (button.RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : 0));
        };
    }

    public static void StyleTabButton(Button button, Func<bool> isActive)
    {
        var hoverTransition = new UiTransition(button);
        button.AutoSize = true;
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        button.Dock = DockStyle.Fill;
        button.MinimumSize = new Size(0, 39);
        button.Margin = new Padding(0, 0, 0, 4);
        button.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        button.MouseEnter += (_, _) => hoverTransition.SetTarget(button.Enabled ? 1 : 0);
        button.MouseLeave += (_, _) => hoverTransition.SetTarget(0);
        button.GotFocus += (_, _) => button.Invalidate();
        button.LostFocus += (_, _) => button.Invalidate();
        button.Paint += (_, e) =>
        {
            var active = isActive();
            var hover = button.Enabled ? hoverTransition.Value : 0;
            e.Graphics.Clear(ResolveParentBackground(button));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var shape = Rounded(new RectangleF(1, 1, Math.Max(1, button.Width - 2), Math.Max(1, button.Height - 2)), 8);
            using var fill = new SolidBrush(active ? Hover : Mix(Rail, Input, hover));
            e.Graphics.FillPath(fill, shape);
            if (active)
            {
                var markWidth = Math.Max(2, button.DeviceDpi * 3 / 96);
                using var mark = new SolidBrush(Action);
                var x = L.Persian ? button.Width - markWidth : 0;
                e.Graphics.FillRectangle(mark, x, 0, markWidth, button.Height);
            }
            if (button.Focused)
            {
                using var outline = new Pen(Action);
                e.Graphics.DrawPath(outline, shape);
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, Rectangle.Inflate(button.ClientRectangle, -12, 0),
                active ? Action : Mix(Muted, Ink, hover), L.Leading | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }

    public static Color Mix(Color start, Color end, float amount) => Color.FromArgb(
        (int)(start.R + (end.R - start.R) * amount),
        (int)(start.G + (end.G - start.G) * amount),
        (int)(start.B + (end.B - start.B) * amount));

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

    public static Control InputFrame(TextBox input)
    {
        StyleInput(input);
        input.BorderStyle = BorderStyle.None;
        input.Dock = input.Multiline ? DockStyle.Fill : DockStyle.Top;
        var frame = new Panel
        {
            Dock = DockStyle.Fill, Height = 36, Padding = new(10, 8, 10, 7),
            Margin = new(0, 3, 0, 8), BackColor = Input
        };
        frame.Controls.Add(input);
        frame.Paint += (_, e) =>
        {
            using var border = new Pen(input.Focused ? Action : Border);
            e.Graphics.DrawRectangle(border, 0, 0, frame.Width - 1, frame.Height - 1);
        };
        input.Enter += (_, _) => frame.Invalidate();
        input.Leave += (_, _) => frame.Invalidate();
        return frame;
    }

    public static void StyleDropdown(ComboBox box)
    {
        StyleInput(box);
        box.FlatStyle = FlatStyle.Flat;
        box.DrawMode = DrawMode.OwnerDrawFixed;
        box.ItemHeight = 22;
        box.MaxDropDownItems = 12;
        box.DropDown += (_, _) =>
        {
            var widest = box.Items.Cast<object>().Select(item =>
                TextRenderer.MeasureText(box.GetItemText(item), box.Font).Width).DefaultIfEmpty(0).Max();
            box.DropDownWidth = Math.Min(Screen.FromControl(box).WorkingArea.Width,
                Math.Max(box.Width, widest + SystemInformation.VerticalScrollBarWidth + 24));
        };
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

    public static void StyleList(ListBox list)
    {
        StyleInput(list);
        list.BorderStyle = BorderStyle.None;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = (int)(34 * list.DeviceDpi / 96f);
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= list.Items.Count)
                return;
            var selected = (e.State & DrawItemState.Selected) != 0;
            using var background = new SolidBrush(selected ? Hover : Input);
            e.Graphics.FillRectangle(background, e.Bounds);
            var bounds = Rectangle.Inflate(e.Bounds, -10, 0);
            TextRenderer.DrawText(e.Graphics, list.GetItemText(list.Items[e.Index]), list.Font, bounds,
                selected ? Action : Ink, L.Leading | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0)
            {
                using var outline = new Pen(Action);
                e.Graphics.DrawRectangle(outline, Rectangle.Inflate(e.Bounds, -1, -1));
            }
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
    private readonly UiTransition transition;

    public ToggleSwitch()
    {
        transition = new UiTransition(this);
        CheckedChanged += (_, _) => transition.SetTarget(Checked ? 1 : 0);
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
        var progress = transition.Value;
        var trackColor = DashboardTheme.Mix(DashboardTheme.Input,
            Enabled ? DashboardTheme.Action : DashboardTheme.ActiveBackground, progress);
        using var trackFill = new SolidBrush(trackColor);
        e.Graphics.FillPath(trackFill, trackPath);
        var borderColor = Focused ? DashboardTheme.Active : (Checked ? DashboardTheme.ActionHover : DashboardTheme.Border);
        using var trackPen = new Pen(borderColor, 1f);
        e.Graphics.DrawPath(trackPen, trackPath);
        var pad = 2.5f * scale;
        var knobSize = trackH - pad * 2f;
        var rtl = RightToLeft == RightToLeft.Yes;
        var location = rtl ? 1 - progress : progress;
        var knobX = x + pad + location * (trackW - pad * 2 - knobSize);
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
        var nextBorder = border ?? DashboardTheme.Border;
        if (Text == text && dotColor == accent && pillBack == background && pillBorder == nextBorder)
            return;
        Text = text;
        dotColor = accent;
        textColor = accent;
        pillBack = background;
        pillBorder = nextBorder;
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

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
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
        using var shape = DashboardTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 10);
        using var brush = new SolidBrush(DashboardTheme.Surface);
        using var border = new Pen(DashboardTheme.Border);
        e.Graphics.FillPath(brush, shape);
        e.Graphics.DrawPath(border, shape);
    }
}
