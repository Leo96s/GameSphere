namespace GameSphere_backend.Features.Catalog;

/// <summary>A game as the catalogue describes it, already clean and within our limits.</summary>
public sealed record CatalogGameDetails(
    int Id, string Title, string Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, string? CoverImageId,
    bool IsEndless, IReadOnlyList<CatalogAddOnDetails> AddOns, CatalogTraits Traits);

/// <summary>An expansion or DLC, by its own IGDB identifier.</summary>
public sealed record CatalogAddOnDetails(int Id, string Name);

public sealed record CatalogGameDto(
    int Id, string Title, string Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, string? CoverUrl)
{
    public static CatalogGameDto From(CatalogGameDetails game) => new(
        game.Id, game.Title, game.Description, game.Genres, game.ReleaseDate, CatalogGame.ToCoverUrl(game.CoverImageId));
}

/// <summary>The catalogue is off, slow, or answered something that cannot be used.</summary>
public sealed class CatalogUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);
