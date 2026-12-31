using GameSphere_backend.Features.Library;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>One match of the owner of the entry. It has nothing about the other players.</summary>
public sealed class RocketLeagueMatch
{
    public int Id { get; set; }

    public int LibraryEntryId { get; set; }

    /// <summary>Chosen by the app, so that the match counts once.</summary>
    public Guid Key { get; set; }

    public DateTime EndedAt { get; set; }

    public bool Won { get; set; }

    public bool Overtime { get; set; }

    /// <summary>The owner left before the end. If they went back and finished it, the end takes its place.</summary>
    public bool Left { get; set; }

    public int Goals { get; set; }

    public int Shots { get; set; }

    public int Assists { get; set; }

    public int Saves { get; set; }

    public int Demos { get; set; }

    public int Touches { get; set; }

    public int Score { get; set; }

    /// <summary>The number that the game gives to the mode.</summary>
    public int Playlist { get; set; }

    public int Mvp { get; set; }

    public int HatTrick { get; set; }

    public int EpicSave { get; set; }

    public int Savior { get; set; }

    public int AerialGoal { get; set; }

    public int BicycleHit { get; set; }

    public int OvertimeGoal { get; set; }
}

/// <summary>The totals that the owner typed, each standing for everything before its own date.</summary>
public sealed class RocketLeagueCareer
{
    public int LibraryEntryId { get; set; }

    public int? Wins { get; set; }

    public DateTime? WinsAt { get; set; }

    public int? Goals { get; set; }

    public DateTime? GoalsAt { get; set; }

    public int? Mvps { get; set; }

    public DateTime? MvpsAt { get; set; }

    public int? Saves { get; set; }

    public DateTime? SavesAt { get; set; }

    public int? Shots { get; set; }

    public DateTime? ShotsAt { get; set; }

    public int? Assists { get; set; }

    public DateTime? AssistsAt { get; set; }
}

public sealed class RocketLeagueMatchConfiguration : IEntityTypeConfiguration<RocketLeagueMatch>
{
    public void Configure(EntityTypeBuilder<RocketLeagueMatch> builder)
    {
        builder.HasOne<LibraryEntry>().WithMany().HasForeignKey(match => match.LibraryEntryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(match => new { match.LibraryEntryId, match.Key }).IsUnique();
    }
}

public sealed class RocketLeagueCareerConfiguration : IEntityTypeConfiguration<RocketLeagueCareer>
{
    public void Configure(EntityTypeBuilder<RocketLeagueCareer> builder)
    {
        builder.HasKey(career => career.LibraryEntryId);
        builder.Property(career => career.LibraryEntryId).ValueGeneratedNever();
        builder.HasOne<LibraryEntry>().WithOne().HasForeignKey<RocketLeagueCareer>(career => career.LibraryEntryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
