using System.Globalization;

namespace GameSphere_desktop.Discovery;

internal static class PlayTime
{
    private const int MaxMinutes = 60_000_000;

    /// <summary>Whole minutes, or null when there are none or the value cannot be true.</summary>
    public static int? Parse(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes) && minutes is >= 1 and <= MaxMinutes
            ? (int)minutes
            : null;
}
