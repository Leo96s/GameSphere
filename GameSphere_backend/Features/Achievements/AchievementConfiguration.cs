using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Steam;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Achievements;

public sealed class AchievementConfiguration : IEntityTypeConfiguration<GameAchievement>, IEntityTypeConfiguration<EarnedAchievement>,
    IEntityTypeConfiguration<ChapterSighting>, IEntityTypeConfiguration<SteamRepeat>, IEntityTypeConfiguration<UnreadSeen>
{
    public void Configure(EntityTypeBuilder<GameAchievement> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_GameAchievements_Target", "\"Target\" > 0"));
        builder.Property(achievement => achievement.GameKey).HasMaxLength(GameKeys.MaxLength);
        builder.Property(achievement => achievement.Metric).HasMaxLength(SaveMetric.MaxKeyLength);
        builder.Property(achievement => achievement.Difficulty).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(achievement => new { achievement.GameKey, achievement.Metric, achievement.Tier }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<EarnedAchievement> builder)
    {
        builder.HasKey(earned => new { earned.LibraryEntryId, earned.GameAchievementId });
        // For the rows written in SQL, which say nothing about it.
        builder.Property(earned => earned.FromApp).HasDefaultValue(false);
        builder.HasOne(earned => earned.LibraryEntry).WithMany().HasForeignKey(earned => earned.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(earned => earned.GameAchievement).WithMany().HasForeignKey(earned => earned.GameAchievementId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ChapterSighting> builder)
    {
        builder.Property(sighting => sighting.FileName).HasMaxLength(SaveFile.MaxFileNameLength);
        builder.Property(sighting => sighting.Chapter).HasMaxLength(64);
        builder.Property(sighting => sighting.Previous).HasMaxLength(64);
        builder.HasIndex(sighting => new { sighting.LibraryEntryId, sighting.FileName, sighting.Chapter }).IsUnique();
        builder.HasOne(sighting => sighting.LibraryEntry).WithMany().HasForeignKey(sighting => sighting.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<SteamRepeat> builder)
    {
        builder.HasKey(repeat => new { repeat.AppId, repeat.GameAchievementId });
        builder.HasOne<GameAchievement>().WithMany().HasForeignKey(repeat => repeat.GameAchievementId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<UnreadSeen> builder)
    {
        builder.HasKey(seen => seen.Game);
        builder.Property(seen => seen.Game).HasMaxLength(Saves.UnreadSeen.MaxGameLength);
        builder.Property(seen => seen.Reason).HasMaxLength(Saves.Readers.UnreadReason.MaxLength);
    }
}
