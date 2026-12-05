using System.Globalization;

namespace RibbonWin.Core.Ui;

/// <param name="Chips">All chip values, ascending (¼ ⅓ ½ ⅔ ¾ Full).</param>
/// <param name="On">Parallel to <paramref name="Chips"/>.</param>
/// <param name="Custom">Step values no chip can show; kept and never rewritten silently.</param>
public sealed record ChipState(double[] Chips, bool[] On, double[] Custom);

public static class SettingsUi
{
    private const double Eps = 1e-6;
    private static readonly double[] Sensitivities = [0.75, 1.1, 1.5, 2.0, 2.6];
    public static readonly double[] ChipValues = [0.25, 1.0 / 3, 0.5, 2.0 / 3, 0.75, 1.0];

    /// <summary>The inline warning on a Settings row whose change couldn't be written to settings.json.</summary>
    public const string NotSavedText = "This change couldn't be saved to the settings file. It applies until RibbonWin quits.";

    /// <summary>The gap slider's range is 0 to this; larger stored gaps show as Custom.</summary>
    public const int GapMax = 24;

    /// <summary>The New window width segments: ⅓ ½ ⅔ Full.</summary>
    public static readonly double[] NewWidthValues = [1.0 / 3, 0.5, 2.0 / 3, 1.0];

    private static readonly string[] SlideNames = ["Short", "A bit short", "Normal", "A bit far", "Far"];

    /// <summary>Slider step 1–5 → gestureSensitivity. Throws for any other step (0 means Custom and has no value).</summary>
    public static double SensitivityForStep(int step) =>
        step is >= 1 and <= 5 ? Sensitivities[step - 1] : throw new ArgumentOutOfRangeException(nameof(step), step, "Step must be 1 to 5.");

    /// <summary>The slider step 1–5 for a stored value, or 0 when it isn't one of the five (shown as Custom).</summary>
    public static int StepForSensitivity(double value)
    {
        for (var i = 0; i < Sensitivities.Length; i++)
            if (Math.Abs(Sensitivities[i] - value) < Eps) return i + 1;
        return 0;
    }

    /// <summary>The slide-distance slider's label for step 1–5. Throws for any other step.</summary>
    public static string SlideDistanceName(int step) =>
        step is >= 1 and <= 5 ? SlideNames[step - 1] : throw new ArgumentOutOfRangeException(nameof(step), step, "Step must be 1 to 5.");

    /// <summary>The label for a stored sensitivity: its step's name, or "Custom (value)".</summary>
    public static string SlideDistanceLabel(double sensitivity) =>
        StepForSensitivity(sensitivity) is var step and > 0 ? SlideDistanceName(step) : CustomLabel(sensitivity, Sensitivities)!;

    /// <summary>
    /// Settings › Gestures' paused-swipes dropdown: the values with Windows' own names for them ("Three-finger gestures ›
    /// Swipes"), in Windows' order.
    /// </summary>
    public static readonly (PausedSwipes Value, string Name)[] PausedSwipesChoices =
    [
        (PausedSwipes.Nothing, "Nothing"),
        (PausedSwipes.SwitchApps, "Switch apps and show desktop"),
        (PausedSwipes.SwitchDesktops, "Switch desktops and show desktop"),
        (PausedSwipes.Audio, "Change audio and volume"),
    ];

    public static bool GapIsCustom(int gap) => gap is < 0 or > GapMax;

    /// <summary>Help's version line: the Store only updates the packaged build.</summary>
    public static string VersionLine(string version, bool packaged) =>
        $"Version {version} · " + (packaged ? "Updates come from the Microsoft Store" : "Built from source");

    public static string GapLabel(int gap) =>
        GapIsCustom(gap) ? $"Custom ({gap.ToString(CultureInfo.InvariantCulture)} px)" : $"{gap.ToString(CultureInfo.InvariantCulture)} px";

    /// <summary>¼ ⅓ ½ ⅔ ¾ Full for the chip values; any other value as a number.</summary>
    public static string FractionName(double value)
    {
        string[] names = ["¼", "⅓", "½", "⅔", "¾", "Full"];
        for (var i = 0; i < ChipValues.Length; i++)
            if (Math.Abs(ChipValues[i] - value) < Eps) return names[i];
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>"Custom (0.4, 0.6)" for the width steps no chip can show; null when every step has a chip.</summary>
    public static string? CustomStepsLabel(double[] steps)
    {
        var custom = WidthChips(steps).Custom;
        return custom.Length == 0
            ? null
            : "Custom (" + string.Join(", ", custom.Select(c => c.ToString("0.##", CultureInfo.InvariantCulture))) + ")";
    }

    public static ChipState WidthChips(double[] steps)
    {
        var on = ChipValues.Select(c => steps.Any(s => Math.Abs(s - c) < Eps)).ToArray();
        var custom = steps.Where(s => !ChipValues.Any(c => Math.Abs(s - c) < Eps)).ToArray();
        return new ChipState(ChipValues, on, custom);
    }

    /// <summary>Flips one chip; returns the new ascending steps, or null if that would leave none. Custom values are kept and count as steps,
    /// so [0.5, 0.6] minus ½ gives [0.6]: no chip lit, but the user's custom width survives.</summary>
    public static double[]? Toggle(double[] steps, double chip)
    {
        var has = steps.Any(s => Math.Abs(s - chip) < Eps);
        var result = has ? steps.Where(s => Math.Abs(s - chip) >= Eps).ToList() : [.. steps, chip];
        if (result.Count == 0) return null;
        result.Sort();
        return [.. result];
    }

    /// <summary>"Custom (value)" when the value isn't one a control can show; null otherwise.</summary>
    public static string? CustomLabel(double value, double[] options) =>
        options.Any(o => Math.Abs(o - value) < Eps)
            ? null
            : "Custom (" + value.ToString("0.##", CultureInfo.InvariantCulture) + ")";

    /// <summary>Tiled = not in the ignore list. Case-insensitive, no duplicates.</summary>
    public static string[] SetTiled(string[] ignore, string processName, bool tiled)
    {
        var rest = ignore.Where(p => !string.Equals(p, processName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (tiled) return [.. rest];
        // Not tiled: keep the first existing spelling if present, else add.
        var existing = ignore.FirstOrDefault(p => string.Equals(p, processName, StringComparison.OrdinalIgnoreCase));
        rest.Add(existing ?? processName);
        return [.. rest];
    }
}
