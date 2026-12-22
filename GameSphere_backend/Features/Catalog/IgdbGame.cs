using System.Text.RegularExpressions;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Catalog;

/// <summary>The fields read from the IGDB answer. Everything can be missing.</summary>
internal sealed partial record IgdbGame(
    int Id, string? Name, string? Summary, long? FirstReleaseDate, List<IgdbName?>? Genres, List<IgdbName?>? Themes, IgdbCover? Cover,
    List<IgdbSlug?>? GameModes, List<IgdbAddOn?>? Dlcs, List<IgdbAddOn?>? Expansions, List<IgdbSlug?>? PlayerPerspectives,
    List<int?>? Collections, List<IgdbInvolvedCompany?>? InvolvedCompanies, double? TotalRating, int? TotalRatingCount)
{
    // Far above what a game has, so that a strange answer cannot fill the database.
    private const int MaxTags = 64;
    private const int MaxNumbers = 32;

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
                (Genres ?? []).Concat(Themes ?? []).OfType<IgdbName>()
                    .Select(genre => KnownGenres.GetValueOrDefault(genre.Name ?? string.Empty))
                    .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList(),
                ToDate(FirstReleaseDate),
                Cover?.ImageId is { } image && ImageId().IsMatch(image) ? image : null,
                EndlessGames.Ids.Contains(Id) || (GameModes ?? []).Any(mode => mode?.Slug?.StartsWith("massively", StringComparison.Ordinal) == true),
                (Expansions ?? []).Concat(Dlcs ?? []).OfType<IgdbAddOn>()
                    .Select(addOn => new CatalogAddOnDetails(addOn.Id, Clean(addOn.Name, LibraryEntry.MaxTitleLength)))
                    .Where(addOn => addOn.Id > 0 && addOn.Name.Length > 0).DistinctBy(addOn => addOn.Id).ToList(),
                ToTraits());
    }

    private CatalogTraits ToTraits()
    {
        var developers = (InvolvedCompanies ?? [])
            .Where(involved => involved?.Developer == true)
            .Select(involved => involved!.Company)
            .OfType<IgdbCompany>()
            .Where(company => company.Id > 0)
            .ToList();
        return new CatalogTraits
        {
            Tags = (Genres ?? []).Concat(Themes ?? []).Select(named => named?.Slug)
                .Concat((GameModes ?? []).Concat(PlayerPerspectives ?? []).Select(tagged => tagged?.Slug))
                .OfType<string>().Where(slug => Slug().IsMatch(slug)).Distinct().Take(MaxTags).ToList(),
            Collections = Numbers(Collections ?? []),
            Developers = Numbers(developers.Select(company => (int?)company.Id)),
            Countries = Numbers(developers.Select(company => company.Country)),
            Rating = TotalRating is >= 0 and <= 100 ? TotalRating : null,
            Votes = Math.Max(TotalRatingCount ?? 0, 0),
        };
    }

    private static List<int> Numbers(IEnumerable<int?> numbers) =>
        numbers.OfType<int>().Where(number => number > 0).Distinct().Take(MaxNumbers).ToList();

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

    [GeneratedRegex(@"\A[a-z0-9-]{1,64}\z")]
    private static partial Regex Slug();
}

internal sealed record IgdbName(string? Name, string? Slug);

/// <summary>A game mode or a player perspective.</summary>
internal sealed record IgdbSlug(string? Slug);

internal sealed record IgdbInvolvedCompany(bool? Developer, IgdbCompany? Company);

internal sealed record IgdbCompany(int Id, int? Country);

internal sealed record IgdbAddOn(int Id, string? Name);

internal sealed record IgdbCover(string? ImageId);
