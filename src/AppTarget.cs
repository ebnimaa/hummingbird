namespace LinkTunnel;

internal sealed record AppTarget(string Name, string Kind, string Pattern)
{
    // Quote a literal for the Go/RE2 engine, including a literal "\E".
    private static string Literal(string value) => @"\Q" + value.Replace(@"\E", @"\E\\E\Q") + @"\E";

    public static AppTarget Executable(string name, string path) => new(name, "App", "(?i)^" + Literal(path) + "$");

    public AppTarget WithExecutable(string path) => this with { Pattern = Pattern + "|" + Executable(Name, path).Pattern };

    public static AppTarget Directory(string name, string kind, string path) =>
        new(name, kind, "(?i)^" + Literal(Path.TrimEndingDirectorySeparator(path) + "\\") + @".+\.exe$");

    public static AppTarget Package(string name, string location, string packageName, string publisher)
    {
        var parent = Path.GetDirectoryName(location);
        var folder = Path.GetFileName(location);
        if (parent is null || !folder.StartsWith(packageName + "_", StringComparison.OrdinalIgnoreCase)
            || !folder.EndsWith("_" + publisher, StringComparison.OrdinalIgnoreCase))
            return Directory(name, "Microsoft Store", location);
        return new(name, "Microsoft Store", "(?i)^" + Literal(Path.Combine(parent, packageName + "_"))
            + @"[^\\]+_" + Literal(publisher + "\\") + @".+\.exe$");
    }

    public override string ToString() => Name;
}
