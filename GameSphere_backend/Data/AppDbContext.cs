using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.PlaySessions;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;

using GameSphere_backend.Features.RocketLeague;
namespace GameSphere_backend.Data;

/// <summary>
/// Session with the GameSphere database.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users { get; set; }

    public DbSet<LibraryEntry> LibraryEntries { get; set; }

    public DbSet<CatalogGame> CatalogGames { get; set; }

    public DbSet<PlayTimeRecord> PlayTimeRecords { get; set; }

    public DbSet<ChapterSighting> ChapterSightings { get; set; }

    public DbSet<SteamRepeat> SteamRepeats { get; set; }

    public DbSet<UnreadSeen> UnreadSeen { get; set; }

    public DbSet<SaveFile> SaveFiles { get; set; }

    public DbSet<SaveMetric> SaveMetrics { get; set; }

    public DbSet<GameAchievement> GameAchievements { get; set; }

    public DbSet<EarnedAchievement> EarnedAchievements { get; set; }

    public DbSet<SteamAccount> SteamAccounts { get; set; }

    public DbSet<SteamAchievement> SteamAchievements { get; set; }

    public DbSet<SteamGameReading> SteamGames { get; set; }

    public DbSet<Device> Devices { get; set; }

    public DbSet<DevicePairing> DevicePairings { get; set; }

    public DbSet<PlaySession> PlaySessions { get; set; }

    public DbSet<RocketLeagueMatch> RocketLeagueMatches { get; set; }

    public DbSet<RocketLeagueCareer> RocketLeagueCareers { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
