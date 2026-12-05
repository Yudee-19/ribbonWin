using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ribbonwin-tests-" + Guid.NewGuid().ToString("N"));

    private string PathIn(string name) => Path.Combine(_dir, name);

    private string WriteFile(string json)
    {
        Directory.CreateDirectory(_dir);
        var p = PathIn("settings.json");
        File.WriteAllText(p, json);
        return p;
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Load_MissingFile_WritesDefaults()
    {
        var path = PathIn("sub/settings.json");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.True(File.Exists(path));
        Assert.Equal(8, s.Gap);
        Assert.Equal(SettingsStore.Serialize(Settings.Defaults), File.ReadAllText(path));
    }

    [Fact]
    public void Load_InvalidJson_ReturnsFallbackAndError()
    {
        var path = WriteFile("{ not json");
        var fallback = Settings.Defaults with { Gap = 3 };
        var (s, err) = SettingsStore.Load(path, fallback);
        Assert.Same(fallback, s);
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void Load_OutOfRangeGap_ReturnsFallbackAndError()
    {
        var path = WriteFile("""{"gap": 101}""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Equal(8, s.Gap);
        Assert.Contains("gap", err);
    }

    [Theory]
    [InlineData("""{"edgeSliver": 0}""", "edgeSliver")]
    [InlineData("""{"widthSteps": []}""", "widthSteps")]
    [InlineData("""{"widthSteps": [0.5, 0.3]}""", "widthSteps")]
    [InlineData("""{"widthSteps": [0.5, 1.5]}""", "widthSteps")]
    [InlineData("""{"defaultWidth": 0}""", "defaultWidth")]
    public void Load_InvalidValues_NameBadField(string json, string field)
    {
        var (_, err) = SettingsStore.Load(WriteFile(json), Settings.Defaults);
        Assert.Contains(field, err);
    }

    [Fact]
    public void Load_PartialFile_FillsMissingFromDefaults()
    {
        var path = WriteFile("""{"gap": 4}""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(4, s.Gap);
        Assert.Equal(Settings.Defaults.Hotkeys, s.Hotkeys);
        Assert.Equal(Settings.Defaults.Ignore, s.Ignore);
        Assert.Equal(Settings.Defaults.WidthSteps, s.WidthSteps);
    }

    [Fact]
    public void Load_PartialHotkeys_MergesPerKey()
    {
        var path = WriteFile("""{"hotkeys": {"cycleWidth": "Ctrl+Alt+W"}}""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal("Ctrl+Alt+W", s.Hotkeys["cycleWidth"]);
        Assert.Equal("Ctrl+Alt+Left", s.Hotkeys["focusLeft"]);
        Assert.Equal(Settings.Defaults.Hotkeys.Count, s.Hotkeys.Count);
    }

    [Fact]
    public void RoundTrip_SerializeThenLoad_Equal()
    {
        var original = Settings.Defaults with { Gap = 20, WidthSteps = [0.25, 0.75, 1.0] };
        var path = WriteFile(SettingsStore.Serialize(original));
        var (loaded, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(SettingsStore.Serialize(original), SettingsStore.Serialize(loaded));
    }

    [Fact]
    public void Defaults_GesturesOn_Sensitivity1_5()
    {
        Assert.True(Settings.Defaults.Gestures);
        Assert.Equal(1.5, Settings.Defaults.GestureSensitivity);
    }

    [Theory]
    [InlineData("""{"gestureSensitivity": 0.1}""")]
    [InlineData("""{"gestureSensitivity": 6}""")]
    public void Load_SensitivityOutOfRange_FallbackAndError(string json)
    {
        var fallback = Settings.Defaults with { Gap = 3 };
        var (s, err) = SettingsStore.Load(WriteFile(json), fallback);
        Assert.Same(fallback, s);
        Assert.Contains("gestureSensitivity", err);
    }

    [Fact]
    public void PartialFile_KeepsGestureDefaults()
    {
        var (s, err) = SettingsStore.Load(WriteFile("""{"gap": 4}"""), Settings.Defaults);
        Assert.Null(err);
        Assert.True(s.Gestures);
        Assert.Equal(1.5, s.GestureSensitivity);
    }

    [Fact]
    public void PartialFile_KeepsNewDefaults()
    {
        var path = WriteFile("{ \"hotkeys\": { \"focusLeft\": \"Ctrl+Alt+A\" } }");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal("Ctrl+Alt+A", s.Hotkeys["focusLeft"]);
        Assert.Equal("Ctrl+Alt+Shift+4", s.Hotkeys["layoutFour"]);
        Assert.Equal("Ctrl+Alt+Shift+Backspace", s.Hotkeys["layoutBack"]);
        Assert.Equal("Ctrl+Alt+K", s.Hotkeys["stackLeft"]);
    }

    [Fact]
    public void Load_V1_MigratesOnlyOldDefaults()
    {
        var path = WriteFile("""{ "hotkeys": { "focusUp": "Ctrl+Alt+Up", "focusDown": "ctrl+alt+down", "stackLeft": "Ctrl+Alt+S", "unstack": "Ctrl+Alt+Shift+S", "focusLeft": "Ctrl+Alt+Left" } }""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(3, s.Version);
        Assert.Equal("Ctrl+Alt+Shift+Up", s.Hotkeys["focusUp"]);
        Assert.Equal("Ctrl+Alt+Shift+Down", s.Hotkeys["focusDown"]);
        Assert.Equal("Ctrl+Alt+K", s.Hotkeys["stackLeft"]);
        Assert.Equal("Ctrl+Alt+Shift+K", s.Hotkeys["unstack"]);
        Assert.Equal("Ctrl+Alt+Left", s.Hotkeys["focusLeft"]);
        // Written back, with a version, and loading again changes nothing.
        var text = File.ReadAllText(path);
        Assert.Contains("\"version\": 3", text);
        Assert.False(File.Exists(path + ".tmp"));
        var (again, _) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Equal(s.Hotkeys, again.Hotkeys);
    }

    [Fact]
    public void Load_V1_KeepsUserChanged()
    {
        var path = WriteFile("""{ "hotkeys": { "focusUp": "Ctrl+Alt+U", "stackLeft": "Ctrl+Alt+S" } }""");
        var (s, _) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Equal("Ctrl+Alt+U", s.Hotkeys["focusUp"]);
        Assert.Equal("Ctrl+Alt+K", s.Hotkeys["stackLeft"]);
        Assert.Equal("Ctrl+Alt+Shift+Down", s.Hotkeys["focusDown"]); // absent -> new default
    }

    [Fact]
    public void Load_V2_DoesNotMigrate()
    {
        var path = WriteFile("""{ "version": 2, "hotkeys": { "focusUp": "Ctrl+Alt+Up" } }""");
        var (s, _) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Equal("Ctrl+Alt+Up", s.Hotkeys["focusUp"]);
    }

    [Fact]
    public void Defaults_NoDuplicates()
    {
        var (ok, errors) = HotkeyParser.ParseAll(Settings.Defaults.Hotkeys);
        Assert.Empty(errors);
        Assert.Equal(ok.Count, ok.Values.Distinct().Count());
        Assert.Equal("Ctrl+Alt+Shift+Up", Settings.Defaults.Hotkeys["focusUp"]);
    }

    [Fact]
    public void AltWheel_DefaultTrue_Validated()
    {
        Assert.True(Settings.Defaults.AltWheel);
        var (s, err) = SettingsStore.Load(WriteFile("""{ "version": 2, "altWheel": false }"""), Settings.Defaults);
        Assert.Null(err);
        Assert.False(s.AltWheel);
        var (_, err2) = SettingsStore.Load(WriteFile("""{ "version": 2, "altWheel": "maybe" }"""), Settings.Defaults);
        Assert.NotNull(err2);
    }

    [Fact]
    public void Load_V1_MigratesSpacedAndReorderedVariants()
    {
        var path = WriteFile("""{ "hotkeys": { "focusUp": "Ctrl + Alt + Up", "focusDown": "Alt+Ctrl+Down", "stackLeft": "Control+Alt+S" } }""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal("Ctrl+Alt+Shift+Up", s.Hotkeys["focusUp"]);
        Assert.Equal("Ctrl+Alt+Shift+Down", s.Hotkeys["focusDown"]);
        Assert.Equal("Ctrl+Alt+K", s.Hotkeys["stackLeft"]);
    }

    [Fact]
    public void Load_V1_SkipsMigrationThatWouldCollide()
    {
        // The user already put another action on Ctrl+Alt+K, so stackLeft keeps its old key.
        var path = WriteFile("""{ "hotkeys": { "cycleWidth": "Ctrl+Alt+K", "stackLeft": "Ctrl+Alt+S" } }""");
        var (s, err) = SettingsStore.Load(path, Settings.Defaults);
        Assert.Null(err);
        Assert.Equal("Ctrl+Alt+S", s.Hotkeys["stackLeft"]);
        Assert.Equal("Ctrl+Alt+K", s.Hotkeys["cycleWidth"]);
    }
    [Fact]
    public void PausedSwipes_DefaultsToSwitchApps_AndMissingKeyMerges()
    {
        Assert.Equal(PausedSwipes.SwitchApps, Settings.Defaults.PausedSwipes);
        var (s, err) = SettingsStore.Load(WriteFile("""{"gap": 4}"""), Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(PausedSwipes.SwitchApps, s.PausedSwipes);
    }

    [Theory]
    [InlineData("nothing", PausedSwipes.Nothing)]
    [InlineData("switchApps", PausedSwipes.SwitchApps)]
    [InlineData("switchDesktops", PausedSwipes.SwitchDesktops)]
    [InlineData("audio", PausedSwipes.Audio)]
    [InlineData("SwitchDesktops", PausedSwipes.SwitchDesktops)]
    public void PausedSwipes_ReadsCamelCaseNames(string value, PausedSwipes expected)
    {
        var (s, err) = SettingsStore.Load(WriteFile($$"""{"pausedSwipes": "{{value}}"}"""), Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(expected, s.PausedSwipes);
    }

    [Fact]
    public void PausedSwipes_SerializesCamelCase()
    {
        Assert.Contains("\"pausedSwipes\": \"switchDesktops\"", SettingsStore.Serialize(Settings.Defaults with { PausedSwipes = PausedSwipes.SwitchDesktops }));
        Assert.Contains("\"pausedSwipes\": \"switchApps\"", SettingsStore.Serialize(Settings.Defaults));
    }

    [Theory]
    [InlineData("""{"pausedSwipes": "volume"}""")]
    [InlineData("""{"pausedSwipes": ""}""")]
    [InlineData("""{"pausedSwipes": 2}""")]
    [InlineData("""{"pausedSwipes": null}""")]
    public void PausedSwipes_Invalid_FallbackAndErrorNamesField(string json)
    {
        var fallback = Settings.Defaults with { Gap = 3 };
        var (s, err) = SettingsStore.Load(WriteFile(json), fallback);
        Assert.Same(fallback, s);
        Assert.Contains("pausedSwipes", err);
    }

    [Fact]
    public void PausedSwipes_RoundTrips()
    {
        var original = Settings.Defaults with { PausedSwipes = PausedSwipes.Audio };
        var (loaded, err) = SettingsStore.Load(WriteFile(SettingsStore.Serialize(original)), Settings.Defaults);
        Assert.Null(err);
        Assert.Equal(PausedSwipes.Audio, loaded.PausedSwipes);
    }
}
