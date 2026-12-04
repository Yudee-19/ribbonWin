using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace RibbonWin.Ui.Preferences;

/// <summary>Settings › Strip (mockup "Strip" pane).</summary>
internal partial class StripPage : WpfControls.UserControl, ISettingsPageView
{
    private readonly StripModel _model;
    private readonly StripPreview _preview = new(null);
    private readonly List<WpfControls.RadioButton> _widths = [];
    private readonly List<WpfControls.CheckBox> _chips = [];
    /// <summary>Set while controls are being filled from the settings (and during InitializeComponent, where a slider's
    /// Minimum coerces its value and raises ValueChanged): those changes are not the user's and must not be saved.</summary>
    private bool _updating = true;

    public StripPage(SettingsSession session)
    {
        _model = new StripModel(session);
        InitializeComponent();
        PreviewHost.Content = _preview;

        foreach (var value in SettingsUi.NewWidthValues)
        {
            var button = new WpfControls.RadioButton
            {
                Content = SettingsUi.FractionName(value),
                GroupName = "NewWidth",
                Style = (Wpf.Style)FindResource("RwSegment"),
                Tag = value,
            };
            Wpf.Automation.AutomationProperties.SetName(button, "New window width " + Spoken(value));
            button.Checked += (_, _) =>
            {
                if (_updating) return;
                bool saved = _model.SetNewWidth((double)button.Tag);
                Warn(NewWidthRow, saved ? null : SettingsUi.NotSavedText);
            };
            _widths.Add(button);
            NewWidthSegments.Children.Add(button);
        }
        foreach (var value in SettingsUi.ChipValues)
        {
            var chip = new WpfControls.CheckBox
            {
                Content = SettingsUi.FractionName(value),
                Style = (Wpf.Style)FindResource("RwSegment"),
                Tag = value,
            };
            Wpf.Automation.AutomationProperties.SetName(chip, "Width step " + Spoken(value));
            // Checked/Unchecked, not Click: UI Automation's Toggle (screen readers) changes it without a click.
            chip.Checked += (_, _) => OnChip(chip);
            chip.Unchecked += (_, _) => OnChip(chip);
            _chips.Add(chip);
            StepChips.Children.Add(chip);
        }
        Refresh();
    }

    public void OnShown()
    {
        Refresh();
        // Asking Windows can take seconds when packaged: read off the UI thread, shown when it arrives (the window
        // refreshes the page on StartWithWindowsChanged). Refresh itself only shows the last state read.
        _model.RefreshStartWithWindows();
    }

    /// <summary>The Settings window was activated with this page showing: Task Manager may have changed it meanwhile.</summary>
    public void OnActivated() => _model.RefreshStartWithWindows();

    public void OnHidden() { }

    public void Refresh()
    {
        _updating = true;
        try
        {
            bool paused = _model.Paused;
            BannerTitle.Text = _model.BannerTitle;
            BannerSubtitle.Text = _model.BannerSubtitle;
            StateDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
                paused ? "TextFillColorTertiaryBrush" : "SystemFillColorSuccessBrush");
            PauseButton.Content = ResumeButton.Content = _model.PauseButton;
            PauseButton.Visibility = paused ? Wpf.Visibility.Collapsed : Wpf.Visibility.Visible;
            ResumeButton.Visibility = paused ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;

            GapSlider.Value = _model.GapStep;
            GapValue.Text = _model.GapLabel;
            // A custom gap can't be picked by its own slider position (no change): offer the nearest one.
            UseGap.Content = $"Use {SettingsUi.GapLabel(_model.GapStep)}";
            UseGap.Visibility = _model.GapIsCustom ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
            _preview.Gap = _model.Gap;
            _preview.LastWidth = _model.NewWidth;

            foreach (var b in _widths) b.IsChecked = Math.Abs((double)b.Tag - _model.NewWidth) < 1e-6;
            // A row's warning (refused or not saved) stays until that row is changed again.
            if (!NewWidthRow.IsWarning)
                NewWidthRow.Message = _model.NewWidthCustom is { } custom ? $"Now {custom}. Pick a width to replace it." : null;

            var chips = _model.Chips;
            for (int i = 0; i < _chips.Count; i++) _chips[i].IsChecked = chips.On[i];
            StepsRow.Title = _model.WidthsTitle;
            Wpf.Automation.AutomationProperties.SetName(StepChips, _model.WidthsTitle);
            if (!StepsRow.IsWarning) StepsRow.Message = _model.StepsCustom is { } steps ? $"Also {steps}, kept as you set it." : null;

            StartSwitch.IsChecked = _model.StartWithWindows;
        }
        finally
        {
            _updating = false;
        }
    }

    private void OnPause(object sender, Wpf.RoutedEventArgs e)
    {
        _model.TogglePause();
        Refresh();
    }

    private void OnGapChanged(object sender, Wpf.RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        SetGap((int)Math.Round(e.NewValue));
    }

    private void OnUseGap(object sender, Wpf.RoutedEventArgs e) => SetGap(_model.GapStep);

    private void SetGap(int gap)
    {
        Warn(GapRow, null);
        _model.SetGap(gap, saved => Warn(GapRow, saved ? null : SettingsUi.NotSavedText));
        GapValue.Text = SettingsUi.GapLabel(gap);
        UseGap.Visibility = Wpf.Visibility.Collapsed;
        _preview.Gap = gap;
    }

    private void OnChip(WpfControls.CheckBox chip)
    {
        if (_updating) return;
        Warn(StepsRow, null);
        var warning = _model.ToggleChip((double)chip.Tag);
        Refresh(); // the chips show the real steps (a refused toggle flips back)
        Warn(StepsRow, warning);
    }

    /// <summary>A warning on a row; null clears a warning (the next refresh shows the row's usual note again).</summary>
    private static void Warn(SettingRow row, string? warning)
    {
        if (warning is null)
        {
            if (!row.IsWarning) return;
            row.IsWarning = false;
            row.Message = null;
            return;
        }
        row.IsWarning = true;
        row.Message = warning;
    }

    private void OnStartWithWindows(object sender, Wpf.RoutedEventArgs e)
    {
        if (_updating) return;
        _model.StartWithWindows = StartSwitch.IsChecked == true;
        Refresh(); // shows the real state, if the change failed
    }

    private static string Spoken(double value) => SettingsUi.FractionName(value) switch
    {
        "¼" => "a quarter",
        "⅓" => "a third",
        "½" => "half",
        "⅔" => "two thirds",
        "¾" => "three quarters",
        "Full" => "full",
        var other => other,
    };
}
