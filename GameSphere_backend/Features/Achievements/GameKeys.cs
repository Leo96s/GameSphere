using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GameSphere_backend.Features.Saves.Readers;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Finds the shared key of a game. A game with its own reader uses the identifier of the reader.
/// Any other game uses a hash of its title, because the title is private text written by a user.
/// </summary>
public sealed class GameKeys(SaveReaderCatalog readers)
{
    public const int MaxLength = 80;

    public string FromTitle(string title)
    {
        var name = Simplify(title);
        return readers.GameIds.Contains(name)
            ? name
            : "title:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
    }

    /// <summary>The keys of the games that have their own reader.</summary>
    public IReadOnlySet<string> KnownGames => readers.GameIds;

    public bool IsKnownGame(string key) => readers.GameIds.Contains(key);

    /// <summary>Ignores case, accents and punctuation: "Pokémon: Red" and "pokemon red" are the same game.</summary>
    public static string Simplify(string title)
    {
        var letters = title.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .Select(character => char.IsPunctuation(character) || char.IsWhiteSpace(character) ? '-' : char.ToLowerInvariant(character));
        var name = string.Join('-', new string(letters.ToArray()).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return name.Length > 0 ? name : title;
    }
}
