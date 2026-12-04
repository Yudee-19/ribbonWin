using System.Windows.Interop;
using System.Windows.Media.Animation;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using RibbonWin.Win32;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfInput = System.Windows.Input;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui.Welcome;

/// <summary>
/// The welcome tour (spec Goal 1, mockup "Welcome" stage): four steps (the strip, key shortcuts, three-finger swipes,
/// ready) with Back / Next / Start tiling. Shown at startup until ui-state.json says it was seen, and from Help.
/// <list type="bullet">
/// <item>A true first run starts paused with the tour open (decision 1). Start tiling marks it seen, applies Start with
/// Windows, and resumes unless "Tile the windows that are open now" is off (then it stays, or goes, paused).</item>
/// <item>Closing it any other way (X, Esc) also marks it seen; a first run that started paused then resumes (closing
/// early means the defaults). Quitting RibbonWin or a crash resumes nothing.</item>
/// <item>The swipes step checks Windows' setting when shown and each time the window is activated again.</item>
/// <item>The illustrations loop only while their step shows, and stand still when Windows' animation effects are off.</item>
/// </list>
/// </summary>
internal partial class WelcomeWindow : Wpf.Window
{
    private static readonly string[] HeroLabels = ["Browser", "Editor", "Terminal", "Mail", "Music"];
    /// <summary>The mockup's keycap press delays, one per row.</summary>
    private static readonly double[] PressDelays = [0, 0.8, 1.6, 2.2];
    private const double PressCycle = 2.4, SwipeCycle = 2.8;

    private readonly IUiController _controller;
    private readonly UiStateFile _state;
    private readonly StripPreview _hero;
    private readonly ReadinessCard _card = new(primaryFix: true);
    private readonly WpfControls.StackPanel[] _slides;
    private readonly WpfMedia.ScaleTransform[] _bars = new WpfMedia.ScaleTransform[WelcomeTour.StepCount];
    /// <summary>Per shortcut row: the last keycap's shift and its accent "pressed" face.</summary>
    private readonly List<(WpfMedia.TranslateTransform Shift, Wpf.UIElement Pressed)> _presses = [];
    private int _step = -1;
    private ReadinessState? _readiness;
    private bool _wasWarning;
    private bool _loopsAnimated;
    private bool _finished;
    /// <summary>A true first run (neither settings.json nor ui-state.json existed): Start with Windows starts on.</summary>
    private readonly bool _firstRun;
    /// <summary>This first run started paused for the tour: closing it early resumes.</summary>
    private readonly bool _resumeOnEarlyClose;
    /// <summary>The user flipped Start with Windows: a late read of the real state no longer moves the switch.</summary>
    private bool _startTouched;

    /// <param name="step">The step to open at (0–3); only <c>--preview-ui --step=</c> asks for another than the first.</param>
    /// <param name="resumeOnEarlyClose">RibbonWin started paused for this tour (a true first run).</param>
    public WelcomeWindow(IUiController controller, Theme theme, UiStateFile state, int step = 0, bool resumeOnEarlyClose = false)
    {
        _controller = controller;
        _state = state;
        _resumeOnEarlyClose = resumeOnEarlyClose;
        InitializeComponent();
        WindowEffects.Attach(this, theme, UiNative.DWMSBT_MAINWINDOW);
        WindowEffects.AttachGlyphIcon(this, theme);
        _slides = [Slide0, Slide1, Slide2, Slide3];

        _hero = StripPreview.Hero(HeroLabels, "Illustration: five windows side by side in a strip, with the screen sliding along it");
        _hero.Gap = 16; // drawn at half scale: the mockup's 8 px
        HeroHost.Content = _hero;
        ReadinessHost.Content = _card;
        _card.FixClicked += OnFix;
        BuildProgress();

        // True first run: both switches on (the mockup). Otherwise (reopened from Help, an upgrade from an older
        // version, or a ui-state.json that couldn't be read) Start with Windows shows how it really is, read off the
        // UI thread, and Start tiling only writes it if the user changed it.
        _firstRun = state.IsFirstRun;
        StartSwitch.IsChecked = WelcomeTour.StartWithWindowsDefault(_firstRun, controller.StartWithWindows);
        StartSwitch.Click += (_, _) => _startTouched = true;
        _controller.StartWithWindowsChanged += OnStartWithWindowsRead;
        if (!_firstRun) _controller.RefreshStartWithWindows();
        TileSwitch.IsChecked = WelcomeTour.TileNowDefault(!state.TourSeen, controller.Paused);
        ShowShortcuts();
        CheckReadiness(); // so the swipes step is measured with its real text

        _controller.SettingsChanged += ShowShortcuts;
        Activated += OnActivated;
        DpiChanged += (_, _) => FitHeight();
        Loaded += (_, _) =>
        {
            FitHeight(); // with the real width now
            UpdateLayout();
            CenterOnPrimary();
        };
        StateChanged += (_, _) => RestartLoops();
        PreviewKeyDown += OnPreviewKeyDown;
        TipsCanvas.SizeChanged += (_, _) => PlaceTips();
        Wpf.SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Closed += OnClosed;

        ShowStep(Math.Clamp(step, 0, WelcomeTour.StepCount - 1), animate: false);
    }

    /// <summary>Shows the tour centred on the primary monitor, activated, with the focus on Next.</summary>
    public void Open()
    {
        // On the primary monitor (SystemParameters.WorkArea, in DIPs) from the start, so it gets that monitor's DPI;
        // the exact centre is set in physical pixels once it has its size (it sizes to its content).
        var work = Wpf.SystemParameters.WorkArea;
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + work.Height / 6;
        Show();
        CenterOnPrimary();
        Activate();
        NextButton.Focus();
    }

    /// <summary>Set by the host when it closes the tour because RibbonWin crashed: the tour isn't marked seen then.</summary>
    public bool ClosingForCrash { get; set; }

    /// <summary>Set by the host when RibbonWin quits (or crashes): closing then resumes nothing.</summary>
    public bool ClosingForQuit { get; set; }

    /// <summary>The real Start with Windows arrived: shown, unless this is a first run or the user already chose.</summary>
    private void OnStartWithWindowsRead()
    {
        if (_firstRun || _startTouched || _finished) return;
        StartSwitch.IsChecked = _controller.StartWithWindows;
    }

    /// <summary>Brings an open tour forward (Help › Show the welcome tour again while it is open).</summary>
    public void BringForward()
    {
        if (WindowState == Wpf.WindowState.Minimized) WindowState = Wpf.WindowState.Normal;
        Activate();
    }

    /// <summary>Centres the window on the primary monitor's work area, in physical pixels.</summary>
    private void CenterOnPrimary()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0 || !Native.GetWindowRect(hwnd, out var r)) return;
        var primary = Monitors.All().FirstOrDefault(m => m.IsPrimary);
        if (primary is null) return;
        var work = primary.WorkArea;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        int x = work.X + Math.Max(0, (work.Width - w) / 2);
        int y = work.Y + Math.Max(0, (work.Height - h) / 2);
        Native.SetWindowPos(hwnd, 0, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Makes the steps' area as tall as the tallest step (the window sizes to its content), so Next and Back never move.
    /// Run again when a step's content changes (shortcuts, the swipes text).
    /// </summary>
    private void FitHeight()
    {
        // Before the first layout only an estimate (the frame isn't known); Loaded runs it again with the real width.
        double width = Body.ActualWidth > 0 ? Body.ActualWidth : Width - Body.Margin.Left - Body.Margin.Right;
        double tallest = 0;
        foreach (var slide in _slides)
        {
            var shown = slide.Visibility;
            slide.Visibility = Wpf.Visibility.Visible; // a collapsed element measures as nothing
            slide.Measure(new Wpf.Size(width, double.PositiveInfinity));
            tallest = Math.Max(tallest, slide.DesiredSize.Height);
            slide.Visibility = shown;
        }
        // Grows only, so the footer never moves up under the pointer.
        SlidesHost.MinHeight = Math.Max(SlidesHost.MinHeight, Math.Ceiling(tallest));
    }

    // ---- Steps ----

    private void OnNext(object sender, Wpf.RoutedEventArgs e)
    {
        if (_step < WelcomeTour.StepCount - 1) ShowStep(_step + 1, animate: true);
        else Finish();
    }

    private void OnBack(object sender, Wpf.RoutedEventArgs e)
    {
        if (_step > 0) ShowStep(_step - 1, animate: true);
    }

    private void ShowStep(int step, bool animate)
    {
        int previous = _step;
        _step = step;
        for (int i = 0; i < _slides.Length; i++)
            _slides[i].Visibility = i == step ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        if (animate) SlideIn(_slides[step]);

        // The bars up to this step are filled; a bar that just got filled grows from the left (mockup "fill").
        for (int i = 0; i < _bars.Length; i++)
        {
            var bar = _bars[i];
            bool on = i <= step, wasOn = i <= previous;
            bar.BeginAnimation(WpfMedia.ScaleTransform.ScaleXProperty, null);
            bar.ScaleX = on && (wasOn || !animate) ? 1 : 0;
            if (on && !wasOn && animate) Motion.To(bar, WpfMedia.ScaleTransform.ScaleXProperty, 1, 500);
        }

        var label = WelcomeTour.StepLabel(step);
        StepText.Text = label;
        bool backHadFocus = BackButton.IsKeyboardFocused;
        BackButton.Visibility = step > 0 ? Wpf.Visibility.Visible : Wpf.Visibility.Hidden;
        ShowNextLabel();
        if (backHadFocus && step == 0) NextButton.Focus();

        if (step == 2) CheckReadiness();
        RestartLoops();

        // Screen readers hear the new step and its title.
        if (animate && _slides[step].Children[0] is WpfControls.TextBlock title)
        {
            Wpf.Automation.AutomationProperties.SetName(StepText, $"{label}: {title.Text}");
            if (Wpf.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(StepText) is { } peer)
                peer.RaiseAutomationEvent(Wpf.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>Next, Skip (the swipes step without a touchpad) or Start tiling.</summary>
    private void ShowNextLabel() =>
        NextButton.Content = WelcomeTour.NextLabel(_step, _readiness ?? ReadinessState.Ready);

    /// <summary>Start tiling.</summary>
    private void Finish()
    {
        _finished = true;
        _state.MarkTourSeen();
        bool start = StartSwitch.IsChecked == true;
        if (WelcomeTour.ShouldSetStartWithWindows(_firstRun, start, _controller.StartWithWindows)) _controller.StartWithWindows = start;
        switch (WelcomeTour.Finish(TileSwitch.IsChecked == true, _controller.Paused))
        {
            case PauseChange.Pause: _controller.Pause(); break;
            case PauseChange.Resume: _controller.Resume(); break;
        }
        Log.Info($"Welcome tour done: start with Windows {StartSwitch.IsChecked == true}, tile now {TileSwitch.IsChecked == true}.");
        _controller.ShowNotice(Notices.TourDone(_controller.Paused, PauseShortcut()));
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        // Closing early counts as seen: tiling stays as it is and Start with Windows is unchanged.
        if (ClosingForCrash)
        {
            Log.Info($"Welcome tour closed by a crash at step {_step + 1}; it shows again next start.");
        }
        else if (!_finished)
        {
            _state.MarkTourSeen();
            bool resume = !ClosingForQuit && WelcomeTour.CloseEarly(_resumeOnEarlyClose, _controller.Paused) == PauseChange.Resume;
            Log.Info($"Welcome tour closed at step {_step + 1}{(resume ? "; tiling starts (the defaults)" : "")}.");
            if (resume) _controller.Resume();
        }
        StopLoops();
        _controller.SettingsChanged -= ShowShortcuts;
        _controller.StartWithWindowsChanged -= OnStartWithWindowsRead;
        Wpf.SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
    }

    private void OnPreviewKeyDown(object sender, WpfInput.KeyEventArgs e)
    {
        if (e.Key != WpfInput.Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        // Back from Windows Settings: the swipes step shows the setting as it is now.
        if (_step == 2) CheckReadiness();
        if (_loopsAnimated != LoopsShouldAnimate) RestartLoops();
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Wpf.SystemParameters.ClientAreaAnimation)) RestartLoops();
    }

    // ---- Step 2: shortcuts ----

    /// <summary>The rows for the user's current shortcuts (rebuilt when settings change while the tour is open).</summary>
    private void ShowShortcuts()
    {
        var rows = WelcomeTour.ShortcutRows(_controller.Settings.Hotkeys);
        KeysLead.Text = WelcomeTour.KeysLead(rows.Count);
        TileRow.Text = WelcomeTour.TileNowText(PauseShortcut());
        KeysGrid.Children.Clear();
        KeysGrid.RowDefinitions.Clear();
        _presses.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            KeysGrid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = Wpf.GridLength.Auto });
            var bottom = i < rows.Count - 1 ? 12 : 0;
            var combo = new WpfControls.StackPanel { Orientation = WpfControls.Orientation.Horizontal };
            for (int k = 0; k < row.Keys.Count; k++)
            {
                bool last = k == row.Keys.Count - 1;
                var cap = last ? PressableKeycap(row.Keys[k]) : Keycap(row.Keys[k], pressed: false);
                if (k == 0) cap.Margin = new Wpf.Thickness(0);
                combo.Children.Add(cap);
            }
            // The keycaps are drawing: the text beside them says the shortcut in words.
            var keys = new Decorative
            {
                Child = combo, Margin = new Wpf.Thickness(0, 0, 0, bottom), VerticalAlignment = Wpf.VerticalAlignment.Center,
            };
            WpfControls.Grid.SetRow(keys, i);
            KeysGrid.Children.Add(keys);

            var text = new WpfControls.TextBlock
            {
                Text = row.Text, FontSize = 14, TextWrapping = Wpf.TextWrapping.Wrap,
                VerticalAlignment = Wpf.VerticalAlignment.Center, Margin = new Wpf.Thickness(0, 0, 0, bottom),
            };
            text.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Wpf.Automation.AutomationProperties.SetName(text, row.Spoken); // "Ctrl + Alt + Right arrow: Move to…"
            WpfControls.Grid.SetRow(text, i);
            WpfControls.Grid.SetColumn(text, 2);
            KeysGrid.Children.Add(text);
        }
        FitHeight();
        if (_step == 1) RestartLoops();
    }

    /// <summary>The pause shortcut in settings.json ("Ctrl + Alt + P"), or null when it has none.</summary>
    private string? PauseShortcut() =>
        HotkeyParser.ParseAll(_controller.Settings.Hotkeys).Ok.TryGetValue(HotkeyAction.TogglePause, out var key)
            ? ShortcutRules.Display(key) : null;

    private static WpfControls.Border Keycap(string key, bool pressed)
    {
        var text = new WpfControls.TextBlock { Text = key, Style = (Wpf.Style)Wpf.Application.Current.FindResource("RwKeycapText") };
        var cap = new WpfControls.Border { Style = (Wpf.Style)Wpf.Application.Current.FindResource("RwKeycap"), Child = text };
        if (pressed)
        {
            cap.SetResourceReference(WpfControls.Border.BackgroundProperty, Theme.AccentBrushKey);
            cap.SetResourceReference(WpfControls.Border.BorderBrushProperty, Theme.AccentBrushKey);
            cap.BorderThickness = new Wpf.Thickness(1); // the mockup's pressed key: bottom border down to 1
            text.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, Theme.OnAccentBrushKey);
        }
        return cap;
    }

    /// <summary>The key that is pressed in the loop: the keycap with its accent pressed face on top (shown by opacity).</summary>
    private Wpf.FrameworkElement PressableKeycap(string key)
    {
        var up = Keycap(key, pressed: false);
        var down = Keycap(key, pressed: true);
        up.Margin = down.Margin = new Wpf.Thickness(0);
        down.Opacity = 0;
        var shift = new WpfMedia.TranslateTransform();
        var cap = new WpfControls.Grid { Margin = new Wpf.Thickness(5, 0, 0, 0), RenderTransform = shift };
        cap.Children.Add(up);
        cap.Children.Add(down);
        _presses.Add((shift, down));
        return cap;
    }

    // ---- Step 3: swipes ----

    private void CheckReadiness()
    {
        var state = _controller.GestureReadiness();
        var (title, text) = WelcomeTour.Swipes(state, _wasWarning, _controller.Settings.AltWheel);
        if (state == ReadinessState.WindowsSwipesOn) _wasWarning = true;
        _card.Show(state, title, text);
        if (_readiness != state) FitHeight();
        _readiness = state;
        ShowNextLabel();
    }

    private void OnFix()
    {
        _controller.OpenTouchpadSettings();
        CheckReadiness(); // the real check comes when the tour is activated again
    }

    private void PlaceTips()
    {
        WpfControls.Canvas.SetLeft(Tips, TipsCanvas.ActualWidth / 2);
        WpfControls.Canvas.SetTop(Tips, TipsCanvas.ActualHeight / 2);
    }

    // ---- Illustrations ----

    private bool LoopsShouldAnimate => Motion.Enabled && WindowState != Wpf.WindowState.Minimized;

    /// <summary>
    /// Runs the current step's illustration: the hero strip slides, the keycaps press in turn, the fingers swipe. With
    /// animations off (or minimized) each shows a still frame.
    /// </summary>
    private void RestartLoops()
    {
        StopLoops();
        bool animate = _loopsAnimated = LoopsShouldAnimate;
        switch (_step)
        {
            case 0 when animate:
                _hero.StartAutoSlide();
                break;
            case 1 when animate:
                for (int i = 0; i < _presses.Count; i++)
                {
                    var delay = TimeSpan.FromSeconds(PressDelays[i % PressDelays.Length]);
                    _presses[i].Shift.BeginAnimation(WpfMedia.TranslateTransform.YProperty, PressLoop(2, delay));
                    _presses[i].Pressed.BeginAnimation(OpacityProperty, PressLoop(1, delay));
                }
                break;
            case 2 when animate:
                TipsShift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, SwipeLoop(
                    (0, -30), (0.55, -90), (1, -90)));
                Tips.BeginAnimation(OpacityProperty, SwipeLoop((0, 0), (0.15, 1), (0.55, 1), (0.7, 0), (1, 0)));
                break;
            case 2:
                Tips.Opacity = 1; // still: mid-swipe
                TipsShift.X = -60;
                break;
        }
    }

    private void StopLoops()
    {
        _hero.StopAutoSlide();
        foreach (var (shift, pressed) in _presses)
        {
            shift.BeginAnimation(WpfMedia.TranslateTransform.YProperty, null);
            pressed.BeginAnimation(OpacityProperty, null);
            pressed.Opacity = 0;
        }
        TipsShift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, null);
        Tips.BeginAnimation(OpacityProperty, null);
        Tips.Opacity = 0;
        TipsShift.X = -30;
    }

    /// <summary>The mockup's "press": still until 70 % of 2.4 s, pressed at 78 %, back up by 100 %.</summary>
    private static DoubleAnimationUsingKeyFrames PressLoop(double pressed, TimeSpan delay)
    {
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        var loop = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(PressCycle), RepeatBehavior = RepeatBehavior.Forever, BeginTime = delay,
        };
        loop.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        loop.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(PressCycle * 0.70))));
        loop.KeyFrames.Add(new EasingDoubleKeyFrame(pressed, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(PressCycle * 0.78)), ease));
        loop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(PressCycle)), ease));
        loop.Freeze();
        return loop;
    }

    /// <summary>The mockup's "swipe" over 2.8 s, eased like its cubic-bezier(.45,0,.2,1).</summary>
    private static DoubleAnimationUsingKeyFrames SwipeLoop(params (double At, double Value)[] frames)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var loop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(SwipeCycle), RepeatBehavior = RepeatBehavior.Forever };
        foreach (var (at, value) in frames)
            loop.KeyFrames.Add(at == 0
                ? new DiscreteDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.Zero))
                : new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(SwipeCycle * at)), ease));
        loop.Freeze();
        return loop;
    }

    /// <summary>A new step fades in from 24 px to the right (mockup "slidein").</summary>
    private static void SlideIn(Wpf.FrameworkElement slide)
    {
        if (slide.RenderTransform is not WpfMedia.TranslateTransform shift || shift.IsFrozen)
            slide.RenderTransform = shift = new WpfMedia.TranslateTransform();
        if (!Motion.Enabled)
        {
            slide.BeginAnimation(OpacityProperty, null);
            shift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, null);
            return;
        }
        var time = TimeSpan.FromMilliseconds(400);
        slide.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = Motion.Settle });
        shift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, new DoubleAnimation(24, 0, time) { EasingFunction = Motion.Settle });
    }

    /// <summary>Four bars with a gap of 6; each has an accent fill that scales in from the left.</summary>
    private void BuildProgress()
    {
        for (int i = 0; i < WelcomeTour.StepCount; i++)
        {
            if (i > 0) Progress.ColumnDefinitions.Add(new WpfControls.ColumnDefinition { Width = new Wpf.GridLength(6) });
            Progress.ColumnDefinitions.Add(new WpfControls.ColumnDefinition());
            var scale = new WpfMedia.ScaleTransform(0, 1);
            var fill = new WpfControls.Border { CornerRadius = new Wpf.CornerRadius(2), RenderTransform = scale };
            fill.SetResourceReference(WpfControls.Border.BackgroundProperty, Theme.AccentBrushKey);
            var track = new WpfControls.Border { CornerRadius = new Wpf.CornerRadius(2), Child = fill, ClipToBounds = true };
            track.SetResourceReference(WpfControls.Border.BackgroundProperty, "ControlStrongFillColorDisabledBrush");
            WpfControls.Grid.SetColumn(track, i * 2);
            Progress.Children.Add(track);
            _bars[i] = scale;
        }
    }
}
