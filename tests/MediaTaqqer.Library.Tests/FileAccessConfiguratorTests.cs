using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public sealed class FileAccessConfiguratorTests
{
    [Fact]
    public void EffectiveRoots_ContainerSuggestsMediaUntilConfigured()
    {
        Assert.Equal("/media", Assert.Single(FileAccessConfigurator.GetEffectiveRoots(new AppSettings(), isContainer: true)).Path);
        Assert.Empty(FileAccessConfigurator.GetEffectiveRoots(new AppSettings(), isContainer: false));
        // Bewusst alles entfernt bleibt entfernt
        Assert.Empty(FileAccessConfigurator.GetEffectiveRoots(new AppSettings { Roots = [] }, isContainer: true));
    }

    [Fact]
    public async Task SavedRoots_ApplyImmediatelyAndAfterRestart()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("serien"));
        var settings = new SettingsService(temp.Combine("settings.json"));
        var policy = new FileAccessPolicy();
        using var configurator = new FileAccessConfigurator(settings, policy);
        await configurator.InitializeAsync();
        Assert.False(policy.IsAccessibleFolder(temp.Combine("serien")));

        await settings.SaveSettingsAsync(new AppSettings { Roots = [new FileRootSettings { Name = "Serien", Path = temp.Combine("serien") }] });
        Assert.True(policy.IsAccessibleFolder(temp.Combine("serien")));

        var restarted = new FileAccessPolicy();
        using var second = new FileAccessConfigurator(new SettingsService(temp.Combine("settings.json")), restarted);
        await second.InitializeAsync();
        Assert.Equal("Serien", Assert.Single(restarted.Roots).Name);
    }
}
