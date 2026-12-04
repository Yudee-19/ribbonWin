using RibbonWin.Core.Ui;

namespace RibbonWin.Ui;

/// <summary>
/// ui-state.json for the running app (<see cref="UiStateStore"/>): read once at startup, written when the tour is
/// done. A file that can't be read means the tour wasn't seen; a write that fails is logged and the app carries on
/// (the tour then shows again next start). Never throws. With no path (<c>--preview-ui</c>) it lives in memory only.
/// </summary>
internal sealed class UiStateFile
{
    private readonly string? _path;
    private readonly bool _missing;
    private UiState _state;

    public UiStateFile(string? path)
    {
        _path = path;
        if (path is null)
        {
            _state = new UiState();
            _missing = true;
            return;
        }
        var (state, error, missing) = UiStateStore.Load(path);
        _missing = missing;
        if (error is not null) Log.Error($"Reading ui-state: {error} (showing the welcome tour)");
        _state = state;
    }

    public bool TourSeen => _state.TourSeen;

    /// <summary>
    /// No ui-state.json existed (a new user) and the tour hasn't been seen this run. An unreadable file still shows
    /// the tour, but isn't a first run.
    /// </summary>
    public bool IsFirstRun => _missing && !_state.TourSeen;

    public void MarkTourSeen()
    {
        if (_state.TourSeen) return;
        _state = _state with { TourSeen = true };
        if (_path is null) return;
        try
        {
            UiStateStore.Save(_path, _state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Saving {_path} failed.", ex);
        }
    }
}
