using RibbonWin.Core;

namespace RibbonWin.Core.Tests;

public class WorkspaceTests
{
    private static readonly Guid D = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid D2 = Guid.Parse("00000000-0000-0000-0000-0000000000d2");
    private static readonly StripKey Laptop = new(D, "LAPTOP");
    private static readonly StripKey Ext = new(D, "EXT");
    private static readonly string[] Both = ["LAPTOP", "EXT"];
    private static readonly string[] OnlyLaptop = ["LAPTOP"];

    private static nint[] Hwnds(Strip s) => s.Columns.Select(c => c.Hwnd).ToArray();

    private static Workspace Docked()
    {
        var ws = new Workspace();
        ws.Add(1, Laptop, 100, afterFocused: false);
        ws.Add(2, Ext, 200, afterFocused: false);
        ws.Add(3, Ext, 300, afterFocused: false);
        return ws;
    }

    [Fact]
    public void Add_AfterFocused_InsertsNextToFocus()
    {
        var ws = new Workspace();
        ws.Add(1, Laptop, 100, false);
        ws.Add(2, Laptop, 100, false);
        ws.Strips[Laptop].Focus(1);
        ws.Add(3, Laptop, 100, true);
        Assert.Equal(new nint[] { 1, 3, 2 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal(3, ws.Strips[Laptop].Focused!.Hwnd);
    }

    [Fact]
    public void Add_Duplicate_IsNoOp()
    {
        var ws = Docked();
        ws.Add(2, Laptop, 100, false);
        Assert.Equal(new nint[] { 1 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 2, 3 }, Hwnds(ws.Strips[Ext]));
    }

    [Fact]
    public void Find_ReturnsKeyStripColumn()
    {
        var ws = Docked();
        var found = ws.Find(3);
        Assert.NotNull(found);
        Assert.Equal(Ext, found.Key);
        Assert.Same(ws.Strips[Ext], found.Strip);
        Assert.Equal(3, found.Column.Hwnd);
    }

    [Fact]
    public void Find_Unknown_ReturnsNull() => Assert.Null(Docked().Find(99));

    [Fact]
    public void MonitorRemoved_AppendsWindowsToPrimaryInOrder()
    {
        var ws = Docked();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        Assert.Equal(new nint[] { 1, 2, 3 }, Hwnds(ws.Strips[Laptop]));
        Assert.False(ws.Strips.ContainsKey(Ext));
        Assert.Equal(1, ws.Strips[Laptop].Focused!.Hwnd);
        Assert.Equal("EXT", ws.HomeMonitorOf(2));
    }

    [Fact]
    public void MonitorReturned_SendsUntouchedWindowsHomeInOrderWithWidths()
    {
        var ws = Docked();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 1 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 2, 3 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal(200, ws.Strips[Ext].Columns[0].Width);
        Assert.Equal(300, ws.Strips[Ext].Columns[1].Width);
        Assert.Null(ws.HomeMonitorOf(2));
    }

    [Fact]
    public void MonitorReturned_UserMovedWindowStays()
    {
        var ws = Docked();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        ws.MoveToStrip(2, new StripKey(D2, "LAPTOP"));
        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 3 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal(new nint[] { 2 }, Hwnds(ws.Strips[new StripKey(D2, "LAPTOP")]));
        Assert.Equal(new nint[] { 1 }, Hwnds(ws.Strips[Laptop]));
    }

    [Fact]
    public void MonitorReturned_ClosedWindowIgnored()
    {
        var ws = Docked();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        Assert.True(ws.Remove(3));
        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 2 }, Hwnds(ws.Strips[Ext]));
    }

    [Fact]
    public void MonitorRemoved_PerDesktop()
    {
        var ws = new Workspace();
        ws.Add(1, new StripKey(D, "EXT"), 100, false);
        ws.Add(2, new StripKey(D2, "EXT"), 100, false);
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        Assert.Equal(new nint[] { 1 }, Hwnds(ws.Strips[new StripKey(D, "LAPTOP")]));
        Assert.Equal(new nint[] { 2 }, Hwnds(ws.Strips[new StripKey(D2, "LAPTOP")]));
        Assert.Equal(2, ws.Strips.Count);
    }

    [Fact]
    public void MoveToStrip_SameStrip_IsNoOpButClearsHome()
    {
        var ws = Docked();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        ws.MoveToStrip(2, Laptop);
        Assert.Equal(new nint[] { 1, 2, 3 }, Hwnds(ws.Strips[Laptop]));
        Assert.Null(ws.HomeMonitorOf(2));
    }

    [Fact]
    public void OnMonitorsChanged_ReturnsChangedKeys()
    {
        var ws = Docked();
        Assert.Equal(new[] { Laptop }, ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP"));
        var changed = ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(2, changed.Count);
        Assert.Contains(Laptop, changed);
        Assert.Contains(Ext, changed);
        Assert.Empty(ws.OnMonitorsChanged(Both, "LAPTOP"));
    }

    [Fact]
    public void OnMonitorsChanged_PrimaryNotPresent_Throws()
    {
        var ws = Docked();
        Assert.Throws<ArgumentException>(() => ws.OnMonitorsChanged(OnlyLaptop, "EXT"));
        Assert.Equal(new nint[] { 2, 3 }, Hwnds(ws.Strips[Ext]));
    }

    [Fact]
    public void SeededHome_IsHonoredWhenMonitorReturns()
    {
        // After a crash while undocked: every window is on the laptop, two of them remember EXT as home.
        var ws = new Workspace();
        ws.Add(1, Laptop, 100, afterFocused: false);
        ws.Add(2, Laptop, 200, afterFocused: false);
        ws.Add(3, Laptop, 300, afterFocused: false);
        ws.SeedHome(3, "EXT", 2);
        ws.SeedHome(2, "EXT", 1);
        Assert.Equal("EXT", ws.HomeMonitorOf(2));

        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 1 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 2, 3 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal(200, ws.Strips[Ext].Columns[0].Width);
        Assert.Null(ws.HomeMonitorOf(2));
    }

    [Fact]
    public void SeedHome_UnknownWindow_IsIgnored()
    {
        var ws = Docked();
        ws.SeedHome(99, "EXT", 0);
        Assert.Null(ws.HomeMonitorOf(99));
        Assert.Empty(ws.OnMonitorsChanged(Both, "LAPTOP"));
    }
}
