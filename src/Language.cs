using System.Globalization;
using System.Text;

namespace LinkTunnel;

internal static class L
{
    private static readonly Lazy<Dictionary<string, string>> persianText = new(LoadPersian);
    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkTunnel", "language.txt");
    public static bool Persian { get; private set; }

    public static void Use(bool persian) => Persian = persian;

    internal static bool Load(string path)
    {
        try { return File.ReadAllText(path).Trim() == "fa"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static void Save(string path, bool persian)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, persian ? "fa" : "en");
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public static string T(string english) =>
        Persian && persianText.Value.TryGetValue(english, out var translated) ? translated : english;

    public static string F(string english, params object[] args) => string.Format(T(english), args);

    public static string Number(double value, string format = "0") =>
        Persian ? Digits(value.ToString(format, CultureInfo.InvariantCulture)).Replace('.', '٫')
                : value.ToString(format, CultureInfo.CurrentCulture);

    public static string Digits(string text)
    {
        if (!Persian)
            return text;
        return string.Concat(text.Select(c => c is >= '0' and <= '9' ? (char)('۰' + c - '0') : c));
    }

    // Direction marks are supported by the Windows text renderer used by labels and dialogs.
    public static string Ltr(string value) => Persian ? "\u200e" + value + "\u200e" : value;
    public static string Isolate(string value) => Persian ? "\u200f" + value + "\u200f" : value;

    public static void Apply(Form form)
    {
        if (!Persian)
            return;
        form.RightToLeft = RightToLeft.Yes;
        form.RightToLeftLayout = true;
    }

    public static TextFormatFlags Leading => Persian
        ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;

    public static DialogResult Message(IWin32Window? owner, string text, string caption, MessageBoxButtons buttons,
        MessageBoxIcon icon, MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1) =>
        MessageBox.Show(owner, text, caption, buttons, icon, defaultButton,
            Persian ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0);

    private static Dictionary<string, string> LoadPersian()
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream("Hummingbird.fa.tsv")
            ?? throw new InvalidOperationException("Missing Persian UI translations.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            if (tab > 0)
                result.Add(line[..tab], line[(tab + 1)..]);
        }
        return result;
    }
}
