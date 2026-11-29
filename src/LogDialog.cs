using System.Runtime.InteropServices;

namespace LinkTunnel;

internal sealed class EngineLog
{
    private const int Capacity = 500;
    private readonly object gate = new();
    private readonly Queue<string> lines = new(Capacity);

    public event Action<string>? LineAdded;
    public event Action? Cleared;

    public void Append(string source, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;
        var entry = $"[{DateTime.Now:HH:mm:ss}] [{source}] {message}";
        lock (gate)
        {
            if (lines.Count >= Capacity)
                lines.Dequeue();
            lines.Enqueue(entry);
        }
        LineAdded?.Invoke(entry);
    }

    public string Snapshot()
    {
        lock (gate)
            return string.Join(Environment.NewLine, lines);
    }

    public void Clear()
    {
        lock (gate)
            lines.Clear();
        Cleared?.Invoke();
    }
}

internal sealed class LogDialog : Form
{
    private readonly EngineLog log;
    private readonly TextBox output = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false,
        ScrollBars = ScrollBars.Both, RightToLeft = RightToLeft.No,
        Font = new Font("Consolas", 9.5f), AccessibleName = L.T("Engine logs")
    };
    private readonly Button copy = new() { Text = L.T("Copy"), AutoSize = true };
    private readonly Button clear = new() { Text = L.T("Clear"), AutoSize = true };
    private readonly Button close = new() { Text = L.T("Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
    private bool showingEmpty;

    public LogDialog(EngineLog log)
    {
        this.log = log;
        Text = L.T("Engine logs");
        ClientSize = new Size(720, 440);
        MinimumSize = new Size(480, 300);
        Font = new Font("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        DashboardTheme.StyleInput(output);
        DashboardTheme.StyleButton(copy, primary: true);
        DashboardTheme.StyleButton(clear);
        DashboardTheme.StyleButton(close);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0, 10, 0, 0)
        };
        actions.Controls.AddRange([close, clear, copy]);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = DashboardTheme.Label(L.T("Engine logs"), 17, true);
        heading.Margin = new Padding(0, 0, 0, 10);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(output, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);
        CancelButton = close;

        copy.Click += (_, _) => CopyLogs();
        clear.Click += (_, _) => log.Clear();
        close.Click += (_, _) => Close();

        LoadSnapshot();
        log.LineAdded += OnLineAdded;
        log.Cleared += OnCleared;
    }

    private void LoadSnapshot()
    {
        var text = log.Snapshot();
        showingEmpty = text.Length == 0;
        output.Text = showingEmpty ? L.T("No engine output yet.") : text;
        if (!showingEmpty)
        {
            output.SelectionStart = output.TextLength;
            output.ScrollToCaret();
        }
    }

    private void OnLineAdded(string entry)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed)
                    return;
                if (showingEmpty)
                {
                    showingEmpty = false;
                    output.Text = entry;
                }
                else
                {
                    output.AppendText(Environment.NewLine + entry);
                }
            });
        }
        catch (InvalidOperationException) { }
    }

    private void OnCleared()
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                if (!IsDisposed)
                    LoadSnapshot();
            });
        }
        catch (InvalidOperationException) { }
    }

    private void CopyLogs()
    {
        var text = log.Snapshot();
        if (text.Length == 0)
            return;
        try
        {
            Clipboard.SetText(text);
            copy.Text = L.T("Copied");
        }
        catch (ExternalException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            log.LineAdded -= OnLineAdded;
            log.Cleared -= OnCleared;
        }
        base.Dispose(disposing);
    }
}
