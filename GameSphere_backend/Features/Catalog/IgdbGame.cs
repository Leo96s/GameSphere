using System.Text.RegularExpressions;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Catalog;

/// <summary>The fields read from the IGDB answer. Everything can be missing.</summary>
internal sealed partial record IgdbGame(
    int Id, string? Name, string? Summary, long? FirstReleaseDate, List<IgdbName>? Genres, List<IgdbName>? Themes, IgdbCover? Cover)
{
    /// <summary>IGDB has action and survival as themes, not genres.</summary>
    private static readonly Dictionary<string, string> KnownGenres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Action"] = "action",
        ["Fighting"] = "action",
        ["Shooter"] = "action",
        ["Hack and slash/Beat 'em up"] = "action",
        ["Adventure"] = "adventure",
        ["Point-and-click"] = "adventure",
        ["Platform"] = "platformer",
        ["Puzzle"] = "puzzle",
        ["Role-playing (RPG)"] = "rpg",
        ["Simulator"] = "simulation",
        ["Survival"] = "survival",
    };

    /// <returns>The clean game, or null when it has no title.</returns>
    public CatalogGameDetails? ToDetails()
    {
        var title = Clean(Name, LibraryEntry.MaxTitleLength);
        return Id <= 0 || title.Length == 0
            ? null
            : new CatalogGameDetails(
                Id,
                title,
                Clean(Summary, LibraryEntry.MaxDescriptionLength),
                (Genres ?? []).Concat(Themes ?? [])
                    .Select(genre => KnownGenres.GetValueOrDefault(genre.Name ?? string.Empty))
                    .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList(),
                ToDate(FirstReleaseDate),
                Cover?.ImageId is { } image && ImageId().IsMatch(image) ? image : null);
    }

    private static string Clean(string? text, int maxLength)
    {
        var clean = (text ?? string.Empty).Replace("\0", string.Empty).Trim();
        if (clean.Length <= maxLength)
        {
            return clean;
        }

        // Do not cut an emoji in half.
        return clean[..(char.IsHighSurrogate(clean[maxLength - 1]) ? maxLength - 1 : maxLength)].TrimEnd();
    }

    private static DateOnly? ToDate(long? seconds) =>
        seconds is { } value && value >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && value <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(value).UtcDateTime)
            : null;

    // The identifier becomes part of an address, so nothing else is accepted.
    [GeneratedRegex(@"\A[a-z0-9_]{1,64}\z")]
    private static partial Regex ImageId();
}

internal sealed record IgdbName(string? Name);

internal sealed record IgdbCover(string? ImageId);
