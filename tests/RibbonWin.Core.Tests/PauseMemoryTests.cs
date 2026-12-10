using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class PauseMemoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ribbonwin-tests-" + Guid.NewGuid().ToString("N"));
    private string StatePath => Path.Combine(_dir, "ui-state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // ---- ui-state.json: "paused" ----

    [Fact]
    public void UiState_Paused_DefaultsToFalse()
    {
        Assert.False(new UiState().Paused);
        Assert.False(UiStateStore.Load(StatePath).State.Paused); // no file: not paused
    }

    [Fact]
    public void UiState_Paused_RoundTrips_AsCamelCase()
    {
        UiStateStore.Save(StatePath, new UiState { TourSeen = true, Paused = true });
        var (state, error, _) = UiStateStore.Load(StatePath);
        Assert.Null(error);
        Assert.True(state.Paused);
        Assert.True(state.TourSeen);
        Assert.Contains("\"paused\": true", File.ReadAllText(StatePath));
    }

    [Fact]
    public void UiState_OlderFileWithoutPaused_IsNotPaused()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, "{ \"tourSeen\": true, \"altGrNoticed\": [] }");
        var (state, error, _) = UiStateStore.Load(StatePath);
        Assert.Null(error);
        Assert.True(state.TourSeen);
        Assert.False(state.Paused);
    }

    [Fact]
    public void UiState_UnreadablePaused_IsAnError_AndNotPaused()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, "{ \"paused\": \"yes\" }");
        var (state, error, _) = UiStateStore.Load(StatePath);
        Assert.NotNull(error);
        Assert.False(state.Paused); // tolerant: tiling starts
    }

    // ---- Startup ----

    [Fact]
    public void Decide_NothingSaved_Tiles() =>
        Assert.Equal(StartupMode.Tile, PauseMemory.Decide(firstRun: false, savedPaused: false, stateFileExists: false));

    [Fact]
    public void Decide_SavedPaused_StartsPaused() =>
        Assert.Equal(StartupMode.Paused, PauseMemory.Decide(firstRun: false, savedPaused: true, stateFileExists: false));

    [Fact]
    public void Decide_FirstRun_StartsPausedForTheTour() =>
        Assert.Equal(StartupMode.FirstRunPaused, PauseMemory.Decide(firstRun: true, savedPaused: false, stateFileExists: false));

    [Fact]
    public void Decide_FirstRunWinsOverASavedPause() =>
        Assert.Equal(StartupMode.FirstRunPaused, PauseMemory.Decide(firstRun: true, savedPaused: true, stateFileExists: false));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decide_CrashStateFile_WhileTiling_AdoptsIt(bool firstRun) =>
        // Unchanged: adopting the state file is how windows parked by a crash come back.
        Assert.Equal(StartupMode.Tile, PauseMemory.Decide(firstRun, savedPaused: false, stateFileExists: true));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decide_CrashStateFile_WhilePaused_RestoresOriginalsAndStaysPaused(bool firstRun) =>
        Assert.Equal(StartupMode.PausedRestoringCrash, PauseMemory.Decide(firstRun, savedPaused: true, stateFileExists: true));

    [Theory]
    [InlineData(StartupMode.Tile, false)]
    [InlineData(StartupMode.FirstRunPaused, true)]
    [InlineData(StartupMode.Paused, true)]
    [InlineData(StartupMode.PausedRestoringCrash, true)]
    public void StartsPaused(StartupMode mode, bool paused) => Assert.Equal(paused, PauseMemory.StartsPaused(mode));
}
