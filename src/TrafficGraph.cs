using System.Diagnostics;
using System.Drawing.Drawing2D;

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
    private string emptyMessage = L.T("Connect to see live traffic");
    private TrafficCounters? totals;
    private TimeSpan? uptime;

    public TrafficGraph()
    {
        Dock = DockStyle.Fill;
        RightToLeft = RightToLeft.No;
        BackColor = DashboardTheme.Background;
        AccessibleName = L.T("Live Hummingbird download and upload speeds");
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint, true);
    }

    public void Reset(bool connected)
    {
        history.Clear();
        totals = null;
        uptime = connected ? TimeSpan.Zero : null;
        emptyMessage = connected ? L.T("Reading traffic counters…") : L.T("Connect to see live traffic");
        AccessibleDescription = emptyMessage;
        Invalidate();
    }

    public void SetUptime(TimeSpan elapsed)
    {
        uptime = elapsed;
        Invalidate();
    }

    public void UpdateTraffic(TrafficCounters counters, TrafficRate? rate)
    {
        totals = counters;
        if (rate is { } speed)
        {
            history.Enqueue((counters.Timestamp, speed));
            while (history.TryPeek(out var oldest) && Age(oldest.Time, counters.Timestamp) > HistorySeconds)
                history.Dequeue();
        }
        var current = history.Count == 0 ? default : history.Last().Rate;
        AccessibleDescription = L.F("Download {0}, {1} this session. Upload {2}, {3} this session.",
            FormatRate(current.Download), FormatBytes(counters.DownloadBytes),
            FormatRate(current.Upload), FormatBytes(counters.UploadBytes));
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
        var leading = L.Persian ? Width - inset : inset;
        var second = L.Persian ? Width / 2f - 6 * dpi : Math.Max(170 * dpi, Width * .50f);
        Put(g, L.T("Live traffic"), title, Color.White, leading, 18 * dpi, L.Persian);
        if (uptime is { } elapsed)
        {
            var clock = L.Digits(elapsed.ToString(@"hh\:mm\:ss"));
            var time = elapsed.TotalDays >= 1 ? L.F("{0}d {1}", L.Number((int)elapsed.TotalDays), clock) : clock;
            Put(g, L.F("Connected for {0}", time), small, Subtle, leading, 45 * dpi, L.Persian);
        }

        var current = history.Count > 0 ? history.Last().Rate : new TrafficRate();
        Put(g, L.Persian ? L.T("Download (Mbps)") : "Download", small, DownloadColor, leading, metricY, L.Persian);
        Put(g, FormatMetric(current.Download), value, Color.White, leading, metricY + 18 * dpi, L.Persian);
        Put(g, L.Persian ? L.T("Upload (Mbps)") : "Upload", small, UploadColor, second, metricY, L.Persian);
        Put(g, FormatMetric(current.Upload), value, Color.White, second, metricY + 18 * dpi, L.Persian);
        if (totals is { } counters)
        {
            Put(g, L.F("{0} this session", FormatBytes(counters.DownloadBytes)), small, Subtle, leading, metricY + 49 * dpi, L.Persian);
            Put(g, L.F("{0} this session", FormatBytes(counters.UploadBytes)), small, Subtle, second, metricY + 49 * dpi, L.Persian);
        }

        var plot = RectangleF.FromLTRB(inset, 148 * dpi, Width - 87 * dpi, Height - 48 * dpi);
        if (plot.Width < 20 || plot.Height < 45)
            return;
        var peak = history.Count == 0 ? 0 : history.Max(sample => Math.Max(sample.Rate.Download, sample.Rate.Upload));
        var ceiling = ChartCeiling(peak);
        using var grid = new Pen(Grid);
        for (var row = 0; row <= 4; row++)
        {
            var y = plot.Top + plot.Height * row / 4f;
            g.DrawLine(grid, plot.Left, y, plot.Right, y);
            var speed = ceiling * (4 - row) / 4d;
            var label = L.Persian ? L.Number(speed * 8 / 1_000_000, "0.###") : FormatRate(speed);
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
        Put(g, L.T("60 seconds ago"), small, Subtle, plot.Left, plot.Bottom + 10 * dpi);
        Put(g, L.T("Now"), small, Subtle, plot.Right - g.MeasureString(L.T("Now"), small).Width, plot.Bottom + 10 * dpi);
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
        L.F("{0} Mbps", L.Number(bytesPerSecond * 8 / 1_000_000, "0.###"));

    private static string FormatMetric(double bytesPerSecond) =>
        L.Persian ? L.Number(bytesPerSecond * 8 / 1_000_000, "0.###") : FormatRate(bytesPerSecond);

    internal static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_000_000_000 => L.F("{0} GB", L.Number(bytes / 1_000_000_000d, "0.##")),
        >= 1_000_000 => L.F("{0} MB", L.Number(bytes / 1_000_000d, "0.##")),
        >= 1_000 => L.F("{0} KB", L.Number(bytes / 1_000d, "0.##")),
        _ => L.F("{0} B", L.Number(bytes))
    };

    private static void Put(Graphics graphics, string text, Font font, Color color, float x, float y, bool alignRight = false)
    {
        using var brush = new SolidBrush(color);
        if (!L.Persian)
        {
            graphics.DrawString(text, font, brush, x, y);
            return;
        }
        using var format = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap);
        var size = graphics.MeasureString(text, font, PointF.Empty, format);
        var bounds = new RectangleF(alignRight ? x - size.Width : x, y, size.Width, size.Height + 2);
        graphics.DrawString(text, font, brush, bounds, format);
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
