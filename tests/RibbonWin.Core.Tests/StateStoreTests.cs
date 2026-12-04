using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class StateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ribbonwin-tests-" + Guid.NewGuid().ToString("N"));

    private string PathIn(string name) => Path.Combine(_dir, name);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static WindowState Make(long hwnd = 100, string process = "notepad", string cls = "Notepad") =>
        new(hwnd, process, cls, new Rect(10, 20, 800, 600), true, Guid.NewGuid(), @"\.\DISPLAY1", @"\.\DISPLAY2", 3, 0.5);

    [Fact]
    public void SaveLoad_RoundTrip()
    {
        var path = PathIn("sub/state.json");
        var states = new[] { Make(1), Make(2, "code", "Chrome_WidgetWin_1") with { HomeMonitor = null, WasMaximized = false } };

        StateStore.Save(path, states);
        var loaded = StateStore.Load(path);

        Assert.Equal(states, loaded);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void Save_OverwritesExistingFile()
    {
        var path = PathIn("state.json");
        StateStore.Save(path, [Make(1)]);
        StateStore.Save(path, [Make(2)]);

        Assert.Equal(2, Assert.Single(StateStore.Load(path)).Hwnd);
    }

    [Fact]
    public void Load_Missing_ReturnsEmpty() => Assert.Empty(StateStore.Load(PathIn("nope.json")));

    [Fact]
    public void Load_Corrupt_ReturnsEmpty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PathIn("state.json"), "{not json");

        Assert.Empty(StateStore.Load(PathIn("state.json")));
    }

    [Fact]
    public void Load_LiteralNull_ReturnsEmpty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PathIn("state.json"), "null");

        Assert.Empty(StateStore.Load(PathIn("state.json")));
    }

    [Fact]
    public void Delete_RemovesFile_AndMissingIsNoOp()
    {
        var path = PathIn("state.json");
        StateStore.Save(path, [Make()]);
        StateStore.Delete(path);
        Assert.False(File.Exists(path));
        StateStore.Delete(path);
    }

    [Fact]
    public void Match_SameHwndDifferentProcess_ReturnsNull() =>
        Assert.Null(StateStore.Match([Make(5, "notepad", "Notepad")], 5, "calc", "Notepad"));

    [Fact]
    public void Match_AllEqual_ReturnsState()
    {
        var s = Make(5);
        Assert.Same(s, StateStore.Match([Make(6), s], 5, "notepad", "Notepad"));
    }

    [Fact]
    public void Match_CaseInsensitive()
    {
        var s = Make(5, "Notepad", "NOTEPAD");
        Assert.Same(s, StateStore.Match([s], 5, "nOTEPAD", "notepad"));
    }

    [Fact]
    public void Match_DifferentHwnd_ReturnsNull() =>
        Assert.Null(StateStore.Match([Make(5)], 6, "notepad", "Notepad"));
    [Fact]
    public void SaveLoad_UntiledEntry_RoundTrips()
    {
        var path = PathIn("state.json");
        var tiled = Make(1);
        var untiled = Make(7) with { Tiled = false, Monitor = "", HomeMonitor = null, Order = -1 };
        StateStore.Save(path, [tiled, untiled]);
        Assert.Equal([tiled, untiled], StateStore.Load(path).ToArray());
    }

    [Fact]
    public void Load_EntryWithoutTiledField_IsTiled()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PathIn("state.json"), """
            [{"hwnd":5,"processName":"notepad","className":"Notepad","original":{"x":1,"y":2,"width":3,"height":4},
              "wasMaximized":false,"desktop":"11111111-1111-1111-1111-111111111111","monitor":"m","homeMonitor":null,
              "order":0,"width":0.5}]
            """);
        Assert.True(Assert.Single(StateStore.Load(PathIn("state.json"))).Tiled);
    }

    [Fact]
    public void StateStore_OldJsonWithoutFlag_LoadsFalse()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PathIn("state.json"), """
            [{"hwnd":5,"processName":"notepad","className":"Notepad","original":{"x":1,"y":2,"width":3,"height":4},
              "wasMaximized":false,"desktop":"11111111-1111-1111-1111-111111111111","monitor":"m","homeMonitor":null,
              "order":1,"width":0.5,"tiled":true}]
            """);
        var loaded = Assert.Single(StateStore.Load(PathIn("state.json")));
        Assert.False(loaded.StackedOnPrevious);
        Assert.Equal(1, loaded.Order);
        Assert.False(Make().StackedOnPrevious); // the default for new records too
    }

    [Fact]
    public void StateStore_RoundTripsFlag()
    {
        var path = PathIn("state.json");
        var top = Make(1);
        var stacked = Make(2) with { Order = 4, StackedOnPrevious = true };
        StateStore.Save(path, [top, stacked]);

        var loaded = StateStore.Load(path);
        Assert.Equal([top, stacked], loaded.ToArray());
        Assert.False(loaded[0].StackedOnPrevious);
        Assert.True(loaded[1].StackedOnPrevious);
        Assert.Contains("\"stackedOnPrevious\": true", File.ReadAllText(path));
    }

    private static readonly Guid Desk = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static WindowState Saved(long hwnd, int order, bool stacked, string monitor = "m", Guid? desktop = null) =>
        Make(hwnd) with { Order = order, StackedOnPrevious = stacked, Monitor = monitor, Desktop = desktop ?? Desk };

    [Fact]
    public void StacksToRestore_AllMatched_MapsEachStackedWindowToTheOneAboveIt()
    {
        // [1] [2 3 4] [5]
        var saved = new[] { Saved(1, 0, false), Saved(2, 1, false), Saved(3, 2, true), Saved(4, 3, true), Saved(5, 4, false) };
        var map = StateStore.StacksToRestore(saved, [1, 2, 3, 4, 5]);
        Assert.Equal(new Dictionary<long, long> { [3] = 2, [4] = 3 }, map);
    }

    [Fact]
    public void StacksToRestore_SkipsUnmatchedWindowsInsideAStack()
    {
        // [1 2 3]: 2 is gone, 3 stacks under 1.
        var saved = new[] { Saved(1, 0, false), Saved(2, 1, true), Saved(3, 2, true) };
        Assert.Equal(new Dictionary<long, long> { [3] = 1 }, StateStore.StacksToRestore(saved, [1, 3]));
    }

    [Fact]
    public void StacksToRestore_GoneTop_NextBecomesTopAndKeepsTheRest()
    {
        // [0] [1 2 3]: 1 is gone, 2 is the new top (not stacked on 0), 3 stacks under 2.
        var saved = new[] { Saved(0, 0, false), Saved(1, 1, false), Saved(2, 2, true), Saved(3, 3, true) };
        Assert.Equal(new Dictionary<long, long> { [3] = 2 }, StateStore.StacksToRestore(saved, [0, 2, 3]));
    }

    [Fact]
    public void StacksToRestore_PerStrip_OrderedByOrder_IgnoresUntiled()
    {
        var other = Guid.NewGuid();
        var saved = new[]
        {
            Saved(3, 1, true), Saved(1, 0, false),                     // listed out of order
            Saved(4, 0, true, monitor: "n"),                            // first of its strip: never stacked
            Saved(5, 1, true, desktop: other), Saved(6, 0, false, desktop: other),
            Make(7) with { Tiled = false, Order = -1, StackedOnPrevious = true, Monitor = "m", Desktop = Desk },
        };
        var map = StateStore.StacksToRestore(saved, [1, 3, 4, 5, 6, 7]);
        Assert.Equal(new Dictionary<long, long> { [3] = 1, [5] = 6 }, map);
    }
}
