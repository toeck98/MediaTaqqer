using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>Speichern, Laden und Auflisten von Compliance-Presets (JSON). Alle Tests arbeiten in Temp-Verzeichnissen.</summary>
public class CompliancePresetTests
{
    private static MkvComplianceService CreateService(TempDirectory temp)
    {
        var settings = new SettingsService(temp.Combine("settings.json"));
        return new MkvComplianceService(new MkvToolService(settings, new FakeProcessRunner(), TestAccess.Everything), new FileService(TestAccess.Everything));
    }

    private static CompliancePreset CustomPreset() => new()
    {
        Name = "Mein Standard",
        Rules =
        [
            new ComplianceRule { Type = ComplianceRuleType.DefaultAudio, Language = "ger", Description = "Audio deutsch", IsEnabled = true },
            new ComplianceRule { Type = ComplianceRuleType.DefaultSubtitle, Language = "eng", MustBeForced = false, Description = "Sub englisch", IsEnabled = false },
            new ComplianceRule { Type = ComplianceRuleType.ForcedSubExists, Language = "fra", Description = "Forced französisch" },
            new ComplianceRule { Type = ComplianceRuleType.NoUndefinedLanguage, Description = "Keine 'und'-Spuren", IsEnabled = false },
            new ComplianceRule { Type = ComplianceRuleType.OnlyForcedSubDefault, Description = "Nur Forced" }
        ]
    };

    private static void AssertSameRules(IReadOnlyList<ComplianceRule> expected, IReadOnlyList<ComplianceRule> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Type, actual[i].Type);
            Assert.Equal(expected[i].Language, actual[i].Language);
            Assert.Equal(expected[i].MustBeForced, actual[i].MustBeForced);
            Assert.Equal(expected[i].Description, actual[i].Description);
            Assert.Equal(expected[i].IsEnabled, actual[i].IsEnabled);
        }
    }

    // ---------- Serialisierung ----------

    [Fact]
    public async Task SaveAndLoadPreset_RoundTripsAllRuleFields()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var preset = CustomPreset();
        var path = temp.Combine("mein-standard.json");

        await service.SavePresetAsync(preset, path);
        var loaded = await service.LoadPresetAsync(path);

        Assert.Equal("Mein Standard", loaded.Name);
        AssertSameRules(preset.Rules, loaded.Rules);
    }

    [Fact]
    public async Task SaveAndLoadPreset_BuiltInDefaultPreset_RoundTrips()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var builtIn = CompliancePreset.CreateDefault();
        var path = temp.Combine("default.json");

        await service.SavePresetAsync(builtIn, path);
        var loaded = await service.LoadPresetAsync(path);

        Assert.Equal(builtIn.Name, loaded.Name);
        AssertSameRules(builtIn.Rules, loaded.Rules);
    }

    [Fact]
    public async Task SavePresetAsync_WritesReadableJsonWithCamelCaseAndEnumNames()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("preset.json");

        await CreateService(temp).SavePresetAsync(CustomPreset(), path);

        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"name\": \"Mein Standard\"", json);
        Assert.Contains("\"rules\": [", json);
        Assert.Contains("\"type\": \"DefaultAudio\"", json);
        Assert.Contains("\"type\": \"NoUndefinedLanguage\"", json);
        Assert.Contains("\"mustBeForced\": ", json);
        Assert.Contains("\"isEnabled\": false", json);
        // Enum als Text, nicht als Zahl
        Assert.DoesNotContain("\"type\": 0", json);
    }

    [Fact]
    public async Task LoadPresetAsync_ExampleFromPlan_LoadsAndAppliesRuleDefaults()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("plan.json", """
            {
              "name": "Mein Standard",
              "rules": [
                { "type": "DefaultAudio", "language": "ger" },
                { "type": "DefaultSubtitle", "language": "ger", "mustBeForced": true },
                { "type": "NoUndefinedLanguage" }
              ]
            }
            """);

        var preset = await CreateService(temp).LoadPresetAsync(path);

        Assert.Equal("Mein Standard", preset.Name);
        Assert.Equal(
            new[] { ComplianceRuleType.DefaultAudio, ComplianceRuleType.DefaultSubtitle, ComplianceRuleType.NoUndefinedLanguage },
            preset.Rules.Select(r => r.Type).ToArray());
        Assert.All(preset.Rules, r => Assert.True(r.IsEnabled));
        Assert.True(preset.Rules[1].MustBeForced);
        Assert.Equal("ger", preset.Rules[2].Language); // Standardwert, im JSON nicht angegeben
    }

    [Fact]
    public async Task LoadPresetAsync_IsCaseInsensitiveForPropertyNamesAndEnumValues()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("case.json", """{ "Name": "X", "Rules": [ { "Type": "defaultaudio", "Language": "eng" } ] }""");

        var preset = await CreateService(temp).LoadPresetAsync(path);

        Assert.Equal("X", preset.Name);
        var rule = Assert.Single(preset.Rules);
        Assert.Equal(ComplianceRuleType.DefaultAudio, rule.Type);
        Assert.Equal("eng", rule.Language);
    }

    [Fact]
    public async Task LoadPresetAsync_NullsAndMissingName_AreNormalized()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("Dateiname Als Name.json", """
            { "rules": [ null, { "type": "DefaultAudio", "language": null, "description": null } ] }
            """);

        var preset = await CreateService(temp).LoadPresetAsync(path);

        Assert.Equal("Dateiname Als Name", preset.Name);
        var rule = Assert.Single(preset.Rules); // null-Eintrag verworfen
        Assert.Equal("ger", rule.Language);
        Assert.Equal(string.Empty, rule.Description);
    }

    [Fact]
    public async Task LoadPresetAsync_RulesNull_YieldsEmptyRuleList()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("leer.json", """{ "name": "Leer", "rules": null }""");

        var preset = await CreateService(temp).LoadPresetAsync(path);

        Assert.Empty(preset.Rules);
    }

    [Fact]
    public async Task LoadPresetAsync_MissingFile_ThrowsFileNotFoundException()
    {
        using var temp = new TempDirectory();

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => CreateService(temp).LoadPresetAsync(temp.Combine("gibt-es-nicht.json")));
    }

    [Theory]
    [InlineData("{ das ist kein json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "name": "X", "rules": [ { "type": "GibtEsNicht" } ] }""")]
    [InlineData("""{ "name": "X", "rules": [ { "type": 99 } ] }""")]
    [InlineData("""{ "name": "X", "rules": [ { "type": "DefaultAudio", "isEnabled": "vielleicht" } ] }""")]
    public async Task LoadPresetAsync_InvalidContent_ThrowsInvalidDataException(string content)
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("kaputt.json", content);

        await Assert.ThrowsAsync<InvalidDataException>(() => CreateService(temp).LoadPresetAsync(path));
    }

    // ---------- Speichern: Validierung & Atomarität ----------

    [Fact]
    public async Task SavePresetAsync_InvalidArguments_Throw()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);

        await Assert.ThrowsAsync<ArgumentNullException>(() => service.SavePresetAsync(null!, temp.Combine("x.json")));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SavePresetAsync(CustomPreset(), "  "));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SavePresetAsync(new CompliancePreset { Name = "  " }, temp.Combine("x.json")));
    }

    [Fact]
    public async Task SavePresetAsync_CreatesMissingDirectoryReplacesExistingFileAndLeavesNoTempFile()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var path = temp.Combine("tief", "verschachtelt", "preset.json");

        await service.SavePresetAsync(new CompliancePreset { Name = "Version 1" }, path);
        await service.SavePresetAsync(new CompliancePreset { Name = "Version 2" }, path);

        Assert.Equal("Version 2", (await service.LoadPresetAsync(path)).Name);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(new[] { "preset.json" }, Directory.GetFiles(Path.GetDirectoryName(path)!).Select(f => Path.GetFileName(f)).ToArray());
    }

    [Fact]
    public async Task SavePresetAsync_WhenWriteFails_KeepsPreviousFileIntact()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var path = temp.Combine("preset.json");
        await service.SavePresetAsync(new CompliancePreset { Name = "Intakt" }, path);
        var before = await File.ReadAllTextAsync(path);

        // Ein Verzeichnis am Platz der Temp-Datei lässt das Schreiben scheitern
        Directory.CreateDirectory(path + ".tmp");

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.SavePresetAsync(new CompliancePreset { Name = "Kaputt" }, path));

        Assert.Equal(before, await File.ReadAllTextAsync(path));
    }

    // ---------- Preset-Verzeichnis ----------

    [Fact]
    public void GetDefaultPresetDirectory_IsPresetsFolderInsideMediaTaqqerAppData()
    {
        var directory = MkvComplianceService.GetDefaultPresetDirectory();

        Assert.EndsWith(Path.Combine("MediaTaqqer", "presets"), directory);
    }

    [Theory]
    [InlineData("Mein Standard", "Mein Standard.json")]
    [InlineData("Jellyfin Standard (Deutsch)", "Jellyfin Standard (Deutsch).json")]
    [InlineData("  getrimmt  ", "getrimmt.json")]
    [InlineData("a/b", "a_b.json")]
    [InlineData(" .versteckt. ", "versteckt.json")]
    public void GetPresetFileName_ProducesValidFileName(string presetName, string expected)
    {
        Assert.Equal(expected, MkvComplianceService.GetPresetFileName(presetName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void GetPresetFileName_UnusableName_Throws(string presetName)
    {
        Assert.Throws<ArgumentException>(() => MkvComplianceService.GetPresetFileName(presetName));
    }

    [Fact]
    public async Task SavePresetToDirectoryAsync_UsesNameAsFileNameAndCreatesDirectory()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var directory = temp.Combine("presets");

        var path = await service.SavePresetToDirectoryAsync(CustomPreset(), directory);

        Assert.Equal(Path.Combine(directory, "Mein Standard.json"), path);
        Assert.Equal("Mein Standard", (await service.LoadPresetAsync(path)).Name);
    }

    [Fact]
    public async Task ListPresetsAsync_MissingDirectory_ReturnsEmptyList()
    {
        using var temp = new TempDirectory();

        var entries = await CreateService(temp).ListPresetsAsync(temp.Combine("gibt-es-nicht"));

        Assert.Empty(entries);
    }

    [Fact]
    public async Task ListPresetsAsync_ReturnsValidPresetsAndReportsBrokenFilesInsteadOfHidingThem()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var directory = temp.Combine("presets");
        await service.SavePresetToDirectoryAsync(new CompliancePreset { Name = "B Preset" }, directory);
        await service.SavePresetToDirectoryAsync(new CompliancePreset { Name = "A Preset" }, directory);
        temp.CreateFile(Path.Combine("presets", "C kaputt.json"), "{ kein json");
        temp.CreateFile(Path.Combine("presets", "notizen.txt"), "wird ignoriert");

        var entries = await service.ListPresetsAsync(directory);

        // Sortiert nach Dateiname, .txt wird nicht erfasst
        Assert.Equal(
            new[] { "A Preset.json", "B Preset.json", "C kaputt.json" },
            entries.Select(e => Path.GetFileName(e.FilePath)).ToArray());

        Assert.Equal(new[] { "A Preset", "B Preset" }, entries.Where(e => e.IsValid).Select(e => e.Preset!.Name).ToArray());

        var broken = Assert.Single(entries, e => !e.IsValid);
        Assert.Null(broken.Preset);
        Assert.Contains("ungültiges JSON", broken.Error);
    }

    // ---------- Wirkung auf die Prüfung ----------

    [Fact]
    public async Task LoadedPreset_DrivesCheckFile_AndDisabledRulesStayDisabled()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp);
        var path = temp.Combine("preset.json");

        var info = new MkvFileInfo
        {
            FilePath = @"C:\movie.mkv",
            Tracks = [new MkvTrack { Id = 1, Type = TrackType.Audio, Language = "eng", IsDefault = true, Uid = 1 }]
        };

        var enabled = new CompliancePreset
        {
            Name = "Aktiv",
            Rules = [new ComplianceRule { Type = ComplianceRuleType.DefaultAudio, Language = "ger", IsEnabled = true }]
        };
        await service.SavePresetAsync(enabled, path);
        var withRule = service.CheckFile(info, (await service.LoadPresetAsync(path)).Rules);
        Assert.False(withRule.Passed);

        enabled.Rules[0].IsEnabled = false;
        await service.SavePresetAsync(enabled, path);
        var withoutRule = service.CheckFile(info, (await service.LoadPresetAsync(path)).Rules);
        Assert.True(withoutRule.Passed);
    }

    [Fact]
    public void ComplianceRuleClone_IsIndependentCopy()
    {
        var original = new ComplianceRule { Type = ComplianceRuleType.DefaultAudio, Language = "ger", IsEnabled = true };

        var copy = original.Clone();
        copy.IsEnabled = false;
        copy.Language = "eng";

        Assert.True(original.IsEnabled);
        Assert.Equal("ger", original.Language);
        Assert.Equal(ComplianceRuleType.DefaultAudio, copy.Type);
    }
}
