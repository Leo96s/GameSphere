using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Saves;

public sealed class SaveFileConfiguration : IEntityTypeConfiguration<SaveFile>
{
    public void Configure(EntityTypeBuilder<SaveFile> builder)
    {
        builder.Property(save => save.UnreadReason).HasMaxLength(Readers.UnreadReason.MaxLength);
        builder.ToTable(table => table.HasCheckConstraint("CK_SaveFiles_SizeBytes", "\"SizeBytes\" > 0"));
        builder.Property(save => save.FileName).HasMaxLength(SaveFile.MaxFileNameLength);
        builder.Property(save => save.ReaderId).HasMaxLength(SaveMetric.MaxKeyLength);
        builder.HasIndex(save => save.ReadRevision);
        builder.HasOne(save => save.LibraryEntry).WithMany().HasForeignKey(save => save.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(save => new { save.LibraryEntryId, save.Version }).IsUnique();
        builder.HasIndex(save => save.StorageKey).IsUnique();
    }
}
