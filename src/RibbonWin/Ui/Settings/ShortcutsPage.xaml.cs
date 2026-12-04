using System.Windows.Media.Animation;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfInput = System.Windows.Input;

namespace RibbonWin.Ui.Preferences;

/// <summary>
/// Settings › Shortcuts (mockup "Shortcuts" pane): a searchable list; click a row (or Enter on it), then press the new
/// keys. Esc cancels, Tab cancels and moves on. While recording, RibbonWin's own shortcuts are off so they can be pressed.
/// </summary>
internal partial class ShortcutsPage : WpfControls.UserControl, ISettingsPageView
{
    private const string ListenHint = "Press the new keys, or Esc to cancel";

    private readonly ShortcutsModel _model;
    private readonly List<Row> _rows = [];
    /// <summary>The message of the last recording on a row (refused, taken, or a clash), until that row records again.</summary>
    private readonly Dictionary<HotkeyAction, string> _messages = [];
    private Row? _listening;

    public ShortcutsPage(SettingsSession session)
    {
        _model = new ShortcutsModel(session);
        InitializeComponent();
        foreach (var action in ShortcutsModel.Order)
        {
            var row = new Row(action, (Wpf.Style)FindResource("RowButton"), this);
            _rows.Add(row);
            List.Children.Add(row.Button);
        }
        Refresh();
    }

    public void OnShown() => Refresh();

    public void OnHidden() => StopListening();

    public void Refresh()
    {
        foreach (var row in _rows) Render(row);
    }

    private void Render(Row row)
    {
        bool listening = _listening == row;
        var key = _model.KeyOf(row.Action);
        var message = _messages.GetValueOrDefault(row.Action) ?? (listening ? null : _model.WarningFor(row.Action));
        row.Show(key, listening, message);
    }

    private void OnRowClick(Row row)
    {
        if (_listening == row) return;
        StopListening();
        _messages.Remove(row.Action);
        ResetNote.Visibility = Wpf.Visibility.Collapsed;
        _listening = row;
        _model.StartRecording();
        Render(row);
        row.Button.Focus();
    }

    private void StopListening()
    {
        if (_listening is not { } row) return;
        _listening = null;
        _model.StopRecording();
        Render(row);
    }

    private void OnRowKey(Row row, WpfInput.KeyEventArgs e)
    {
        if (_listening != row) return;
        var key = e.Key == WpfInput.Key.System ? e.SystemKey : e.Key;
        var mods = WpfInput.Keyboard.Modifiers;
        if (key is WpfInput.Key.LeftCtrl or WpfInput.Key.RightCtrl or WpfInput.Key.LeftAlt or WpfInput.Key.RightAlt
            or WpfInput.Key.LeftShift or WpfInput.Key.RightShift or WpfInput.Key.LWin or WpfInput.Key.RWin)
        {
            e.Handled = true; // wait for the key itself
            return;
        }
        if (key == WpfInput.Key.Tab && mods is WpfInput.ModifierKeys.None or WpfInput.ModifierKeys.Shift)
        {
            StopListening(); // and let Tab / Shift+Tab move focus on or back
            return;
        }
        e.Handled = true;
        if (key == WpfInput.Key.Escape && mods == WpfInput.ModifierKeys.None)
        {
            StopListening();
            return;
        }

        var candidate = new Hotkey(ToModifiers(mods), (uint)WpfInput.KeyInterop.VirtualKeyFromKey(key));
        _listening = null;
        _model.StopRecording(); // the shortcuts must be registered again to know whether Windows takes the new one
        var result = _model.Record(row.Action, candidate);
        if (result.Message is { } message) _messages[row.Action] = message; else _messages.Remove(row.Action);
        if (result.KeepListening)
        {
            _listening = row;
            _model.StartRecording();
        }
        Refresh();
    }

    private static KeyModifiers ToModifiers(WpfInput.ModifierKeys m) =>
        (m.HasFlag(WpfInput.ModifierKeys.Control) ? KeyModifiers.Ctrl : 0)
        | (m.HasFlag(WpfInput.ModifierKeys.Alt) ? KeyModifiers.Alt : 0)
        | (m.HasFlag(WpfInput.ModifierKeys.Shift) ? KeyModifiers.Shift : 0)
        | (m.HasFlag(WpfInput.ModifierKeys.Windows) ? KeyModifiers.Win : 0);

    private void OnSearch(object sender, WpfControls.TextChangedEventArgs e)
    {
        var query = Search.Text.Trim();
        SearchHint.Visibility = query.Length == 0 ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        int shown = 0;
        foreach (var row in _rows)
        {
            bool match = query.Length == 0 || row.Matches(query, _model.KeyOf(row.Action));
            row.Button.Visibility = match ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
            if (match) shown++;
            else if (_listening == row) StopListening();
        }
        NoMatch.Visibility = shown == 0 ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
    }

    private void OnReset(object sender, Wpf.RoutedEventArgs e)
    {
        StopListening();
        _messages.Clear();
        bool saved = _model.ResetAll();
        Refresh();
        ResetNote.Text = saved ? "All shortcuts are back to their defaults." : SettingsUi.NotSavedText;
        ResetNote.SetResourceReference(WpfControls.TextBlock.ForegroundProperty,
            saved ? "TextFillColorSecondaryBrush" : "SystemFillColorCautionBrush");
        ResetNote.Visibility = Wpf.Visibility.Visible;
        Motion.Rise(ResetNote, 4, 250);
    }

    /// <summary>One shortcut row: the action's name, a hint or message under it, and its keys as keycaps.</summary>
    private sealed class Row
    {
        private readonly WpfControls.Border _card;
        private readonly WpfControls.TextBlock _hint;
        private readonly WpfControls.TextBlock _message;
        private readonly WpfControls.StackPanel _keys = new() { Orientation = WpfControls.Orientation.Horizontal, VerticalAlignment = Wpf.VerticalAlignment.Center };
        private readonly string _name;
        private string? _shownMessage;

        public Row(HotkeyAction action, Wpf.Style buttonStyle, ShortcutsPage page)
        {
            Action = action;
            _name = ShortcutRules.FriendlyName(action);
            var title = new WpfControls.TextBlock { Text = _name, Style = (Wpf.Style)page.FindResource("RwRowTitle") };
            _hint = new WpfControls.TextBlock { Text = ListenHint, FontSize = 12, Margin = new Wpf.Thickness(0, 2, 0, 0), Visibility = Wpf.Visibility.Collapsed };
            _hint.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, Theme.AccentBrushKey);
            _message = new WpfControls.TextBlock { Style = (Wpf.Style)page.FindResource("RwWarning"), Visibility = Wpf.Visibility.Collapsed };
            var text = new WpfControls.StackPanel { VerticalAlignment = Wpf.VerticalAlignment.Center };
            text.Children.Add(title);
            text.Children.Add(_hint);
            text.Children.Add(_message);
            var dock = new WpfControls.DockPanel();
            WpfControls.DockPanel.SetDock(_keys, WpfControls.Dock.Right);
            _keys.Margin = new Wpf.Thickness(16, 0, 0, 0);
            dock.Children.Add(_keys);
            dock.Children.Add(text);
            _card = new WpfControls.Border { Style = (Wpf.Style)page.FindResource("RwCard"), MinHeight = 56, Margin = new Wpf.Thickness(0), Child = dock };
            Button = new WpfControls.Button { Style = buttonStyle, Content = _card };
            Button.Click += (_, _) => page.OnRowClick(this);
            Button.PreviewKeyDown += (_, e) => page.OnRowKey(this, e);
            Button.MouseEnter += (_, _) => _card.SetResourceReference(WpfControls.Border.BackgroundProperty, "CardBackgroundFillColorSecondaryBrush");
            Button.MouseLeave += (_, _) => _card.SetResourceReference(WpfControls.Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        }

        public HotkeyAction Action { get; }
        public WpfControls.Button Button { get; }

        public bool Matches(string query, Hotkey? key) =>
            _name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || (key is { } k && ShortcutRules.Display(k).Contains(query, StringComparison.CurrentCultureIgnoreCase));

        public void Show(Hotkey? key, bool listening, string? message)
        {
            _keys.Children.Clear();
            var display = key is { } k ? ShortcutRules.Display(k) : null;
            if (display is null)
            {
                var none = new WpfControls.TextBlock { Text = "Not set", FontSize = 13, VerticalAlignment = Wpf.VerticalAlignment.Center };
                none.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
                _keys.Children.Add(none);
            }
            else
            {
                foreach (var part in display.Split(" + "))
                {
                    var cap = new WpfControls.TextBlock { Text = part, Style = (Wpf.Style)Button.FindResource("RwKeycapText") };
                    _keys.Children.Add(new WpfControls.Border { Style = (Wpf.Style)Button.FindResource("RwKeycap"), Child = cap });
                }
            }

            _hint.Visibility = listening ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
            _message.Text = message ?? "";
            _message.Visibility = message is null ? Wpf.Visibility.Collapsed : Wpf.Visibility.Visible;
            if (message is not null && message != _shownMessage) Motion.Rise(_message, 4, 250);
            _shownMessage = message;

            _card.SetResourceReference(WpfControls.Border.BorderBrushProperty,
                listening ? Theme.AccentBrushKey : message is not null ? "SystemFillColorCautionBrush" : "CardStrokeColorDefaultBrush");
            // While listening the keycaps breathe (mockup), unless animations are off.
            if (listening && Motion.Enabled)
                _keys.BeginAnimation(Wpf.UIElement.OpacityProperty,
                    new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(600)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            else
                _keys.BeginAnimation(Wpf.UIElement.OpacityProperty, null);

            string state = listening ? ListenHint : display ?? "not set";
            Wpf.Automation.AutomationProperties.SetName(Button, $"{_name}, {state}");
            Wpf.Automation.AutomationProperties.SetHelpText(Button, message ?? (listening ? "" : "Press Enter, then the new keys, to change it."));
        }
    }
}
