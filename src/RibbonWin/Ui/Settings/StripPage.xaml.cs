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
            button.Checked += (_, _) => { if (!_updating) _model.SetNewWidth((double)button.Tag); };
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

    public void OnShown() => Refresh();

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

            GapSlider.Value = Math.Min(_model.Gap, SettingsUi.GapMax);
            GapValue.Text = _model.GapLabel;
            _preview.Gap = _model.Gap;
            _preview.LastWidth = _model.NewWidth;

            foreach (var b in _widths) b.IsChecked = Math.Abs((double)b.Tag - _model.NewWidth) < 1e-6;
            NewWidthRow.Message = _model.NewWidthCustom is { } custom ? $"Now {custom}. Pick a width to replace it." : null;

            var chips = _model.Chips;
            for (int i = 0; i < _chips.Count; i++) _chips[i].IsChecked = chips.On[i];
            StepsRow.Title = _model.WidthsTitle;
            Wpf.Automation.AutomationProperties.SetName(StepChips, _model.WidthsTitle);
            // A refused toggle's warning stays until the next chip click.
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
        int gap = (int)Math.Round(e.NewValue);
        _model.SetGap(gap);
        GapValue.Text = SettingsUi.GapLabel(gap);
        _preview.Gap = gap;
    }

    private void OnChip(WpfControls.CheckBox chip)
    {
        if (_updating) return;
        StepsRow.IsWarning = false;
        if (!_model.ToggleChip((double)chip.Tag))
        {
            StepsRow.IsWarning = true;
            StepsRow.Message = "Keep at least one width.";
        }
        Refresh();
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
