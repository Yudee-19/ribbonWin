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
