using System.Text.Json;

namespace GameSphere_backend.Features.Catalog;

/// <summary>What the medals need to know about a game, already clean. It is never sent to the site.</summary>
public sealed record CatalogTraits
{
    /// <summary>The IGDB slugs of the genres, themes, game modes and player perspectives.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The series, by their IGDB identifiers.</summary>
    public IReadOnlyList<int> Collections { get; init; } = [];

    /// <summary>The companies that developed the game, by their IGDB identifiers.</summary>
    public IReadOnlyList<int> Developers { get; init; } = [];

    /// <summary>The countries of those companies, by the numbers that IGDB uses.</summary>
    public IReadOnlyList<int> Countries { get; init; } = [];

    /// <summary>From 0 to 100.</summary>
    public double? Rating { get; init; }

    public int Votes { get; init; }

    public static string ToJson(CatalogTraits? traits) => JsonSerializer.Serialize(traits, JsonSerializerOptions.Default);

    public static CatalogTraits FromJson(string json) => JsonSerializer.Deserialize<CatalogTraits>(json, JsonSerializerOptions.Default) ?? new();
}
