using GameSphere_backend.Features.Achievements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Library;

public sealed class LibraryConfiguration : IEntityTypeConfiguration<LibraryEntry>, IEntityTypeConfiguration<PlayTimeRecord>
{
    private const int EnumLength = 20;

    public void Configure(EntityTypeBuilder<LibraryEntry> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_LibraryEntries_ReviewScore", $"\"ReviewScore\" >= 0 AND \"ReviewScore\" <= {LibraryEntry.MaxReviewScore}"));
        builder.Property(entry => entry.ReviewText).HasMaxLength(LibraryEntry.MaxReviewLength);
        builder.Property(entry => entry.CoverContentType).HasMaxLength(LibraryEntry.MaxContentTypeLength);
        builder.Property(entry => entry.Title).HasMaxLength(LibraryEntry.MaxTitleLength);
        builder.Property(entry => entry.Description).HasMaxLength(LibraryEntry.MaxDescriptionLength);
        builder.Property(entry => entry.GameKey).HasMaxLength(GameKeys.MaxLength);
        builder.Property(entry => entry.CardColor).HasConversion<string>().HasMaxLength(EnumLength);
        builder.Property(entry => entry.Status).HasConversion<string>().HasMaxLength(EnumLength);
        builder.Property(entry => entry.SelectedPlayTimeSource).HasConversion<string>().HasMaxLength(EnumLength);
        builder.HasOne(entry => entry.User).WithMany().HasForeignKey(entry => entry.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(entry => entry.CatalogGame).WithMany().HasForeignKey(entry => entry.CatalogGameId).OnDelete(DeleteBehavior.SetNull);
        // Also serves the lookups by user.
        builder.HasIndex(entry => new { entry.UserId, entry.Title }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<PlayTimeRecord> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_PlayTimeRecords_Minutes", $"\"Minutes\" >= 0 AND \"Minutes\" <= {PlayTimeRecord.MaxMinutes}"));
        builder.Property(record => record.Source).HasConversion<string>().HasMaxLength(EnumLength);
        builder.HasOne<LibraryEntry>().WithMany(entry => entry.PlayTimes)
            .HasForeignKey(record => record.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(record => new { record.LibraryEntryId, record.Source }).IsUnique();
    }
}
