using System.Text;

namespace GameSphere_desktop.Discovery;

internal static class GameTitle
{
    public const int MaxLength = 200;

    /// <summary>A title that is safe to show and send, or null when nothing is left of it.</summary>
    public static string? Clean(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var clean = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsWhole(rune) && !Rune.IsControl(rune) && !IsDirectionControl(rune.Value))
            {
                clean.Append(rune.ToString());
            }
        }

        var title = clean.ToString().Trim();
        if (title.Length > MaxLength)
        {
            title = title[..(char.IsHighSurrogate(title[MaxLength - 1]) ? MaxLength - 1 : MaxLength)].Trim();
        }

        return title.Length == 0 ? null : title;
    }

    /// <summary>
    /// What two titles of the same game have in common. Null when it is made only of symbols, which are not compared,
    /// except in a program: its path does not count, so it would be a new game in every search.
    /// </summary>
    public static string? Key(string title, bool isProgram)
        => Simplify(title) is { Length: > 0 } simple ? simple : isProgram ? title : null;

    /// <summary>Only lower case letters and digits, without accents, to compare titles from different stores.</summary>
    public static string Simplify(string title)
        // Normalize refuses a text with half characters or with the ones that Unicode reserves.
        => string.Concat(string.Concat(title.EnumerateRunes().Where(IsWhole)).Normalize(NormalizationForm.FormD)
            .EnumerateRunes()
            .Where(Rune.IsLetterOrDigit)
            .Select(rune => Rune.ToLowerInvariant(rune).ToString()));

    // Half characters become U+FFFD when read as runes. The others are reserved by Unicode and are never text.
    private static bool IsWhole(Rune rune)
        => rune.Value != 0xFFFD && rune.Value is not (>= 0xFDD0 and <= 0xFDEF) && (rune.Value & 0xFFFE) != 0xFFFE;

    // These reorder the text around them, so a title could disguise what is written next to it.
    internal static bool IsDirectionControl(int value)
        => value is 0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
