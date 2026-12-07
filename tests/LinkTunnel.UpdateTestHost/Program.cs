var modePath = Path.Combine(AppContext.BaseDirectory, "update-test-mode.txt");
var mode = File.ReadAllText(modePath).Trim();
var pidFile = Environment.GetEnvironmentVariable("HUMMINGBIRD_TEST_PID_FILE");
if (!string.IsNullOrWhiteSpace(pidFile))
    File.WriteAllText(pidFile, Environment.ProcessId.ToString());
if (mode == "old")
{
    var marker = Environment.GetEnvironmentVariable("HUMMINGBIRD_TEST_RELAUNCH_MARKER");
    if (!string.IsNullOrWhiteSpace(marker))
        File.WriteAllText(marker,
            File.Exists(Path.Combine(Path.GetTempPath(), "Hummingbird-update.log"))
                ? "recovered-with-log"
                : "recovered-without-log");
    return;
}
if (mode == "exit")
    return;
if (mode == "hang")
    Thread.Sleep(TimeSpan.FromSeconds(40));

var ready = Environment.GetEnvironmentVariable("HUMMINGBIRD_UPDATE_READY_FILE");
if (string.IsNullOrWhiteSpace(ready))
    return;
File.WriteAllText(ready, "ready");
Thread.Sleep(TimeSpan.FromSeconds(15));
