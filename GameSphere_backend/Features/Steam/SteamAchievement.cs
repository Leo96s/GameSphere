using GameSphere_backend.Features.Achievements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Steam;

/// <summary>What Steam says about one achievement of the shared set. It is refreshed every week.</summary>
public sealed class SteamAchievement
{
    public const int MaxApiNameLength = 128;
    public const int MaxNameLength = 256;
    public const int MaxDescriptionLength = 1024;
    public const int IconLength = 40;

    public int GameAchievementId { get; set; }

    public GameAchievement? GameAchievement { get; set; }

    public int AppId { get; set; }

    /// <summary>The name that Steam uses between programs.</summary>
    public required string ApiName { get; set; }

    public required string NamePt { get; set; }

    public required string NameEn { get; set; }

    public string? DescriptionPt { get; set; }

    public string? DescriptionEn { get; set; }

    public string? Icon { get; set; }

    public string? IconGray { get; set; }

    public bool IsHidden { get; set; }

    /// <summary>The players that have it, from 0 to 100.</summary>
    public double Percent { get; set; }
}

/// <summary>When the set of a Steam game was last read, also when it has no achievements.</summary>
public sealed class SteamGameReading
{
    public int AppId { get; set; }

    public DateTime AchievementsReadAt { get; set; }
}

public sealed class SteamAchievementConfiguration : IEntityTypeConfiguration<SteamAchievement>, IEntityTypeConfiguration<SteamGameReading>
{
    public void Configure(EntityTypeBuilder<SteamAchievement> builder)
    {
        builder.HasKey(achievement => achievement.GameAchievementId);
        builder.HasOne(achievement => achievement.GameAchievement).WithOne()
            .HasForeignKey<SteamAchievement>(achievement => achievement.GameAchievementId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(achievement => achievement.ApiName).HasMaxLength(SteamAchievement.MaxApiNameLength);
        builder.Property(achievement => achievement.NamePt).HasMaxLength(SteamAchievement.MaxNameLength);
        builder.Property(achievement => achievement.NameEn).HasMaxLength(SteamAchievement.MaxNameLength);
        builder.Property(achievement => achievement.DescriptionPt).HasMaxLength(SteamAchievement.MaxDescriptionLength);
        builder.Property(achievement => achievement.DescriptionEn).HasMaxLength(SteamAchievement.MaxDescriptionLength);
        builder.Property(achievement => achievement.Icon).HasMaxLength(SteamAchievement.IconLength);
        builder.Property(achievement => achievement.IconGray).HasMaxLength(SteamAchievement.IconLength);
        builder.HasIndex(achievement => new { achievement.AppId, achievement.ApiName }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<SteamGameReading> builder)
    {
        builder.ToTable("SteamGames");
        builder.HasKey(game => game.AppId);
        builder.Property(game => game.AppId).ValueGeneratedNever();
    }
}
