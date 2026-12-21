using Microsoft.EntityFrameworkCore;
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
    }
}
