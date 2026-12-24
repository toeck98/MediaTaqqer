using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class FileRootValidatorTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private string DataDirectory => _temp.Combine("data");

    public void Dispose() => _temp.Dispose();

    private FileRootSettings Root(string name, bool create = true)
    {
        var path = _temp.Combine(name);
        if (create) Directory.CreateDirectory(path);
        return new FileRootSettings { Name = name, Path = path };
    }

    [Fact]
    public void Check_NewRootWithMissingFolder_BlocksSaving()
    {
        var check = Assert.Single(FileRootValidator.Check([Root("weg", create: false)], [], DataDirectory));

        Assert.NotNull(check.Message);
        Assert.True(check.IsBlocking);
    }

    [Fact]
    public void Check_SavedRootThatIsCurrentlyMissing_OnlyWarns()
    {
        var root = Root("nas", create: false);

        var check = Assert.Single(FileRootValidator.Check([root], [root.Clone()], DataDirectory));

        Assert.NotNull(check.Message);
        Assert.False(check.IsBlocking);
    }

    [Fact]
    public void Check_ValidRoots_HaveNoMessage()
    {
        Assert.All(FileRootValidator.Check([Root("a"), Root("b")], [], DataDirectory), c => Assert.Null(c.Message));
    }

    [Fact]
    public void Suggest_SkipsMissingCoveredAndNestedFolders()
    {
        var serien = Root("serien");
        var filme = Root("filme");
        Directory.CreateDirectory(_temp.Combine("filme", "neu"));
        Directory.CreateDirectory(_temp.Combine("serien", "dark"));

        var suggestions = FileRootValidator.Suggest(
            [_temp.Combine("serien", "dark"), filme.Path, _temp.Combine("filme", "neu"), _temp.Combine("fehlt")],
            [serien],
            DataDirectory);

        var suggestion = Assert.Single(suggestions);
        Assert.Equal(("filme", filme.Path), (suggestion.Name, suggestion.Path));
    }
}
