using System.Reflection;
using System.Text;

namespace LinkTunnel.Tests;

[Collection("Windows UI")]
public sealed class UiLocalizationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoviceDialogsLayoutInBothLanguages(bool persian)
    {
        RunOnStaThread(() =>
        {
            var original = L.Persian;
            try
            {
                L.Use(persian);
                using var onboarding = new OnboardingDialog();
                AssertDialogFits(onboarding);

                var release = new UpdateRelease(
                    "v9.9.9", "Hummingbird v9.9.9", "A customer-facing update.",
                    new("https://github.com/ebnimaa/hummingbird/releases/tag/v9.9.9"),
                    new("https://github.com/ebnimaa/hummingbird/releases/download/v9.9.9/update.zip"),
                    new("https://github.com/ebnimaa/hummingbird/releases/download/v9.9.9/update.sha256"),
                    "update.zip", 1024);
                using var update = new UpdateDialog(release, tunnelActive: false, _ => Task.FromResult(true));
                AssertDialogFits(update);
                if (persian)
                {
                    Assert.Contains(FindControls<Button>(update), button =>
                        button.Text == "اکنون به‌روزرسانی شود");
                    Assert.Equal(RightToLeft.Yes, update.RightToLeft);
                }
            }
            finally
            {
                L.Use(original);
            }
        });
    }

    [Fact]
    public void PersianDictionaryContainsNoviceUpdateMessages()
    {
        var keys = new[]
        {
            "Update now",
            "Cancel download",
            "The update was not installed because the tunnel could not be stopped. Try again after disconnecting.",
            "Hummingbird will verify the file against the checksum published on GitHub, install it, and reopen automatically. This release is unsigned.",
            "The download could not be verified. Nothing was installed. Please try again."
        };
        var assembly = typeof(L).Assembly;
        using var stream = assembly.GetManifestResourceStream("Hummingbird.fa.tsv")
            ?? throw new Xunit.Sdk.XunitException("Missing Persian resource.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var translations = reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t', 2))
            .Where(fields => fields.Length == 2)
            .ToDictionary(fields => fields[0], fields => fields[1]);

        foreach (var key in keys)
        {
            Assert.True(translations.TryGetValue(key, out var translated), $"Missing Persian translation: {key}");
            Assert.False(string.IsNullOrWhiteSpace(translated), $"Blank Persian translation: {key}");
        }
    }

    [Fact]
    public void UpdateReadyIsSignaledOnlyAfterWindowIsShown()
    {
        RunOnStaThread(() =>
        {
            var marker = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable("HUMMINGBIRD_UPDATE_READY_FILE", marker);
                using var form = new Form();
                Program.RegisterUpdateReadyWhenShown(form);
                Assert.False(File.Exists(marker));
                form.Shown += (_, _) => form.BeginInvoke(() => form.Close());
                form.ShowDialog();
                Assert.True(File.Exists(marker));
            }
            finally
            {
                Environment.SetEnvironmentVariable("HUMMINGBIRD_UPDATE_READY_FILE", null);
                File.Delete(marker);
            }
        });
    }

    private static void AssertDialogFits(Form form)
    {
        form.CreateControl();
        form.PerformLayout();
        Assert.True(form.PreferredSize.Width <= Screen.PrimaryScreen!.Bounds.Width,
            $"{form.Text} is wider than the screen.");
        foreach (var parent in Traverse(form))
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible)
                    continue;
                Assert.True(child.Left >= -1 && child.Right <= parent.ClientSize.Width + 1,
                    $"{child.GetType().Name} overflows {parent.GetType().Name}: " +
                    $"{child.Left}..{child.Right}, client width {parent.ClientSize.Width}");
            }
        }
    }

    private static IEnumerable<Control> Traverse(Control control)
    {
        yield return control;
        foreach (Control child in control.Controls)
        foreach (var descendant in Traverse(child))
            yield return descendant;
    }

    private static IEnumerable<T> FindControls<T>(Control control) where T : Control =>
        Traverse(control).OfType<T>();

    private static void RunOnStaThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new TargetInvocationException(failure);
    }
}

[CollectionDefinition("Windows UI", DisableParallelization = true)]
public sealed class WindowsUiCollection;
