using Wpf = System.Windows;

namespace RibbonWin.Ui;

/// <summary>
/// Stands in for the Settings window until Task 3 replaces it behind <see cref="UiHost.ShowSettings"/>. It keeps what
/// the old tray menu offered (Start with Windows, open and reload the settings file), so nothing is lost meanwhile.
/// </summary>
internal partial class SettingsPlaceholder : Wpf.Window
{
    private readonly IUiController _controller;

    public SettingsPlaceholder(IUiController controller, Theme theme)
    {
        _controller = controller;
        InitializeComponent();
        WindowEffects.Attach(this, theme, Win32.UiNative.DWMSBT_MAINWINDOW);
        StartWithWindows.IsChecked = controller.StartWithWindows;
    }

    public void ShowPage(string? page) => Heading.Text = page == "help" ? "Help" : "Settings";

    private void OnStartWithWindows(object sender, Wpf.RoutedEventArgs e)
    {
        _controller.StartWithWindows = StartWithWindows.IsChecked == true;
        StartWithWindows.IsChecked = _controller.StartWithWindows; // shows the real state if the change failed
    }

    private void OnOpenFile(object sender, Wpf.RoutedEventArgs e) => _controller.OpenSettingsFile();

    private void OnReload(object sender, Wpf.RoutedEventArgs e) => _controller.ReloadSettings();
}
