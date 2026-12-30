using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Saves;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Learns the order of the chapters of a game by playing: only a newer save of the same file proves that a chapter was
/// passed. An order applies to the person who showed it, and to others once two people showed it.
/// </summary>
public static class ChapterProgress
{
    public const string Metric = "chapters-passed";
    private const int MaxAchievements = 40;
    private const int PeopleToConfirm = 2;

    private const int MaxPerEntry = 200;

    /// <summary>Runs inside the transaction of the save, with the set of the game locked.</summary>
    /// <param name="totals">What only goes up in one playthrough.</param>
    /// <returns>How many chapters the entry has passed.</returns>
    public static async Task<int> RecordAsync(
        AppDbContext context, LibraryEntry entry, string impression, IReadOnlyDictionary<string, long> totals, SaveFile save,
        CancellationToken cancellationToken)
    {
        var key = entry.GameKey!;
        // With the game, so that the same name in two games is not the same value.
        var chapter = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{impression}")));
        var own = await context.ChapterSightings.Where(sighting => sighting.LibraryEntryId == entry.Id)
            .OrderBy(sighting => sighting.Turn).ToListAsync(cancellationToken);
        var learned = await LearnedAsync(context, entry, cancellationToken);
        var current = own.LastOrDefault(sighting => sighting.FileName == save.FileName);
        var seen = own.SingleOrDefault(sighting => sighting.FileName == save.FileName && sighting.Chapter == chapter);
        var date = save.FileModifiedAt;
        // An older save, or one without a date after the first, says nothing about what came after what.
        var isNewer = date is not null && (current?.SavedAt is null || date > current.SavedAt);
        // A total that went down or left is a new playthrough, whose chapter is only where it starts.
        var isRestart = isNewer && current is not null
            && JsonSerializer.Deserialize<Dictionary<string, long>>(current.Totals)!
                .Any(total => !totals.TryGetValue(total.Key, out var value) || value < total.Value);
        var values = JsonSerializer.Serialize(totals);
        if (current is null || isNewer)
        {
            if (seen is not null)
            {
                if (seen == current || isRestart)
                {
                    (seen.SavedAt, seen.Totals) = (date ?? seen.SavedAt, values);
                    seen.Turn = current!.Turn + (seen == current ? 0 : 1);
                }
            }
            else if (own.Count < MaxPerEntry)
            {
                // Not an advance either when the known order says that this one comes before.
                var isAdvance = !isRestart && current?.SavedAt is not null
                    && !Reach(chapter, learned.ToLookup(link => link.Before, link => link.After)).Contains(current.Chapter);
                var added = new ChapterSighting
                {
                    LibraryEntryId = entry.Id,
                    FileName = save.FileName,
                    Chapter = chapter,
                    Previous = isAdvance ? current!.Chapter : null,
                    SavedAt = date,
                    Totals = values,
                    Turn = (current?.Turn ?? 0) + 1,
                };
                context.ChapterSightings.Add(added);
                own.Add(added);
                if (added.Previous is not null)
                {
                    learned.Add((added.Previous, chapter));
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        return Passed(own, learned);
    }

    /// <summary>The links that apply to this person, added up in the database.</summary>
    private static async Task<List<(string Before, string After)>> LearnedAsync(
        AppDbContext context, LibraryEntry entry, CancellationToken cancellationToken)
    {
        var userId = entry.UserId;
        var links = await context.ChapterSightings
            .Where(sighting => sighting.LibraryEntry!.GameKey == entry.GameKey && sighting.Previous != null)
            .Select(sighting => new { Before = sighting.Previous!, After = sighting.Chapter, sighting.LibraryEntry!.UserId })
            .GroupBy(link => new { link.Before, link.After })
            // Two people or more, or this one.
            .Where(link => link.Min(by => by.UserId) != link.Max(by => by.UserId) || link.Min(by => by.UserId) == userId)
            .Select(link => link.Key)
            .ToListAsync(cancellationToken);
        return links.Select(link => (link.Before, link.After)).ToList();
    }

    private static int Passed(List<ChapterSighting> own, List<(string Before, string After)> learned)
    {
        var after = learned.ToLookup(link => link.Before, link => link.After);
        // A link that closes a circle contradicts another, so neither says which came first.
        var before = learned.Where(link => !Reach(link.After, after).Contains(link.Before))
            .ToLookup(link => link.After, link => link.Before);
        var passed = own.Select(sighting => sighting.Previous).OfType<string>().ToHashSet();
        foreach (var sighting in own)
        {
            passed.UnionWith(Reach(sighting.Chapter, before).Where(chapter => chapter != sighting.Chapter));
        }

        return passed.Count;
    }

    private static HashSet<string> Reach(string start, ILookup<string, string> links)
    {
        var found = new HashSet<string> { start };
        var next = new Stack<string>([start]);
        while (next.TryPop(out var from))
        {
            foreach (var to in links[from])
            {
                if (found.Add(to))
                {
                    next.Push(to);
                }
            }
        }

        return found;
    }

    /// <summary>One achievement for each number of chapters up to the most that someone proved. The set never shrinks.</summary>
    public static IEnumerable<GameAchievement> Grow(string key, IEnumerable<GameAchievement> stored, int passed)
    {
        var last = stored.Where(achievement => achievement.Metric == Metric).Select(achievement => achievement.Tier).DefaultIfEmpty().Max();
        for (var number = last + 1; number <= Math.Min(passed, MaxAchievements); number++)
        {
            yield return new GameAchievement
            {
                GameKey = key,
                Metric = Metric,
                Tier = number,
                Target = number,
                Difficulty = number switch
                {
                    <= 3 => AchievementDifficulty.Easy,
                    <= 7 => AchievementDifficulty.Medium,
                    <= 12 => AchievementDifficulty.Hard,
                    _ => AchievementDifficulty.Epic,
                },
            };
        }
    }
}
