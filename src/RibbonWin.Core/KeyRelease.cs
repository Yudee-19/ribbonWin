namespace RibbonWin.Core;

/// <summary>One synthesized key event: a virtual key going down or up.</summary>
public readonly record struct KeyStroke(ushort Vk, bool Up);

/// <summary>Recovery after a partial SendInput: which keys the sent prefix left held down.</summary>
public static class KeyRelease
{
    /// <summary>
    /// The keys pressed by the first <paramref name="sent"/> strokes and not released by them, in the order they must
    /// be released (reverse of pressing). Empty when everything was sent or nothing was.
    /// </summary>
    public static IReadOnlyList<ushort> StillDown(IReadOnlyList<KeyStroke> strokes, int sent)
    {
        sent = Math.Clamp(sent, 0, strokes.Count);
        var down = new List<ushort>();
        for (int i = 0; i < sent; i++)
        {
            if (strokes[i].Up) down.Remove(strokes[i].Vk);
            else if (!down.Contains(strokes[i].Vk)) down.Add(strokes[i].Vk);
        }
        down.Reverse();
        return down;
    }
}
