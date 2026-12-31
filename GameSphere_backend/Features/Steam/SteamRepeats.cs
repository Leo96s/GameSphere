using System.Globalization;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Steam;

/// <summary>
/// Finds the generated achievements that a Steam list already asks for. Only with certainty: the visible English
/// description is an action, one number and the thing, with nothing else that could be another condition. A name is
/// never enough, and "all" never is, because the largest generated goal may not be all that the game has.
/// </summary>
public static class SteamRepeats
{
    private static readonly Dictionary<string, string> Verbs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["win"] = "won", ["kill"] = "killed", ["defeat"] = "defeated", ["open"] = "opened", ["collect"] = "collected",
        ["find"] = "found", ["craft"] = "crafted", ["complete"] = "completed", ["solve"] = "solved", ["play"] = "played",
        ["catch"] = "caught", ["sell"] = "sold", ["buy"] = "bought", ["tame"] = "tamed", ["build"] = "built",
        ["plant"] = "planted", ["harvest"] = "harvested", ["cook"] = "cooked", ["mine"] = "mined", ["finish"] = "finished",
        ["unlock"] = "unlocked", ["discover"] = "discovered", ["visit"] = "visited",
    };

    /// <summary>"Jump 100 times" has no thing.</summary>
    private static readonly Dictionary<string, string> Alone = new(StringComparer.OrdinalIgnoreCase) { ["jump"] = "jumps", ["die"] = "deaths" };

    /// <summary>Runs inside a transaction of the caller, and holds the set of the game until it ends.</summary>
    public static async Task RefreshAsync(AppDbContext context, string gameKey, int appId, CancellationToken cancellationToken)
    {
        var texts = await context.SteamAchievements
            .Where(achievement => achievement.AppId == appId && !achievement.IsHidden && achievement.DescriptionEn != null)
            .Select(achievement => achievement.DescriptionEn!).ToListAsync(cancellationToken);
        if (texts.Count == 0)
        {
            return;
        }

        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({gameKey}, 0))", cancellationToken);
        var goals = await context.GameAchievements.AsNoTracking()
            .Where(goal => goal.GameKey == gameKey && goal.Metric != HourLadder.Metric && goal.Metric != SteamAchievementSets.Metric
                && !goal.Metric.StartsWith(RocketLeague.RocketLeagueLadder.Prefix))
            .ToListAsync(cancellationToken);
        var asked = texts.Select(Ask).OfType<(string Key, long Number)>().ToList();
        var ids = goals.Select(goal => goal.Id).ToList();
        await context.SteamRepeats.Where(repeat => repeat.AppId == appId && ids.Contains(repeat.GameAchievementId))
            .ExecuteDeleteAsync(cancellationToken);
        context.SteamRepeats.AddRange(goals
            .Where(goal => asked.Any(ask => IsSame(ask.Key, goal.Metric) && goal.Target == ask.Number))
            .Select(goal => new SteamRepeat { AppId = appId, GameAchievementId = goal.Id }));
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Every Steam game of the entries of this game. The locks of several games are always taken in the same order.
    /// </summary>
    public static async Task RefreshGameAsync(AppDbContext context, GameKeys gameKeys, string gameKey, CancellationToken cancellationToken)
    {
        var entries = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.SteamAppId != null && (entry.GameKey == gameKey || entry.GameKey == null))
            .Select(entry => new { entry.GameKey, entry.Title, AppId = entry.SteamAppId!.Value })
            .ToListAsync(cancellationToken);
        foreach (var appId in entries.Where(entry => (entry.GameKey ?? gameKeys.FromTitle(entry.Title)) == gameKey)
            .Select(entry => entry.AppId).Distinct().Order())
        {
            await RefreshAsync(context, gameKey, appId, cancellationToken);
        }
    }

    /// <summary>For entries that just got their Steam number, in the transaction that gave it.</summary>
    public static async Task RefreshEntriesAsync(
        AppDbContext context, GameKeys gameKeys, IEnumerable<LibraryEntry> entries, CancellationToken cancellationToken)
    {
        foreach (var (gameKey, appId) in entries.Where(entry => entry.SteamAppId != null)
            .Select(entry => (Key: entry.GameKey ?? gameKeys.FromTitle(entry.Title), AppId: entry.SteamAppId!.Value))
            .Distinct().OrderBy(pair => pair.Key, StringComparer.Ordinal).ThenBy(pair => pair.AppId))
        {
            await RefreshAsync(context, gameKey, appId, cancellationToken);
        }
    }

    private static bool IsSame(string asked, string metric) =>
        asked == metric || (asked == CounterVocabulary.ChaptersKey && metric == ChapterProgress.Metric);

    /// <returns>The measure that a sentence asks for, with its number or null for all of them, or null.</returns>
    private static (string Key, long Number)? Ask(string sentence)
    {
        var words = sentence.Trim().TrimEnd('.', '!').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is < 3 or > 4)
        {
            return null;
        }

        if (!long.TryParse(words[1], NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        var things = words[2..];
        if (things is ["times"])
        {
            return Alone.TryGetValue(words[0], out var alone)
                && CounterVocabulary.Measure(new NamedNumber(null, alone, 0)) is { } counted
                    ? (counted.Key, number)
                    : null;
        }

        if (!Verbs.TryGetValue(words[0], out var past))
        {
            return null;
        }

        var key = (things is [var group] ? StoryVocabulary.KeyOf(group.ToLowerInvariant(), past) : null)
            ?? CounterVocabulary.Measure(new NamedNumber(null, $"total_{string.Join('_', things)}_{past}", 0))?.Key
            ?? CounterVocabulary.Collection($"{string.Join('_', things)}_{past}")?.Key;
        return key is null ? null : (key, number);
    }
}
