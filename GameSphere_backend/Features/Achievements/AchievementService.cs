using GameSphere_backend.Data;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.RocketLeague;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>Creates the shared achievements of each game once and records what each user completes.</summary>
public sealed class AchievementService(
    AppDbContext context, GameKeys gameKeys, HourAchievements hourAchievements, GeneralAchievements general,
    RocketLeagueAchievements rocketLeague, ILogger<AchievementService> logger)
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
        var steamKey = await SteamAchievementSets.GamesWithSets(context).AnyAsync(found => found.Id == gameId, cancellationToken)
            ? SteamAchievementSets.KeyOf(entry.SteamAppId!.Value)
            : null;
        var earned = await context.EarnedAchievements
            .Where(candidate => candidate.LibraryEntryId == gameId)
            .ToDictionaryAsync(candidate => candidate.GameAchievementId, cancellationToken);
        var achievements = await context.GameAchievements.AsNoTracking()
            .Where(achievement => (achievement.GameKey == key && achievement.Metric != HourLadder.Metric
                    && !achievement.Metric.StartsWith(RocketLeagueLadder.Prefix))
                || (achievement.GameKey == hoursKey
                    && (achievement.Metric == HourLadder.Metric || achievement.Metric.StartsWith(RocketLeagueLadder.Prefix)))
                || (achievement.GameKey == steamKey && achievement.Metric == SteamAchievementSets.Metric))
            .OrderBy(achievement => achievement.Metric).ThenBy(achievement => achievement.Tier)
            .ToListAsync(cancellationToken);
        var best = await MetricsOf(gameId, key)
            .GroupBy(metric => metric.Key)
            .Select(group => new { Metric = group.Key, Value = group.Max(metric => metric.Value) })
            .ToDictionaryAsync(metric => metric.Metric, metric => metric.Value, cancellationToken);
        best[HourLadder.Metric] = (entry.PlayTimes.FirstOrDefault(record => record.Source == entry.SelectedPlayTimeSource)?.Minutes ?? 0) / 60;
        if (entry.CatalogGameId == RocketLeagueLadder.CatalogGameId)
        {
            foreach (var (metric, value) in (await rocketLeague.ReadAsync(gameId, cancellationToken)).Values)
            {
                best[metric] = value;
            }
        }

        // Only what was proven: the highest number of chapters that this entry earned.
        best[ChapterProgress.Metric] = achievements.Count(achievement => achievement.Metric == ChapterProgress.Metric && earned.ContainsKey(achievement.Id));
        if (steamKey is not null)
        {
            var repeated = await context.SteamRepeats.Where(repeat => repeat.AppId == entry.SteamAppId)
                .Select(repeat => repeat.GameAchievementId).ToHashSetAsync(cancellationToken);
            achievements.RemoveAll(achievement => repeated.Contains(achievement.Id) && !earned.ContainsKey(achievement.Id));
        }

        // Steam only says if it is done, whatever a save counts under the same name.
        best.Remove(SteamAchievementSets.Metric);
        var steam = await SteamDetailsAsync(achievements, cancellationToken);
        // A hidden one that the user earned in another copy of the game is not a secret any more.
        var hidden = steam.Values.Where(achievement => achievement.IsHidden).Select(achievement => achievement.GameAchievementId).ToList();
        var revealed = hidden.Count == 0
            ? []
            : await context.EarnedAchievements
                .Where(candidate => candidate.LibraryEntry!.UserId == userId && hidden.Contains(candidate.GameAchievementId))
                .Select(candidate => candidate.GameAchievementId)
                .ToHashSetAsync(cancellationToken);

        var position = await AchievementPositions.ReadAsync(
            context, achievements.Select(achievement => (gameId, achievement)), cancellationToken);
        var items = achievements
            .Select(achievement => AchievementDto.From(
                achievement,
                best.GetValueOrDefault(achievement.Metric),
                earned.GetValueOrDefault(achievement.Id)?.EarnedAt,
                position(gameId, achievement),
                steam.GetValueOrDefault(achievement.Id),
                revealed.Contains(achievement.Id),
                earned.GetValueOrDefault(achievement.Id)?.FromApp ?? false))
            .ToList();
        var isOutside = entry.HasSteamRecord && items.Any(item => item.Metric == SteamAchievementSets.Metric)
            && !await SteamAchievementSets.SteamEarned(context).AnyAsync(found => found.LibraryEntryId == gameId, cancellationToken)
            && (entry.IsInSteamAccount == false
                || !await context.SteamAccounts.AnyAsync(account => account.UserId == userId, cancellationToken));
        return FeatureResponse.Ok(new GameAchievementsDto(
            items.Count, items.Count(item => item.State == AchievementState.Done), items, isOutside));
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
            .Select(earned => new { earned.LibraryEntryId, earned.LibraryEntry!.Title, earned.GameAchievement, earned.EarnedAt, earned.FromApp })
            .ToListAsync(cancellationToken);
        var steam = await SteamDetailsAsync(recent.Select(earned => earned.GameAchievement!), cancellationToken);
        var position = await AchievementPositions.ReadAsync(
            context, recent.Select(earned => (earned.LibraryEntryId, earned.GameAchievement!)), cancellationToken);
        return recent
            .Select(earned => new RecentAchievementDto(
                earned.LibraryEntryId,
                earned.Title,
                AchievementDto.From(
                    earned.GameAchievement!, earned.GameAchievement!.Target, earned.EarnedAt,
                    position(earned.LibraryEntryId, earned.GameAchievement), steam.GetValueOrDefault(earned.GameAchievement.Id),
                    fromApp: earned.FromApp)))
            .ToList();
    }

    /// <summary>By the identifier of the achievement. Empty without asking when none came from Steam.</summary>
    private async Task<Dictionary<int, SteamAchievement>> SteamDetailsAsync(
        IEnumerable<GameAchievement> achievements, CancellationToken cancellationToken)
    {
        var ids = achievements.Where(achievement => achievement.Metric == SteamAchievementSets.Metric)
            .Select(achievement => achievement.Id).ToList();
        return ids.Count == 0
            ? []
            : await context.SteamAchievements.AsNoTracking()
                .Where(achievement => ids.Contains(achievement.GameAchievementId))
                .ToDictionaryAsync(achievement => achievement.GameAchievementId, cancellationToken);
    }

    public async Task<PlayerProgressDto> GetProgressAsync(int userId, CancellationToken cancellationToken) =>
        await GetProgressAsync(userId, await CountByDifficultyAsync(userId, cancellationToken), cancellationToken);

    /// <summary>For a caller that has the counts already, so that they are not read twice.</summary>
    public async Task<PlayerProgressDto> GetProgressAsync(
        int userId, IReadOnlyDictionary<AchievementDifficulty, int> completed, CancellationToken cancellationToken)
    {
        var xp = completed.Sum(group => (long)AchievementXp.Of(group.Key) * group.Value)
            + (await general.ListAsync(userId, cancellationToken)).Sum(group => (long)group.EarnedXp);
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
    /// For a game that has its own reader now: it leaves the achievements of the unknown game. The hour and Steam
    /// achievements do not come from saves, so they stay. Runs inside the transaction of the caller, with the entry tracked.
    /// </summary>
    public async Task LeaveUnknownGameAsync(LibraryEntry entry, CancellationToken cancellationToken)
    {
        await context.EarnedAchievements.Where(earned => earned.LibraryEntryId == entry.Id && earned.GameAchievement!.Metric != HourLadder.Metric
            && earned.GameAchievement.Metric != SteamAchievementSets.Metric
            && !earned.GameAchievement.Metric.StartsWith(RocketLeagueLadder.Prefix)).ExecuteDeleteAsync(cancellationToken);
        await context.ChapterSightings.Where(sighting => sighting.LibraryEntryId == entry.Id).ExecuteDeleteAsync(cancellationToken);
        entry.GameKey = null;
    }

    /// <summary>
    /// A game without its own reader keeps at most 40 save measures: first those already in its set, then the new ones
    /// in the order of the dictionary. Runs inside the transaction that stores the reading, before it is stored.
    /// </summary>
    /// <returns>The reading with only the measures that stay.</returns>
    public async Task<SaveReading?> LimitAsync(LibraryEntry entry, SaveReading? reading, CancellationToken cancellationToken)
    {
        if (reading is null || reading.ReaderId != AutomaticReader.Id || reading.Metrics.Count == 0)
        {
            return reading;
        }

        // Without the level, the best marks and the percentage, which can go down.
        var totals = reading.Metrics
            .Where(metric => metric.Key != RecordVocabulary.LevelKey && metric.Key != SaveMetricKeys.Completion
                && !RecordVocabulary.MarkKeys.Contains(metric.Key))
            .ToDictionary(metric => metric.Key, metric => metric.Value);
        var key = KeyOf(entry, reading);
        var present = new HashSet<string>();
        if (!gameKeys.IsKnownGame(key))
        {
            // Held until the set has the new ones, so that simultaneous saves cannot pass the maximum.
            await LockSetAsync(key, cancellationToken);
            present = await context.GameAchievements
                .Where(achievement => achievement.GameKey == key && achievement.Metric != HourLadder.Metric
                    && achievement.Metric != SteamAchievementSets.Metric && achievement.Metric != ChapterProgress.Metric
                    && !achievement.Metric.StartsWith(RocketLeagueLadder.Prefix))
                .Select(achievement => achievement.Metric)
                .ToHashSetAsync(cancellationToken);
        }

        var added = reading.Metrics.Keys.Where(metric => !present.Contains(metric))
            // A single thing does not make a measure, and a counter that the game has says more.
            .Where(metric => !StoryVocabulary.IsMark(metric) || (reading.Metrics[metric] >= StoryVocabulary.MinThings
                && !(StoryVocabulary.CounterOf(metric) is { } counter && present.Contains(counter))))
            .OrderBy(CounterVocabulary.OrderOf)
            .Take(Math.Max(0, CounterVocabulary.MaxPerGame - present.Count))
            .ToHashSet();
        var kept = reading.Metrics.Where(metric => present.Contains(metric.Key) || added.Contains(metric.Key))
            .ToDictionary(metric => metric.Key, metric => metric.Value);
        // Only single things: as if nothing had been read, so the game of the entry is not fixed.
        return kept.Count == 0 && reading.Chapter is null && reading.Metrics.Keys.All(StoryVocabulary.IsMark)
            ? null
            : reading with { Metrics = kept, Totals = totals };
    }

    /// <summary>
    /// Records what a save completes. Runs inside the transaction that stores the save, with the
    /// user locked and the entry tracked.
    /// </summary>
    /// <returns>The achievements that were completed now.</returns>
    public async Task<IReadOnlyList<AchievementDto>> ApplyAsync(
        LibraryEntry entry, SaveReading? reading, SaveFile save, CancellationToken cancellationToken)
    {
        var earnedAt = save.UploadedAt;
        // An automatic reading is only empty when the set of the game is full, and the game is still fixed.
        if (reading is null || (reading.Metrics.Count == 0 && reading.ReaderId != AutomaticReader.Id))
        {
            return [];
        }

        // From here on the game is fixed, so changing the title does not change the achievements.
        entry.GameKey = KeyOf(entry, reading);
        if (gameKeys.IsKnownGame(entry.GameKey) && entry.GameKey != reading.ReaderId)
        {
            // Loose counters from an unknown file say nothing about a game that has its own reader.
            await context.SaveChangesAsync(cancellationToken);
            return [];
        }

        var (achievements, hasGrown) = await GetOrCreateAsync(entry.GameKey, reading.Metrics.Keys, cancellationToken, reading.Metrics);
        var values = reading.Metrics.ToDictionary(metric => metric.Key, metric => metric.Value);
        // A counter of chapters that the game already has is what counts.
        if (reading.Chapter is { } chapter && !achievements.Any(achievement => achievement.Metric == CounterVocabulary.ChaptersKey))
        {
            var passed = await ChapterProgress.RecordAsync(context, entry, chapter, reading.Totals ?? reading.Metrics, save, cancellationToken);
            var created = ChapterProgress.Grow(entry.GameKey, achievements, passed).ToList();
            context.GameAchievements.AddRange(created);
            await context.SaveChangesAsync(cancellationToken);
            achievements.AddRange(created);
            hasGrown |= created.Count > 0;
            values[ChapterProgress.Metric] = passed;
        }
        var earned = await context.EarnedAchievements
            .Where(candidate => candidate.LibraryEntryId == entry.Id)
            .Select(candidate => candidate.GameAchievementId)
            .ToHashSetAsync(cancellationToken);
        var completed = achievements
            .Where(achievement => !earned.Contains(achievement.Id) && values.GetValueOrDefault(achievement.Metric) >= achievement.Target)
            .ToList();
        context.EarnedAchievements.AddRange(completed.Select(achievement =>
            new EarnedAchievement { LibraryEntryId = entry.Id, GameAchievementId = achievement.Id, EarnedAt = earnedAt }));
        await context.SaveChangesAsync(cancellationToken);
        if (hasGrown)
        {
            await SteamRepeats.RefreshGameAsync(context, gameKeys, entry.GameKey, cancellationToken);
        }
        else if (entry.SteamAppId is { } appId)
        {
            await SteamRepeats.RefreshAsync(context, entry.GameKey, appId, cancellationToken);
        }

        var position = await AchievementPositions.ReadAsync(
            context, completed.Select(achievement => (entry.Id, achievement)), cancellationToken);
        return completed
            .Select(achievement => AchievementDto.From(achievement, achievement.Target, earnedAt, position(entry.Id, achievement)))
            .ToList();
    }

    /// <summary>
    /// Gives the steps that are new in the scales to the sets that already exist, and records them for who passed them
    /// in a stored save. It uses the numbers read from the saves, so it does not need the files. Running it twice changes
    /// nothing. It takes each lock by itself, so the caller must not have a transaction. One game or user failing is
    /// logged and does not stop the others.
    /// </summary>
    public async Task CompleteStoredSetsAsync(CancellationToken cancellationToken)
    {
        var extended = MetricLadders.All.Where(ladder => ladder.Value.Steps.Any(step => step.Difficulty > AchievementDifficulty.Epic))
            .Select(ladder => ladder.Key).ToList();
        var stored = await context.GameAchievements
            .Where(achievement => extended.Contains(achievement.Metric))
            .GroupBy(achievement => new { achievement.GameKey, achievement.Metric })
            .Select(group => new { group.Key.GameKey, group.Key.Metric, Tier = group.Max(achievement => achievement.Tier) })
            .ToListAsync(cancellationToken);
        var incomplete = stored.Where(set => set.Tier < MetricLadders.All[set.Metric].Steps.Count())
            .GroupBy(set => set.GameKey, set => set.Metric);
        foreach (var game in incomplete)
        {
            try
            {
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                await GetOrCreateAsync(game.Key, game, cancellationToken);
                await SteamRepeats.RefreshGameAsync(context, gameKeys, game.Key, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The key is a reader or a hash of a title. The next start tries this game again.
                logger.LogError(exception, "The stored achievement set of game {GameKey} could not be completed.", game.Key);
            }

            context.ChangeTracker.Clear();
        }

        var userIds = await context.SaveMetrics.Select(metric => metric.SaveFile!.LibraryEntry!.UserId).Distinct()
            .OrderBy(id => id).ToListAsync(cancellationToken);
        var knownGames = gameKeys.KnownGames.ToArray();
        var legendary = AchievementDifficulty.Legendary.ToString();
        var unique = AchievementDifficulty.Unique.ToString();
        foreach (var userId in userIds)
        {
            try
            {
                await using var transaction = await context.LockUserAsync(userId, cancellationToken);
                // The date is that of the first save that reached it, also when it was already recorded with a later one.
                // The saves that count are those of MetricsOf.
                await context.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO "EarnedAchievements" ("LibraryEntryId", "GameAchievementId", "EarnedAt")
                    SELECT entry."Id", goal."Id", MIN(save."UploadedAt")
                    FROM "LibraryEntries" entry
                    JOIN "SaveFiles" save ON save."LibraryEntryId" = entry."Id"
                    JOIN "SaveMetrics" metric ON metric."SaveFileId" = save."Id"
                    JOIN "GameAchievements" goal ON goal."GameKey" = entry."GameKey" AND goal."Metric" = metric."Key" AND goal."Target" <= metric."Value"
                    WHERE entry."UserId" = {userId} AND goal."Difficulty" IN ({legendary}, {unique})
                        AND (NOT (entry."GameKey" = ANY ({knownGames})) OR save."ReaderId" = entry."GameKey")
                    GROUP BY entry."Id", goal."Id"
                    ON CONFLICT ("LibraryEntryId", "GameAchievementId") DO UPDATE SET "EarnedAt" = EXCLUDED."EarnedAt"
                        WHERE EXCLUDED."EarnedAt" < "EarnedAchievements"."EarnedAt"
                    """,
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The stored achievements of user {UserId} could not be completed.", userId);
                context.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// The first save of a game creates its achievements, and later ones reuse them. A save with
    /// information that was never seen in this game only adds achievements, as do new steps of the scales.
    /// </summary>
    /// <param name="proven">What the save shows. A mark only gets the goals that someone already reached.</param>
    private async Task<(List<GameAchievement> All, bool HasGrown)> GetOrCreateAsync(
        string key, IEnumerable<string> metrics, CancellationToken cancellationToken, IReadOnlyDictionary<string, long>? proven = null)
    {
        await LockSetAsync(key, cancellationToken);
        var achievements = await context.GameAchievements.Where(achievement => achievement.GameKey == key).ToListAsync(cancellationToken);
        var missing = metrics.Except(achievements.Select(achievement => achievement.Metric)).ToList();
        var created = AchievementGenerator.Generate(key, missing, Random.Shared)
            .Concat(AchievementGenerator.Extend(key, achievements.Where(achievement => metrics.Contains(achievement.Metric)), Random.Shared))
            // The game may have fewer things than the scale, so none is asked for before it is proven.
            .Where(achievement => !StoryVocabulary.IsMark(achievement.Metric) || achievement.Target <= proven?.GetValueOrDefault(achievement.Metric))
            .ToList();
        context.GameAchievements.AddRange(created);
        await context.SaveChangesAsync(cancellationToken);
        return ([.. achievements, .. created], created.Count > 0);
    }

    private string KeyOf(LibraryEntry entry, SaveReading reading) =>
        entry.GameKey ?? (reading.GameTitle is null ? gameKeys.FromTitle(entry.Title) : reading.ReaderId);

    /// <summary>Until the end of the transaction, so that two first saves cannot create two sets.</summary>
    private Task LockSetAsync(string key, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);

    private IQueryable<SaveMetric> MetricsOf(int gameId, string key)
    {
        var metrics = context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == gameId);
        return gameKeys.IsKnownGame(key) ? metrics.Where(metric => metric.SaveFile!.ReaderId == key) : metrics;
    }
}
