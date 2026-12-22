using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Catalog;

/// <summary>
/// A catalogue game that is in at least one library. Holds only what users cannot edit;
/// the title, description, genres and date are copied to each library entry.
/// </summary>
public sealed class CatalogGame
{
    public const int MaxImageIdLength = 64;

    /// <summary>The identifier in IGDB.</summary>
    public int Id { get; set; }

    public string? CoverImageId { get; set; }

    public DateTime RefreshedAt { get; set; }

    public int? StoryMinutes { get; set; }

    public int? NormalMinutes { get; set; }

    public int? CompleteMinutes { get; set; }

    /// <summary>A game without an end, which people play for hundreds or thousands of hours.</summary>
    public bool IsEndless { get; set; }

    public List<CatalogAddOn> AddOns { get; set; } = [];

    /// <summary>Null until they are read.</summary>
    public CatalogTraits? Traits { get; set; }

    /// <summary>Null until the length is asked for, also when there is none.</summary>
    public DateTime? LengthReadAt { get; set; }

    public string? CoverUrl => ToCoverUrl(CoverImageId);

    public static string? ToCoverUrl(string? imageId) =>
        imageId is null ? null : $"https://images.igdb.com/igdb/image/upload/t_cover_big_2x/{imageId}.jpg";
}

public sealed class CatalogGameConfiguration : IEntityTypeConfiguration<CatalogGame>
{
    public void Configure(EntityTypeBuilder<CatalogGame> builder)
    {
        builder.Property(game => game.Id).ValueGeneratedNever();
        builder.Property(game => game.CoverImageId).HasMaxLength(CatalogGame.MaxImageIdLength);
        builder.HasIndex(game => game.RefreshedAt);
        builder.Property(game => game.AddOns).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").HasConversion(
            addOns => JsonSerializer.Serialize(addOns, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<List<CatalogAddOn>>(json, JsonSerializerOptions.Default) ?? new(),
            new ValueComparer<List<CatalogAddOn>>(
                (one, other) => one!.SequenceEqual(other!), addOns => addOns.Count, addOns => addOns.ToList()));
        // Compared as text, because two records with equal lists are not equal.
        builder.Property(game => game.Traits).HasColumnType("jsonb").HasConversion(
            traits => CatalogTraits.ToJson(traits),
            json => CatalogTraits.FromJson(json),
            new ValueComparer<CatalogTraits?>(
                (one, other) => CatalogTraits.ToJson(one) == CatalogTraits.ToJson(other),
                traits => CatalogTraits.ToJson(traits).GetHashCode(),
                traits => traits == null ? null : CatalogTraits.FromJson(CatalogTraits.ToJson(traits))));
    }
}
