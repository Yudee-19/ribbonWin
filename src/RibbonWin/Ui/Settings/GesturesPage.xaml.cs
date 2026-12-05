using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Gestures (mockup "Gestures" pane). The readiness card is checked again each time the page is shown.</summary>
internal partial class GesturesPage : WpfControls.UserControl, ISettingsPageView
{
    private readonly GesturesModel _model;
    private readonly StripPreview _try = new(["Browser", "Editor", "Terminal", "Mail", "Music", "Notes"]);
    private readonly ReadinessCard _readiness = new(primaryFix: false);
    /// <summary>Set while controls are being filled from the settings (and during InitializeComponent, where a slider's
    /// Minimum coerces its value and raises ValueChanged): those changes are not the user's and must not be saved.</summary>
    private bool _updating = true;

    public GesturesPage(SettingsSession session)
    {
        _model = new GesturesModel(session);
        InitializeComponent();
        TryHost.Content = _try;
        PausedCombo.ItemsSource = GesturesModel.PausedSwipesNames;
        ReadinessHost.Content = _readiness;
        _readiness.FixClicked += _model.OpenTouchpadSettings;
        _try.Gap = 16;
        OnShown();
    }

    public void OnShown()
    {
        _model.CheckReadiness();
        Refresh();
    }

    public void OnHidden() { }

    public void Refresh()
    {
        _updating = true;
        try
        {
            ShowReadiness();
            GesturesSwitch.IsChecked = _model.Gestures;
            SlideSlider.Value = _model.Step;
            SlideValue.Text = _model.SlideLabel;
            // A custom value can't be picked at its own slider position (no change): offer the nearest step.
            UseStep.Content = "Use " + SettingsUi.SlideDistanceName(_model.Step);
            UseStep.Visibility = _model.SlideIsCustom ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
            _try.Sensitivity = _model.Sensitivity;
            WheelSwitch.IsChecked = _model.AltWheel;
            PausedCombo.SelectedIndex = _model.PausedSwipesIndex;
            // Paused swipes are three-finger gestures too: off with them.
            PausedRow.IsEnabled = _model.Gestures;
            // The shortcuts part holds either way: pausing frees them even with gestures off.
            PausedRow.Text = (_model.Gestures ? "Like Windows' own swipes." : "Turn on three-finger gestures to use this.")
                + " Other apps get RibbonWin's shortcuts back, except Pause.";
        }
        finally
        {
            _updating = false;
        }
    }

    private void ShowReadiness()
    {
        var (title, text) = _model.ReadinessText;
        _readiness.Show(_model.Readiness, title, text);
    }

    // Checked/Unchecked, not Click: UI Automation's Toggle (screen readers) changes a switch without a click.
    private void OnGestures(object sender, Wpf.RoutedEventArgs e)
    {
        if (!_updating) Warn(GesturesRow, _model.SetGestures(GesturesSwitch.IsChecked == true));
    }

    private void OnPausedSwipes(object sender, WpfControls.SelectionChangedEventArgs e)
    {
        if (!_updating) Warn(PausedRow, _model.SetPausedSwipesIndex(PausedCombo.SelectedIndex));
    }

    private void OnWheel(object sender, Wpf.RoutedEventArgs e)
    {
        if (!_updating) Warn(WheelRow, _model.SetAltWheel(WheelSwitch.IsChecked == true));
    }

    /// <summary>The row says so when its change couldn't be saved; a later saved change clears it.</summary>
    private static void Warn(SettingRow row, bool saved)
    {
        row.IsWarning = !saved;
        row.Message = saved ? null : SettingsUi.NotSavedText;
    }

    private void OnSlide(object sender, Wpf.RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        SetStep((int)Math.Round(e.NewValue));
    }

    private void OnUseStep(object sender, Wpf.RoutedEventArgs e) => SetStep(_model.Step);

    private void SetStep(int step)
    {
        _model.SetStep(step, saved => Warn(SlideRow, saved));
        SlideValue.Text = SettingsUi.SlideDistanceName(step);
        UseStep.Visibility = Wpf.Visibility.Collapsed;
        _try.Sensitivity = SettingsUi.SensitivityForStep(step);
    }
}
