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

    private static bool[] Flags(Strip s) => s.Columns.Select(c => c.StackedOnPrevious).ToArray();

    /// <summary>LAPTOP [1] [5 6]; EXT [2 3] [4] with the [2 3] stack at 0.75 and [5 6] at 0.25.</summary>
    private static Workspace DockedWithStacks()
    {
        var ws = new Workspace();
        ws.Add(1, Laptop, 0.5, afterFocused: false);
        ws.Add(5, Laptop, 0.25, afterFocused: false);
        ws.Add(6, Laptop, 0.5, afterFocused: false);
        ws.Add(2, Ext, 0.75, afterFocused: false);
        ws.Add(3, Ext, 0.5, afterFocused: false);
        ws.Add(4, Ext, 1.0, afterFocused: false);
        Assert.True(ws.Strips[Laptop].StackIntoLeft(6));
        Assert.True(ws.Strips[Ext].StackIntoLeft(3));
        return ws;
    }

    [Fact]
    public void Undock_MergesGroupsIntact()
    {
        var ws = DockedWithStacks();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        var s = ws.Strips[Laptop];
        Assert.Equal(new nint[] { 1, 5, 6, 2, 3, 4 }, Hwnds(s));
        Assert.Equal([false, false, true, false, true, false], Flags(s));
        Assert.Equal([0.5, 0.25, 0.25, 0.75, 0.75, 1.0], s.Columns.Select(c => c.Width).ToArray());
        Assert.Equal(4, s.Groups.Count);
    }

    [Fact]
    public void Redock_ReturnsGroupsIntact()
    {
        var ws = DockedWithStacks();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");
        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 1, 5, 6 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal([false, false, true], Flags(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 2, 3, 4 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, true, false], Flags(ws.Strips[Ext]));
        Assert.Equal([0.75, 0.75, 1.0], ws.Strips[Ext].Columns.Select(c => c.Width).ToArray());
        Assert.Null(ws.HomeMonitorOf(3));
    }

    [Fact]
    public void Redock_GroupFollowsItsFirstWindowsHome()
    {
        var ws = DockedWithStacks();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");   // [1] [5 6] [2 3] [4]
        var s = ws.Strips[Laptop];
        Assert.True(s.StackIntoLeft(4));               // [1] [5 6] [2 3 4]
        Assert.True(s.Unstack(2));                     // [1] [5 6] [3 4] [2]
        Assert.True(s.StackIntoLeft(5));               // [1 5] [6] [3 4] [2]: 1, 5 and 6 have no home
        Assert.Equal(new nint[] { 1, 5, 6, 3, 4, 2 }, Hwnds(s));
        ws.OnMonitorsChanged(Both, "LAPTOP");
        // [3 4] goes home whole (its first window's home is EXT); 2 alone; the laptop's groups stay.
        Assert.Equal(new nint[] { 1, 5, 6 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal([false, true, false], Flags(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 2, 3, 4 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, true], Flags(ws.Strips[Ext]));
    }

    [Fact]
    public void Redock_StackedUnderAWindowWithoutHome_Stays()
    {
        var ws = DockedWithStacks();
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP");   // [1] [5 6] [2 3] [4]
        var s = ws.Strips[Laptop];
        s.MoveTo(4, 0);                                // [4] [1] [5 6] [2 3]
        Assert.True(s.StackIntoLeft(1));               // [4 1] [5 6] [2 3]
        s.MoveTo(2, 0);                                // [2 3] [4 1] [5 6]
        Assert.True(s.StackIntoLeft(4));               // [2 3 4] [1] [5 6]
        s.MoveTo(1, 0);                                // [1] [2 3 4] [5 6]
        Assert.True(s.StackIntoLeft(2));               // [1 2] [3 4] [5 6]: 2 is stacked under 1 (no home)
        ws.OnMonitorsChanged(Both, "LAPTOP");
        Assert.Equal(new nint[] { 1, 2, 5, 6 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal([false, true, false, true], Flags(ws.Strips[Laptop]));
        Assert.Equal(new nint[] { 3, 4 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, true], Flags(ws.Strips[Ext]));
        Assert.Null(ws.HomeMonitorOf(2));
        Assert.Null(ws.HomeMonitorOf(4));
    }

    [Fact]
    public void MoveToStrip_StackedWindow_LeavesStack_ArrivesAsColumn()
    {
        var ws = DockedWithStacks();
        ws.Add(7, Ext, 0.5, afterFocused: false);
        Assert.True(ws.Strips[Ext].StackIntoLeft(7)); // EXT [2 3] [4 7]
        ws.MoveToStrip(3, Laptop);
        Assert.Equal(new nint[] { 2, 4, 7 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, true], Flags(ws.Strips[Ext]));
        Assert.Equal(new nint[] { 1, 5, 6, 3 }, Hwnds(ws.Strips[Laptop]));
        Assert.Equal([false, false, true, false], Flags(ws.Strips[Laptop]));
        Assert.Equal(3, ws.Strips[Laptop].Focused!.Hwnd);

        ws.MoveToStrip(4, Laptop);                     // a stack's top: its own column; 7 stays as a column
        Assert.Equal(new nint[] { 2, 7 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false], Flags(ws.Strips[Ext]));
        Assert.Equal([false, false, true, false, false], Flags(ws.Strips[Laptop]));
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

public class MinimizedSlotTests
{
    private static readonly Guid D = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly StripKey Laptop = new(D, "LAPTOP");
    private static readonly StripKey Ext = new(D, "EXT");
    private static readonly string[] OnlyLaptop = ["LAPTOP"];

    private static nint[] Hwnds(Strip s) => s.Columns.Select(c => c.Hwnd).ToArray();
    private static double[] Widths(Strip s) => s.Columns.Select(c => c.Width).ToArray();

    /// <summary>[1, 2, 3, 4] on the external monitor with distinct widths.</summary>
    private static Workspace Four()
    {
        var ws = new Workspace();
        ws.Add(1, Ext, 0.5, afterFocused: false);
        ws.Add(2, Ext, 1.0 / 3, afterFocused: false);
        ws.Add(3, Ext, 2.0 / 3, afterFocused: false);
        ws.Add(4, Ext, 1.0, afterFocused: false);
        return ws;
    }

    private static readonly nint[] Original = [1, 2, 3, 4];
    private static readonly double[] OriginalWidths = [0.5, 1.0 / 3, 2.0 / 3, 1.0];

    public static TheoryData<int[], int[]> MinimizeAndRestoreOrders => new()
    {
        { [1, 2, 3, 4], [4, 3, 2, 1] },
        { [1, 2, 3, 4], [1, 2, 3, 4] },
        { [4, 3, 2, 1], [1, 2, 3, 4] },
        { [2, 4, 1, 3], [3, 1, 4, 2] },
        { [3, 1, 4, 2], [2, 4, 3, 1] },
        { [1, 3, 2, 4], [3, 1, 2, 4] },
    };

    [Theory]
    [MemberData(nameof(MinimizeAndRestoreOrders))]
    public void MinimizeAll_RestoreInAnyOrder_OriginalOrderAndWidths(int[] minimizeOrder, int[] restoreOrder)
    {
        var ws = Four();
        foreach (var h in minimizeOrder) Assert.True(ws.Minimize(h));
        Assert.Empty(ws.Strips[Ext].Columns);

        foreach (var h in restoreOrder) Assert.True(ws.TryRestore(h, Ext, maximizedNow: false));

        Assert.Equal(Original, Hwnds(ws.Strips[Ext]));
        Assert.Equal(OriginalWidths, Widths(ws.Strips[Ext]));
    }

    [Fact]
    public void AllPermutations_RoundTrip()
    {
        static IEnumerable<int[]> Perms(int[] items) => items.Length <= 1
            ? [items]
            : items.SelectMany(x => Perms(items.Where(y => y != x).ToArray()).Select(p => new[] { x }.Concat(p).ToArray()));

        foreach (var down in Perms([1, 2, 3, 4]))
        foreach (var up in Perms([1, 2, 3, 4]))
        {
            var ws = Four();
            foreach (var h in down) ws.Minimize(h);
            foreach (var h in up) ws.TryRestore(h, Ext, maximizedNow: false);
            Assert.Equal(Original, Hwnds(ws.Strips[Ext]));
        }
    }

    [Fact]
    public void MinimizeMiddle_Restore_BackInItsSlot_Focused()
    {
        var ws = Four();
        ws.Minimize(2);
        Assert.Equal([1, 3, 4], Hwnds(ws.Strips[Ext]));
        Assert.True(ws.TryRestore(2, Ext, maximizedNow: false));
        Assert.Equal(Original, Hwnds(ws.Strips[Ext]));
        Assert.Equal(1.0 / 3, ws.Strips[Ext].Columns[1].Width);
        Assert.Equal(2, ws.Strips[Ext].Focused!.Hwnd);
    }

    [Fact]
    public void MinimizeTwoSeparately_RestoreInAnyOrder_BothBackInSlots()
    {
        var ws = Four();
        ws.Minimize(2);
        ws.Minimize(4);
        ws.TryRestore(4, Ext, false);
        ws.TryRestore(2, Ext, false);
        Assert.Equal(Original, Hwnds(ws.Strips[Ext]));
    }

    [Fact]
    public void NewWindowWhileMinimized_SlotStaysNextToItsLeftNeighbour()
    {
        var ws = Four();
        ws.Minimize(3);
        ws.Add(5, Ext, 0.5, afterFocused: false); // appended: [1, 2, 4, 5]
        ws.TryRestore(3, Ext, false);
        Assert.Equal([1, 2, 3, 4, 5], Hwnds(ws.Strips[Ext]));
    }

    [Fact]
    public void Maximized_KeptOnlyIfStillMaximized()
    {
        var ws = Four();
        ws.Find(2)!.Column.IsMaximized = true;
        ws.Find(3)!.Column.IsMaximized = true;
        ws.Minimize(2);
        ws.Minimize(3);
        ws.TryRestore(2, Ext, maximizedNow: true);
        ws.TryRestore(3, Ext, maximizedNow: false);
        Assert.True(ws.Find(2)!.Column.IsMaximized);
        Assert.False(ws.Find(3)!.Column.IsMaximized);
    }

    [Fact]
    public void SlotOf_ReportsKeyAndIsDroppedByRestore()
    {
        var ws = Four();
        ws.Minimize(2);
        Assert.Equal(Ext, ws.SlotOf(2)!.Key);
        ws.TryRestore(2, Ext, false);
        Assert.Null(ws.SlotOf(2));
        Assert.False(ws.TryRestore(2, Ext, false)); // no slot any more
    }

    [Fact]
    public void Restore_AfterStripVanished_FallsBack()
    {
        var ws = Four();
        ws.Add(9, Laptop, 0.5, afterFocused: false);
        ws.Minimize(2);
        ws.OnMonitorsChanged(OnlyLaptop, "LAPTOP"); // the EXT strip is gone
        Assert.False(ws.TryRestore(2, Ext, false));
        Assert.Null(ws.SlotOf(2));
        Assert.Null(ws.Find(2));
    }

    [Fact]
    public void Restore_IntoAnotherStrip_FallsBack()
    {
        var ws = Four();
        ws.Add(9, Laptop, 0.5, afterFocused: false);
        ws.Minimize(2);
        Assert.False(ws.TryRestore(2, Laptop, false));
        Assert.Null(ws.SlotOf(2));
        Assert.Null(ws.Find(2));
    }

    [Fact]
    public void Forget_DropsSlot()
    {
        var ws = Four();
        ws.Minimize(2);
        ws.Forget(2);
        Assert.False(ws.TryRestore(2, Ext, false));
    }

    [Fact]
    public void AddedElsewhere_DropsSlot()
    {
        var ws = Four();
        ws.Minimize(2);
        ws.Add(2, Laptop, 0.5, afterFocused: false);
        Assert.Null(ws.SlotOf(2));
        Assert.Equal(Laptop, ws.Find(2)!.Key);
    }

    [Fact]
    public void Remove_DropsSlot()
    {
        var ws = Four();
        ws.Minimize(2);
        ws.Remove(2);
        Assert.Null(ws.SlotOf(2));
    }

    [Fact]
    public void Minimize_UnknownWindow_False() => Assert.False(Four().Minimize(42));

    private static bool[] Flags(Strip s) => s.Columns.Select(c => c.StackedOnPrevious).ToArray();

    private static IEnumerable<int[]> Perms(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(x => Perms(items.Where(y => y != x).ToArray()).Select(p => new[] { x }.Concat(p).ToArray()));

    /// <summary>[1] [2 3 4] [5] on the external monitor: widths 0.5, 0.75 (the stack), 1.0.</summary>
    private static Workspace WithStack()
    {
        var ws = new Workspace();
        ws.Add(1, Ext, 0.5, afterFocused: false);
        ws.Add(2, Ext, 0.75, afterFocused: false);
        ws.Add(3, Ext, 1.0 / 3, afterFocused: false);
        ws.Add(4, Ext, 2.0 / 3, afterFocused: false);
        ws.Add(5, Ext, 1.0, afterFocused: false);
        Assert.True(ws.Strips[Ext].StackIntoLeft(3));
        Assert.True(ws.Strips[Ext].StackIntoLeft(4));
        return ws;
    }

    private static readonly nint[] StackOrder = [1, 2, 3, 4, 5];
    private static readonly bool[] StackFlags = [false, false, true, true, false];
    private static readonly double[] StackWidths = [0.5, 0.75, 0.75, 0.75, 1.0];

    public static TheoryData<int[]> RestoreOrders()
    {
        var data = new TheoryData<int[]>();
        foreach (var p in Perms([1, 2, 3, 4, 5])) data.Add(p);
        return data;
    }

    [Theory]
    [MemberData(nameof(RestoreOrders))]
    public void WinD_AllMinimized_RestoreAnyOrder_SameStacks(int[] restoreOrder)
    {
        foreach (var minimizeOrder in Perms([1, 2, 3, 4, 5]))
        {
            var ws = WithStack();
            foreach (var h in minimizeOrder) Assert.True(ws.Minimize(h));
            Assert.Empty(ws.Strips[Ext].Columns);

            foreach (var h in restoreOrder)
            {
                Assert.True(ws.TryRestore(h, Ext, maximizedNow: false));
                Assert.Equal(h, ws.Strips[Ext].Focused!.Hwnd);
            }

            var s = ws.Strips[Ext];
            Assert.Equal(StackOrder, Hwnds(s));
            Assert.Equal(StackFlags, Flags(s));
            Assert.Equal(StackWidths, Widths(s));
        }
    }

    [Fact]
    public void WinD_TwoStacks_RestoreAnyOrder_SameStacks()
    {
        // [1 2] [3] [4 5 6]
        static Workspace Make()
        {
            var ws = new Workspace();
            for (int h = 1; h <= 6; h++) ws.Add(h, Ext, h / 10.0, afterFocused: false);
            ws.Strips[Ext].StackIntoLeft(2);
            ws.Strips[Ext].StackIntoLeft(5);
            ws.Strips[Ext].StackIntoLeft(6);
            return ws;
        }
        int[][] minimizeOrders = [[1, 2, 3, 4, 5, 6], [6, 5, 4, 3, 2, 1], [2, 5, 1, 6, 3, 4], [4, 1, 6, 2, 5, 3]];
        foreach (var down in minimizeOrders)
        foreach (var up in Perms([1, 2, 3, 4, 5, 6]))
        {
            var ws = Make();
            foreach (var h in down) ws.Minimize(h);
            foreach (var h in up) Assert.True(ws.TryRestore(h, Ext, false));
            var s = ws.Strips[Ext];
            Assert.Equal(new nint[] { 1, 2, 3, 4, 5, 6 }, Hwnds(s));
            Assert.Equal([false, true, false, false, true, true], Flags(s));
            Assert.Equal([0.1, 0.1, 0.3, 0.4, 0.4, 0.4], Widths(s));
        }
    }

    [Fact]
    public void Minimize_StackMember_RestoresIntoStack()
    {
        foreach (nint h in new nint[] { 2, 3, 4 })
        {
            var ws = WithStack();
            ws.Minimize(h);
            Assert.Equal(2, ws.Strips[Ext].Groups.Count(g => g.Count == 1)); // [1] and [5]
            Assert.True(ws.TryRestore(h, Ext, false));
            Assert.Equal(StackOrder, Hwnds(ws.Strips[Ext]));
            Assert.Equal(StackFlags, Flags(ws.Strips[Ext]));
            Assert.Equal(StackWidths, Widths(ws.Strips[Ext]));
            Assert.Equal(h, ws.Strips[Ext].Focused!.Hwnd);
        }
    }

    [Fact]
    public void Minimize_StackMember_StackMoved_RestoresIntoIt()
    {
        var ws = WithStack();
        ws.Minimize(4);                       // [1] [2 3] [5]
        ws.Strips[Ext].MoveTo(2, 2);          // [1] [5] [2 3]
        Assert.True(ws.TryRestore(4, Ext, false));
        Assert.Equal(new nint[] { 1, 5, 2, 3, 4 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, false, true, true], Flags(ws.Strips[Ext]));
    }

    [Fact]
    public void Minimize_StackTop_StackMoved_RestoresAtItsBottom()
    {
        var ws = WithStack();
        ws.Minimize(2);                       // [1] [3 4] [5]
        ws.Strips[Ext].MoveTo(3, 0);          // [3 4] [1] [5]
        Assert.True(ws.TryRestore(2, Ext, false));
        Assert.Equal(new nint[] { 3, 4, 2, 1, 5 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, true, true, false, false], Flags(ws.Strips[Ext]));
        Assert.Equal(0.75, ws.Find(2)!.Column.Width);
    }

    [Fact]
    public void Minimize_StackMember_Unstacked_GoesBackUnderItsTop()
    {
        var ws = WithStack();
        ws.Minimize(4);                       // [1] [2 3] [5]
        Assert.True(ws.Strips[Ext].Unstack(3)); // [1] [2] [3] [5]
        Assert.True(ws.TryRestore(4, Ext, false));
        Assert.Equal(new nint[] { 1, 2, 4, 3, 5 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, true, false, false], Flags(ws.Strips[Ext]));
    }

    [Fact]
    public void Minimize_StackGone_FallsBackToColumn()
    {
        var ws = WithStack();
        ws.Minimize(3);                       // [1] [2 4] [5]
        ws.Remove(2);                         // [1] [4] [5]
        ws.Remove(4);                         // [1] [5]: the stack is gone
        Assert.True(ws.TryRestore(3, Ext, false));
        Assert.Equal(new nint[] { 1, 3, 5 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, false], Flags(ws.Strips[Ext]));
        Assert.Equal(0.75, ws.Find(3)!.Column.Width);
    }

    [Fact]
    public void Minimize_StackTopClosed_RestoredMemberRejoinsTheRest()
    {
        var ws = WithStack();
        ws.Minimize(4);                       // [1] [2 3] [5]
        ws.Remove(2);                         // [1] [3] [5]
        Assert.True(ws.TryRestore(4, Ext, false));
        Assert.Equal(new nint[] { 1, 3, 4, 5 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, true, false], Flags(ws.Strips[Ext]));
    }

    [Fact]
    public void Minimize_StackTop_ClosedWhileMinimized_RestNotJoinedToTheLeft()
    {
        var ws = WithStack();
        ws.Minimize(2);                       // [1] [3 4] [5]
        ws.Minimize(3);                       // [1] [4] [5]
        ws.Remove(2);                         // closed while minimized
        Assert.True(ws.TryRestore(3, Ext, false));
        Assert.Equal(new nint[] { 1, 3, 4, 5 }, Hwnds(ws.Strips[Ext]));
        Assert.Equal([false, false, true, false], Flags(ws.Strips[Ext]));
    }
}
