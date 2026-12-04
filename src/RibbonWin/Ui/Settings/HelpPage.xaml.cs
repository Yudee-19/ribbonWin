using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Help and about (mockup "Help and about" pane). Answers show inline under the row that was used.</summary>
internal partial class HelpPage : WpfControls.UserControl, ISettingsPageView
{
    private readonly HelpModel _model;

    public HelpPage(SettingsSession session, Func<bool> showWelcome)
    {
        _model = new HelpModel(session, showWelcome);
        InitializeComponent();
        GlyphHost.Content = new AppGlyph(44, 4);
        Version.Text = _model.VersionLine;
        ReportRow.Visibility = _model.CanReport ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        Refresh();
    }

    public void OnShown() => Refresh();

    public void OnHidden() => ShowConfirm(false);

    /// <summary>Put back is the same as Pause, so it is off while paused.</summary>
    public void Refresh() => PutBackButton.IsEnabled = !_model.Paused;

    private void OnPutBack(object sender, Wpf.RoutedEventArgs e) => Say(PutBackRow, _model.PutBack());

    private void OnCopy(object sender, Wpf.RoutedEventArgs e)
    {
        if (CopyDiagnostics()) Say(CopyRow, "Copied. Diagnostic info is on your clipboard.");
    }

    private void OnReport(object sender, Wpf.RoutedEventArgs e)
    {
        if (!CopyDiagnostics()) return;
        if (_model.OpenReportPage())
            Say(ReportRow, "Your diagnostic info is on the clipboard. Paste it into the report.");
        else
            Say(ReportRow, $"The report page didn't open. Your diagnostic info is on the clipboard; the page is {AppInfo.ReportProblemUrl}",
                warning: true);
    }

    private void OnTour(object sender, Wpf.RoutedEventArgs e)
    {
        if (!_model.ShowWelcome()) Say(TourRow, "The welcome tour is coming soon.");
    }

    private void OnReset(object sender, Wpf.RoutedEventArgs e)
    {
        Say(ResetRow, "Everything on these pages goes back to how RibbonWin came. This can't be undone.", warning: true);
        ShowConfirm(true);
        ConfirmButton.Focus();
    }

    private void OnCancelReset(object sender, Wpf.RoutedEventArgs e)
    {
        ShowConfirm(false);
        ResetRow.Message = null;
        ResetButton.Focus();
    }

    private void OnConfirmReset(object sender, Wpf.RoutedEventArgs e)
    {
        bool saved = _model.ResetAll();
        ShowConfirm(false);
        if (saved) Say(ResetRow, "All settings are back to their defaults.");
        else Say(ResetRow, Core.Ui.SettingsUi.NotSavedText, warning: true);
        ResetButton.Focus();
    }

    private void OnOpenFile(object sender, Wpf.RoutedEventArgs e) => _model.OpenSettingsFile();

    private void OnReload(object sender, Wpf.RoutedEventArgs e)
    {
        _model.ReloadSettings();
        Say(FileRow, "Reloaded.");
    }

    private void ShowConfirm(bool confirm)
    {
        ResetButton.Visibility = confirm ? Wpf.Visibility.Collapsed : Wpf.Visibility.Visible;
        ConfirmPanel.Visibility = confirm ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
    }

    private bool CopyDiagnostics()
    {
        try
        {
            Wpf.Clipboard.SetText(_model.DiagnosticInfo());
            return true;
        }
        catch (System.Runtime.InteropServices.COMException ex) // another app is holding the clipboard
        {
            Log.Error("Copying diagnostic info failed.", ex);
            Say(CopyRow, "The clipboard is busy. Try again in a moment.", warning: true);
            return false;
        }
    }

    private static void Say(SettingRow row, string message, bool warning = false)
    {
        row.IsWarning = warning;
        row.Message = null; // so the same message rises in again
        row.Message = message;
    }
}
