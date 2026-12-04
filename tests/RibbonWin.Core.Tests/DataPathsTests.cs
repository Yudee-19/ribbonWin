using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class DataPathsTests
{
    private const string AppData = @"C:\Users\u\AppData\Roaming";
    private const string Redirected = @"C:\Users\u\AppData\Local\Packages\RibbonWin_abc\LocalCache\Roaming";
    private const string Settings = @"C:\Users\u\AppData\Roaming\RibbonWin\settings.json";
    private const string RedirectedSettings = @"C:\Users\u\AppData\Local\Packages\RibbonWin_abc\LocalCache\Roaming\RibbonWin\settings.json";

    [Fact]
    public void Unpackaged_IsThePathItself() =>
        Assert.Equal(Settings, DataPaths.Real(Settings, AppData, redirectedAppData: null, _ => true));

    [Fact]
    public void Packaged_TheRedirectedCopyWinsWhenItExists() =>
        Assert.Equal(RedirectedSettings, DataPaths.Real(Settings, AppData, Redirected, p => true));

    [Fact]
    public void Packaged_AFileOnlyInTheRealAppDataStaysThere() =>
        // The merged view sees the real file; there is no redirected copy.
        Assert.Equal(Settings, DataPaths.Real(Settings, AppData, Redirected, p => p == Settings));

    [Fact]
    public void Packaged_AFileThatDoesNotExistYetWillBeCreatedInTheRedirectedFolder() =>
        Assert.Equal(RedirectedSettings, DataPaths.Real(Settings, AppData, Redirected, _ => false));

    [Fact]
    public void Packaged_TheFolderItselfMaps() =>
        Assert.Equal(Redirected + @"\RibbonWin",
            DataPaths.Real(AppData + @"\RibbonWin", AppData, Redirected, _ => true));

    [Fact]
    public void Packaged_AppDataPrefixIsCaseInsensitiveAndTrailingSlashTolerant() =>
        Assert.Equal(RedirectedSettings,
            DataPaths.Real(Settings.ToUpperInvariant().Replace(@"\RIBBONWIN\SETTINGS.JSON", @"\RibbonWin\settings.json"),
                AppData + @"\", Redirected + @"\", _ => true));

    [Fact]
    public void Packaged_PathsOutsideAppDataAreNotMapped()
    {
        Assert.Equal(@"C:\Other\settings.json", DataPaths.Real(@"C:\Other\settings.json", AppData, Redirected, _ => true));
        // A sibling folder that only shares the prefix text.
        Assert.Equal(AppData + @"X\f", DataPaths.Real(AppData + @"X\f", AppData, Redirected, _ => true));
    }
}
