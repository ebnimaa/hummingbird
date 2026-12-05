namespace LinkTunnel.Tests;

public sealed class OnboardingStateTests
{
    [Fact]
    public void FirstEmptyProfileListShowsGuide()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(OnboardingState.ShouldShow(0, path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExistingProfilesDoNotShowGuide()
    {
        Assert.False(OnboardingState.ShouldShow(1, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void CompletedOnboardingIsNotShownAgain()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(path, "1");
            Assert.False(OnboardingState.ShouldShow(0, path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
