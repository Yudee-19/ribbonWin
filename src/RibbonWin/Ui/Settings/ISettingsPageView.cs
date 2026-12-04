namespace RibbonWin.Ui.Preferences;

/// <summary>A Settings page view. The window calls these on the UI thread.</summary>
internal interface ISettingsPageView
{
    /// <summary>The page was navigated to (re-read what can change outside, such as the touchpad or open apps).
    /// Not called when the window is merely activated again.</summary>
    void OnShown();

    /// <summary>The page is being left, or the window lost focus or is closing: end anything in progress (recording).</summary>
    void OnHidden();

    /// <summary>The settings or the status changed: update the controls without saving anything.</summary>
    void Refresh();
}
