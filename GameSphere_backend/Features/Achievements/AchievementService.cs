using GameSphere_backend.Data;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>Creates the shared achievements of each game once and records what each user completes.</summary>
public sealed class AchievementService(AppDbContext context, GameKeys gameKeys, HourAchievements hourAchievements, GeneralAchievements general)
{
    private const int RecentCount = 6;

    public async Task<ServiceResponse<GameAchievementsDto>> ListAsync(int userId, int gameId, CancellationToken cancellationToken)
    {
        var entry = await context.LibraryEntries.AsNoTracking().Include(candidate => candidate.PlayTimes)
            .SingleOrDefaultAsync(candidate => candidate.Id == gameId && candidate.UserId == userId, cancellationToken);
        if (entry is null)
        {
            return FeatureResponse.Fail<GameAchievementsDto>("NotFound", "game_not_found");
        }

        var key = entry.GameKey ?? gameKeys.FromTitle(entry.Title);
        var hoursKey = hourAchievements.KeyOf(entry.CatalogGameId, entry.Title);
        var achievements = await context.GameAchievements.AsNoTracking()
            .Where(achievement => (achievement.GameKey == key && achievement.Metric != HourLadder.Metric)
                || (achievement.GameKey == hoursKey && achievement.Metric == HourLadder.Metric))
            .OrderBy(achievement => achievement.Metric).ThenBy(achievement => achievement.Tier)
            .ToListAsync(cancellationToken);
        var earned = await context.EarnedAchievements
            .Where(candidate => candidate.LibraryEntryId == gameId)
            .ToDictionaryAsync(candidate => candidate.GameAchievementId, candidate => candidate.EarnedAt, cancellationToken);
        var best = await MetricsOf(gameId, key)
            .GroupBy(metric => metric.Key)
            .Select(group => new { Metric = group.Key, Value = group.Max(metric => metric.Value) })
            .ToDictionaryAsync(metric => metric.Metric, metric => metric.Value, cancellationToken);
        best[HourLadder.Metric] = (entry.PlayTimes.FirstOrDefault(record => record.Source == entry.SelectedPlayTimeSource)?.Minutes ?? 0) / 60;

        var items = achievements
            .Select(achievement => AchievementDto.From(
                achievement,
                best.GetValueOrDefault(achievement.Metric),
                earned.TryGetValue(achievement.Id, out var earnedAt) ? earnedAt : null))
            .ToList();
        return FeatureResponse.Ok(new GameAchievementsDto(items.Count, items.Count(item => item.State == AchievementState.Done), items));
    }

    /// <summary>The last achievements in any game. Among those of the same save, the highest steps come first.</summary>
    public async Task<IReadOnlyList<RecentAchievementDto>> ListRecentAsync(int userId, CancellationToken cancellationToken)
    {
        var recent = await context.EarnedAchievements.AsNoTracking()
            .Where(earned => earned.LibraryEntry!.UserId == userId)
            .OrderByDescending(earned => earned.EarnedAt)
            .ThenByDescending(earned => earned.GameAchievement!.Tier)
            .ThenBy(earned => earned.GameAchievementId)
            .Take(RecentCount)
            .Select(earned => new { earned.LibraryEntryId, earned.LibraryEntry!.Title, earned.GameAchievement, earned.EarnedAt })
            .ToListAsync(cancellationToken);
        return recent
            .Select(earned => new RecentAchievementDto(
                earned.LibraryEntryId,
                earned.Title,
                AchievementDto.From(earned.GameAchievement!, earned.GameAchievement!.Target, earned.EarnedAt)))
            .ToList();
    }

    public async Task<PlayerProgressDto> GetProgressAsync(int userId, CancellationToken cancellationToken) =>
        await GetProgressAsync(userId, await CountByDifficultyAsync(userId, cancellationToken), cancellationToken);

    /// <summary>For a caller that has the counts already, so that they are not read twice.</summary>
    public async Task<PlayerProgressDto> GetProgressAsync(
        int userId, IReadOnlyDictionary<AchievementDifficulty, int> completed, CancellationToken cancellationToken)
    {
        var xp = completed.Sum(group => (long)AchievementXp.Of(group.Key) * group.Value)
            + (await general.ListAsync(userId, cancellationToken)).Where(goal => goal.State == AchievementState.Done).Sum(goal => (long)goal.Xp);
        var level = PlayerLevel.From(xp);
        return new PlayerProgressDto(xp, level.Level, level.XpInLevel, level.XpForNextLevel, completed.Values.Sum());
    }

    /// <summary>The same achievement counts once, even when the user has the game twice.</summary>
    public Task<Dictionary<AchievementDifficulty, int>> CountByDifficultyAsync(int userId, CancellationToken cancellationToken) =>
        context.EarnedAchievements
            .Where(earned => earned.LibraryEntry!.UserId == userId)
            .Select(earned => new { earned.GameAchievementId, earned.GameAchievement!.Difficulty })
            .Distinct()
            .GroupBy(earned => earned.Difficulty)
            .Select(group => new { Difficulty = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Difficulty, group => group.Count, cancellationToken);

    /// <summary>A save cannot enter the page of another game.</summary>
    public bool IsOtherGame(LibraryEntry entry, SaveReading? reading) =>
        reading?.GameTitle is not null && entry.GameKey is { } key && key != reading.ReaderId;

    public bool HasKnownGame(LibraryEntry entry) => entry.GameKey is { } key && gameKeys.IsKnownGame(key);

    /// <summary>
    /// Records what a save completes. Runs inside the transaction that stores the save, with the
    /// user locked and the entry tracked.
    /// </summary>
    /// <returns>The achievements that were completed now.</returns>
    public async Task<IReadOnlyList<AchievementDto>> ApplyAsync(
        LibraryEntry entry, SaveReading? reading, DateTime earnedAt, CancellationToken cancellationToken)
    {
        if (reading is null || reading.Metrics.Count == 0)
        {
            return [];
        }

        // From here on the game is fixed, so changing the title does not change the achievements.
        entry.GameKey ??= reading.GameTitle is null ? gameKeys.FromTitle(entry.Title) : reading.ReaderId;
        if (gameKeys.IsKnownGame(entry.GameKey) && entry.GameKey != reading.ReaderId)
        {
            // Loose counters from an unknown file say nothing about a game that has its own reader.
            await context.SaveChangesAsync(cancellationToken);
            return [];
        }

        var achievements = await GetOrCreateAsync(entry.GameKey, reading.Metrics.Keys, cancellationToken);
        var earned = await context.EarnedAchievements
            .Where(candidate => candidate.LibraryEntryId == entry.Id)
            .Select(candidate => candidate.GameAchievementId)
            .ToHashSetAsync(cancellationToken);
        var completed = achievements
            .Where(achievement => !earned.Contains(achievement.Id) && reading.Metrics.GetValueOrDefault(achievement.Metric) >= achievement.Target)
            .ToList();
        context.EarnedAchievements.AddRange(completed.Select(achievement =>
            new EarnedAchievement { LibraryEntryId = entry.Id, GameAchievementId = achievement.Id, EarnedAt = earnedAt }));
        await context.SaveChangesAsync(cancellationToken);
        return completed.Select(achievement => AchievementDto.From(achievement, achievement.Target, earnedAt)).ToList();
    }

    /// <summary>
    /// The first save of a game creates its achievements, and later ones reuse them. A save with
    /// information that was never seen in this game only adds achievements.
    /// </summary>
    private async Task<List<GameAchievement>> GetOrCreateAsync(string key, IEnumerable<string> metrics, CancellationToken cancellationToken)
    {
        // Until the end of the transaction, so that two first saves cannot create two sets.
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        var achievements = await context.GameAchievements.Where(achievement => achievement.GameKey == key).ToListAsync(cancellationToken);
        var missing = metrics.Except(achievements.Select(achievement => achievement.Metric)).ToList();
        var created = AchievementGenerator.Generate(key, missing, Random.Shared);
        context.GameAchievements.AddRange(created);
        await context.SaveChangesAsync(cancellationToken);
        return [.. achievements, .. created];
    }

    private IQueryable<SaveMetric> MetricsOf(int gameId, string key)
    {
        var metrics = context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == gameId);
        return gameKeys.IsKnownGame(key) ? metrics.Where(metric => metric.SaveFile!.ReaderId == key) : metrics;
    }
}
