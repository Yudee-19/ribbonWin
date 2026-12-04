using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace RibbonWin.Ui.Preferences;

/// <summary>
/// Settings › Apps (mockup "Apps" pane). The list is read again each time the page is shown, and with Refresh; a row's
/// confirmation survives that.
/// </summary>
internal partial class AppsPage : WpfControls.UserControl, ISettingsPageView
{
    private readonly AppsModel _model;
    private readonly List<Row> _rows = [];
    /// <summary>The last message of each app's switch (by process name), shown again after the list is reloaded.</summary>
    private readonly Dictionary<string, (string Text, bool Warning)> _messages = new(StringComparer.OrdinalIgnoreCase);

    public AppsPage(SettingsSession session)
    {
        _model = new AppsModel(session);
        InitializeComponent();
        OnShown();
    }

    public void OnShown()
    {
        _model.Load();
        List.Children.Clear();
        _rows.Clear();
        foreach (var app in _model.Rows)
        {
            var row = new Row(app, this);
            if (_messages.TryGetValue(app.ProcessName, out var message)) row.Say(message.Text, message.Warning, rise: false);
            _rows.Add(row);
            List.Children.Add(row.Card);
        }
        Filter();
    }

    public void OnHidden() { }

    /// <summary>Settings changed (maybe the ignore list, from Reset or the file): the switches follow.</summary>
    public void Refresh()
    {
        foreach (var row in _rows) row.ShowTiled(_model.IsTiled(row.App.ProcessName));
    }

    private void OnSearch(object sender, WpfControls.TextChangedEventArgs e) => Filter();

    private void OnRefresh(object sender, Wpf.RoutedEventArgs e) => OnShown();

    private void Filter()
    {
        var query = Search.Text.Trim();
        SearchHint.Visibility = query.Length == 0 ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        int shown = 0;
        foreach (var row in _rows)
        {
            bool match = query.Length == 0 || row.Matches(query);
            row.Card.Visibility = match ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
            if (match) shown++;
        }
        Empty.Text = _rows.Count == 0 ? "No apps have windows open right now." : "No app matches that search.";
        Empty.Visibility = shown == 0 ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
    }

    /// <summary>One app: its icon (or a letter tile in the accent), name, "N windows", and the Tile switch or the "Can't be tiled" chip.</summary>
    private sealed class Row
    {
        private readonly AppsPage _page;
        private readonly WpfControls.Grid _icon = new() { Width = 32, Height = 32, Margin = new Wpf.Thickness(0, 0, 16, 0), VerticalAlignment = Wpf.VerticalAlignment.Center };
        private readonly WpfControls.TextBlock _name;
        private readonly WpfControls.TextBlock _message;
        private readonly ToggleSwitch? _switch;
        private string _displayName;
        private bool _updating;

        public Row(AppRow app, AppsPage page)
        {
            App = app;
            _page = page;
            _displayName = app.ProcessName;
            _name = new WpfControls.TextBlock { Text = _displayName, Style = (Wpf.Style)page.FindResource("RwRowTitle") };
            var subtitle = new WpfControls.TextBlock { Text = app.Subtitle, Style = (Wpf.Style)page.FindResource("RwRowText") };
            _message = new WpfControls.TextBlock { Style = (Wpf.Style)page.FindResource("RwRowText"), Margin = new Wpf.Thickness(0, 4, 0, 0),
                Visibility = Wpf.Visibility.Collapsed };
            Wpf.Automation.AutomationProperties.SetLiveSetting(_message, Wpf.Automation.AutomationLiveSetting.Polite);
            var text = new WpfControls.StackPanel { VerticalAlignment = Wpf.VerticalAlignment.Center };
            text.Children.Add(_name);
            text.Children.Add(subtitle);
            text.Children.Add(_message);

            Wpf.FrameworkElement right;
            if (app.Kind == AppRowKind.CantTile)
            {
                var chipText = new WpfControls.TextBlock { Text = "Can't be tiled", FontSize = 11 };
                chipText.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
                right = new WpfControls.Border { Style = (Wpf.Style)page.FindResource("RwChip"), Child = chipText };
            }
            else
            {
                _switch = new ToggleSwitch();
                // Checked/Unchecked, not Click: UI Automation's Toggle (screen readers) changes it without a click.
                _switch.Checked += (_, _) => OnSwitch();
                _switch.Unchecked += (_, _) => OnSwitch();
                right = _switch;
            }
            right.Margin = new Wpf.Thickness(16, 0, 0, 0);

            var dock = new WpfControls.DockPanel();
            WpfControls.DockPanel.SetDock(_icon, WpfControls.Dock.Left);
            WpfControls.DockPanel.SetDock(right, WpfControls.Dock.Right);
            dock.Children.Add(_icon);
            dock.Children.Add(right);
            dock.Children.Add(text);
            Card = new WpfControls.Border { Style = (Wpf.Style)page.FindResource("RwCard"), Child = dock, MinHeight = 60 };

            ShowLetter();
            ShowTiled(app.Tiled);
            Wpf.Automation.AutomationProperties.SetName(Card, $"{_displayName}, {app.Subtitle}");
            if (app.ImagePath is { } path) _ = LoadIdentity(path);
        }

        public AppRow App { get; }
        public WpfControls.Border Card { get; }

        public bool Matches(string query) =>
            _displayName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || App.ProcessName.Contains(query, StringComparison.CurrentCultureIgnoreCase);

        public void ShowTiled(bool tiled)
        {
            // Turned off (or never tileable): the name reads as secondary, as in the mockup.
            bool on = tiled && App.Kind != AppRowKind.CantTile;
            _name.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, on ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
            if (_switch is null) return;
            _updating = true;
            _switch.IsChecked = tiled;
            _updating = false;
            Wpf.Automation.AutomationProperties.SetName(_switch, "Tile " + _displayName);
        }

        private void OnSwitch()
        {
            if (_updating) return;
            bool tiled = _switch!.IsChecked == true;
            var (text, warning) = _page._model.SetTiled(App, _displayName, tiled);
            _page._messages[App.ProcessName] = (text, warning);
            Say(text, warning, rise: true);
            ShowTiled(tiled);
        }

        public void Say(string text, bool warning, bool rise)
        {
            _message.Text = text;
            _message.SetResourceReference(WpfControls.TextBlock.ForegroundProperty,
                warning ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush");
            _message.Visibility = Wpf.Visibility.Visible;
            if (_switch is not null) Wpf.Automation.AutomationProperties.SetHelpText(_switch, text);
            if (rise) Motion.Rise(_message, 4, 250);
        }

        private async Task LoadIdentity(string path)
        {
            var identity = await AppIcons.Get(path); // resumes on the UI thread (its synchronization context)
            if (identity.Name is { } name)
            {
                _displayName = name;
                _name.Text = name;
                if (_switch is not null) Wpf.Automation.AutomationProperties.SetName(_switch, "Tile " + name);
                Wpf.Automation.AutomationProperties.SetName(Card, $"{name}, {App.Subtitle}");
                if (_icon.Children.Count > 0 && identity.Icon is null) ShowLetter();
            }
            if (identity.Icon is { } icon)
            {
                _icon.Children.Clear();
                _icon.Children.Add(new WpfControls.Image { Source = icon, Width = 32, Height = 32 });
            }
        }

        /// <summary>No icon: the first letter on a tile in the accent.</summary>
        private void ShowLetter()
        {
            _icon.Children.Clear();
            var tile = new WpfControls.Border { CornerRadius = new Wpf.CornerRadius(7) };
            tile.SetResourceReference(WpfControls.Border.BackgroundProperty, Theme.AccentBrushKey);
            var letter = new WpfControls.TextBlock
            {
                Text = _displayName.Length > 0 ? char.ToUpperInvariant(_displayName[0]).ToString() : "?",
                FontSize = 14, FontWeight = Wpf.FontWeights.Bold,
                HorizontalAlignment = Wpf.HorizontalAlignment.Center, VerticalAlignment = Wpf.VerticalAlignment.Center,
            };
            letter.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, Theme.OnAccentBrushKey);
            tile.Child = letter;
            _icon.Children.Add(tile);
        }
    }
}
