using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Steam;

/// <summary>What there is of the set of a game. Stale is an old one that could not be read again now.</summary>
public enum SteamSetState
{
    UpToDate,
    Stale,
    Unavailable,
}

/// <summary>
/// The achievements of each Steam game, shared by every user that has it. Achievements are only
/// added, and their difficulty never changes, so nobody's XP changes on its own.
/// </summary>
public sealed class SteamAchievementSets(AppDbContext context, SteamClient client, TimeProvider clock, GameKeys gameKeys, ILogger<SteamAchievementSets> logger)
{
    public const string Metric = "steam";

    /// <summary>How long a set stays before it is read again.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public static string KeyOf(int appId) => $"{Metric}:{appId}";

    /// <summary>
    /// The one place that says which games show and count the whole official list: those of a linked account that are not
    /// known to be outside it, and those whose record on a PC proved to work. The other games with a Steam number only
    /// show and count what was already earned in them. Steam answers for a game in which it gave one, whatever its list of
    /// games says (shared by a family, given back or free), so that one is as a game of the account.
    /// </summary>
    public static IQueryable<LibraryEntry> GamesWithSets(AppDbContext context) => context.LibraryEntries
        .Where(entry => entry.SteamAppId != null && (entry.HasSteamRecord
            || (entry.IsInSteamAccount != false && context.SteamAccounts.Any(account => account.UserId == entry.UserId))
            || SteamEarned(context).Any(earned => earned.LibraryEntryId == entry.Id)));

    /// <summary>The achievements that Steam itself gave, of the game that each entry has now.</summary>
    public static IQueryable<EarnedAchievement> SteamEarned(AppDbContext context) => context.EarnedAchievements
        .Where(earned => !earned.FromApp && earned.GameAchievement!.Metric == Metric
            && earned.GameAchievement.GameKey == Metric + ":" + earned.LibraryEntry!.SteamAppId);

    /// <summary>
    /// Reads the set of a game when it was never read or is older than <paramref name="maxAge"/>.
    /// The caller must not have a transaction, because Steam is asked before one is opened.
    /// </summary>
    /// <returns>Unavailable when the set was never read and could not be read now.</returns>
    public async Task<SteamSetState> EnsureAsync(int appId, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        var readAt = await ReadAtAsync(appId, cancellationToken);
        if (readAt >= Now - maxAge)
        {
            return SteamSetState.UpToDate;
        }

        IReadOnlyList<SteamSchemaAchievement> portuguese, english;
        IReadOnlyDictionary<string, double> percentages;
        try
        {
            var inPortuguese = client.GetSchemaAsync(appId, "portuguese", cancellationToken);
            var inEnglish = client.GetSchemaAsync(appId, "english", cancellationToken);
            await Task.WhenAll(inPortuguese, inEnglish);
            (portuguese, english) = (await inPortuguese, await inEnglish);
            percentages = portuguese.Count + english.Count == 0
                ? new Dictionary<string, double>()
                : await client.GetPercentagesAsync(appId, cancellationToken);
            // Every game with achievements has percentages, so Steam failed to give them.
            if (portuguese.Count + english.Count > 0 && !portuguese.Concat(english).Any(achievement => percentages.ContainsKey(achievement.ApiName)))
            {
                throw new SteamUnavailableException("Steam gave no percentage of any achievement.");
            }
        }
        catch (SteamUnavailableException exception)
        {
            logger.LogWarning(exception, "The achievements of Steam game {AppId} could not be read.", appId);
            return readAt is null ? SteamSetState.Unavailable : SteamSetState.Stale;
        }

        await StoreAsync(appId, portuguese, english, percentages, maxAge, cancellationToken);
        return SteamSetState.UpToDate;
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private Task<DateTime?> ReadAtAsync(int appId, CancellationToken cancellationToken) =>
        context.SteamGames.Where(game => game.AppId == appId).Select(game => (DateTime?)game.AchievementsReadAt)
            .SingleOrDefaultAsync(cancellationToken);

    private async Task StoreAsync(
        int appId, IReadOnlyList<SteamSchemaAchievement> portuguese, IReadOnlyList<SteamSchemaAchievement> english,
        IReadOnlyDictionary<string, double> percentages, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        var key = KeyOf(appId);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Until the end of the transaction, so that two readings cannot create two sets.
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        if (await ReadAtAsync(appId, cancellationToken) >= Now - maxAge)
        {
            return;
        }

        var known = await context.SteamAchievements.Where(achievement => achievement.AppId == appId)
            .ToDictionaryAsync(achievement => achievement.ApiName, StringComparer.Ordinal, cancellationToken);
        var tier = await context.GameAchievements.Where(achievement => achievement.GameKey == key && achievement.Metric == Metric)
            .MaxAsync(achievement => (int?)achievement.Tier, cancellationToken) ?? 0;
        var inPortuguese = portuguese.ToDictionary(achievement => achievement.ApiName, StringComparer.Ordinal);
        var inEnglish = english.ToDictionary(achievement => achievement.ApiName, StringComparer.Ordinal);
        // In the order of the schema, which gives the tiers.
        foreach (var name in english.Concat(portuguese).Select(achievement => achievement.ApiName).Distinct(StringComparer.Ordinal))
        {
            var pt = inPortuguese.GetValueOrDefault(name);
            var en = inEnglish.GetValueOrDefault(name);
            double? percent = percentages.TryGetValue(name, out var value) ? value : null;
            if (!known.TryGetValue(name, out var achievement))
            {
                // Without a percentage it would be unique for ever, so it waits for a later reading.
                if (percent is null)
                {
                    continue;
                }

                achievement = new SteamAchievement
                {
                    AppId = appId,
                    ApiName = name,
                    NamePt = name,
                    NameEn = name,
                    GameAchievement = new GameAchievement
                    {
                        GameKey = key, Metric = Metric, Tier = ++tier, Target = 1, Difficulty = DifficultyOf(percent.Value),
                    },
                };
                context.SteamAchievements.Add(achievement);
            }

            achievement.NamePt = pt?.Name ?? en?.Name ?? name;
            achievement.NameEn = en?.Name ?? pt?.Name ?? name;
            achievement.DescriptionPt = pt?.Description ?? en?.Description;
            achievement.DescriptionEn = en?.Description ?? pt?.Description;
            achievement.Icon = en?.Icon ?? pt?.Icon;
            achievement.IconGray = en?.IconGray ?? pt?.IconGray;
            achievement.IsHidden = (en?.IsHidden ?? false) || (pt?.IsHidden ?? false);
            achievement.Percent = percent ?? achievement.Percent;
        }

        await context.SaveChangesAsync(cancellationToken);
        var entries = await context.LibraryEntries.Where(entry => entry.SteamAppId == appId)
            .Select(entry => new { entry.GameKey, entry.Title }).ToListAsync(cancellationToken);
        // Always in the same order, since each one is locked.
        foreach (var gameKey in entries.Select(entry => entry.GameKey ?? gameKeys.FromTitle(entry.Title)).Distinct().Order(StringComparer.Ordinal))
        {
            await SteamRepeats.RefreshAsync(context, gameKey, appId, cancellationToken);
        }

        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "SteamGames" ("AppId", "AchievementsReadAt") VALUES ({appId}, {Now})
            ON CONFLICT ("AppId") DO UPDATE SET "AchievementsReadAt" = EXCLUDED."AchievementsReadAt"
            """,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    private static AchievementDifficulty DifficultyOf(double percent) => percent switch
    {
        >= 50 => AchievementDifficulty.Easy,
        >= 20 => AchievementDifficulty.Medium,
        >= 5 => AchievementDifficulty.Hard,
        >= 2 => AchievementDifficulty.Epic,
        >= 0.5 => AchievementDifficulty.Legendary,
        _ => AchievementDifficulty.Unique,
    };
}
