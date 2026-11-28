using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace LinkTunnel;

internal sealed class TrafficGraph : Control
{
    private const int HistorySeconds = 60;
    private static readonly Color DownloadColor = Color.FromArgb(128, 186, 243);
    private static readonly Color UploadColor = Color.FromArgb(112, 213, 183);
    private static readonly Color Subtle = Color.FromArgb(151, 169, 195);
    private static readonly Color Grid = Color.FromArgb(40, 55, 79);
    private readonly Font title = new("Segoe UI", 15, FontStyle.Bold);
    private readonly Font value = new("Segoe UI", 21, FontStyle.Bold);
    private readonly Font small = new("Segoe UI", 9);
    private readonly Queue<(long Time, TrafficRate Rate)> history = new();
    private string emptyMessage = "Connect to see live traffic";

    public TrafficGraph()
    {
        Dock = DockStyle.Fill;
        BackColor = DashboardTheme.Background;
        AccessibleName = "Live Hummingbird download and upload speeds";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint, true);
    }

    public void Reset(bool connected)
    {
        history.Clear();
        emptyMessage = connected ? "Reading traffic counters…" : "Connect to see live traffic";
        AccessibleDescription = emptyMessage;
        Invalidate();
    }

    public void Append(long time, TrafficRate rate)
    {
        history.Enqueue((time, rate));
        while (history.TryPeek(out var oldest) && Age(oldest.Time, time) > HistorySeconds)
            history.Dequeue();
        AccessibleDescription = $"Download {FormatRate(rate.Download)}. Upload {FormatRate(rate.Upload)}.";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 2 || Height < 2)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var background = DashboardTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 15);
        using var surface = new LinearGradientBrush(ClientRectangle, DashboardTheme.Night, Color.FromArgb(27, 41, 67), 25);
        g.FillPath(surface, background);

        var dpi = DeviceDpi / 96f;
        var inset = 21 * dpi;
        var metricY = 66 * dpi;
        Put(g, "Live traffic", title, Color.White, inset, 18 * dpi);
        Put(g, "ROUTED TRAFFIC", small, Subtle, inset, 45 * dpi);

        var current = history.Count > 0 ? history.Last().Rate : new TrafficRate();
        Put(g, "Download", small, DownloadColor, inset, metricY);
        Put(g, FormatRate(current.Download), value, Color.White, inset, metricY + 18 * dpi);
        var second = Math.Max(170 * dpi, Width * .50f);
        Put(g, "Upload", small, UploadColor, second, metricY);
        Put(g, FormatRate(current.Upload), value, Color.White, second, metricY + 18 * dpi);

        var plot = RectangleF.FromLTRB(inset, 129 * dpi, Width - 87 * dpi, Height - 48 * dpi);
        if (plot.Width < 20 || plot.Height < 45)
            return;
        var peak = history.Count == 0 ? 0 : history.Max(sample => Math.Max(sample.Rate.Download, sample.Rate.Upload));
        var ceiling = ChartCeiling(peak);
        using var grid = new Pen(Grid);
        for (var row = 0; row <= 4; row++)
        {
            var y = plot.Top + plot.Height * row / 4f;
            g.DrawLine(grid, plot.Left, y, plot.Right, y);
            var label = FormatRate(ceiling * (4 - row) / 4d);
            Put(g, label, small, Subtle, plot.Right + 8 * dpi, y - 8 * dpi);
        }
        for (var column = 0; column < 4; column++)
        {
            var x = plot.Left + plot.Width * column / 3f;
            g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
        }

        if (history.Count > 0)
        {
            var last = history.Last().Time;
            DrawSeries(g, plot, last, ceiling, DownloadColor, false);
            DrawSeries(g, plot, last, ceiling, UploadColor, true);
        }
        else
        {
            var size = g.MeasureString(emptyMessage, small);
            Put(g, emptyMessage, small, Subtle, plot.Left + (plot.Width - size.Width) / 2,
                plot.Top + (plot.Height - size.Height) / 2);
        }
        Put(g, "60 seconds ago", small, Subtle, plot.Left, plot.Bottom + 10 * dpi);
        Put(g, "Now", small, Subtle, plot.Right - g.MeasureString("Now", small).Width, plot.Bottom + 10 * dpi);
    }

    private void DrawSeries(Graphics g, RectangleF plot, long now, double ceiling, Color color, bool upload)
    {
        var points = history.Select(sample =>
        {
            var speed = upload ? sample.Rate.Upload : sample.Rate.Download;
            return new PointF(plot.Right - (float)(plot.Width * Age(sample.Time, now) / HistorySeconds),
                plot.Bottom - (float)(plot.Height * speed / ceiling));
        }).ToArray();
        using var line = new Pen(color, 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (upload)
            line.DashStyle = DashStyle.Dash;
        if (points.Length > 1)
        {
            if (!upload)
            {
                using var fill = new LinearGradientBrush(plot, Color.FromArgb(64, color), Color.FromArgb(5, color), 90);
                g.FillPolygon(fill, [new PointF(points[0].X, plot.Bottom), .. points, new PointF(points[^1].X, plot.Bottom)]);
            }
            g.DrawLines(line, points);
        }
        using var dot = new SolidBrush(color);
        g.FillEllipse(dot, points[^1].X - 3, points[^1].Y - 3, 6, 6);
    }

    private static double Age(long time, long now) => (now - time) / (double)Stopwatch.Frequency;

    private static double ChartCeiling(double peak)
    {
        var desiredBits = Math.Max(100_000, peak * 8 * 1.1);
        var unit = Math.Pow(10, Math.Floor(Math.Log10(desiredBits)));
        var factor = desiredBits / unit;
        return unit * (factor <= 1 ? 1 : factor <= 2 ? 2 : factor <= 5 ? 5 : 10) / 8;
    }

    internal static string FormatRate(double bytesPerSecond) =>
        (bytesPerSecond * 8 / 1_000_000).ToString("0.###", CultureInfo.CurrentCulture) + " Mbps";

    private static void Put(Graphics graphics, string text, Font font, Color color, float x, float y)
    {
        using var brush = new SolidBrush(color);
        graphics.DrawString(text, font, brush, x, y);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            title.Dispose();
            value.Dispose();
            small.Dispose();
        }
        base.Dispose(disposing);
    }
}
