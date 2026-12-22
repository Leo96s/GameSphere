using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Medals;

/// <summary>A game of the library for the medals. Copies of the same game are already one.</summary>
/// <param name="FullCard">The game has achievements and all of them are done.</param>
public sealed record MedalGame(
    long Minutes, bool Finished, IReadOnlySet<string> Genres, DateOnly? Released, bool IsEndless,
    int? StoryMinutes, int? CompleteMinutes, bool HasReadSave, bool FullCard, CatalogTraits? Traits = null);

/// <summary>Everything the medals of one user are worked out from.</summary>
public sealed record LibraryFacts(
    IReadOnlyList<MedalGame> Games, IReadOnlyDictionary<AchievementDifficulty, int> Completed, int Level);

/// <summary>Reads the library once, with a number of queries that does not grow with the number of games.</summary>
public sealed class MedalFacts(AppDbContext context, AchievementService achievements, CardProgress cardProgress, HourAchievements hourAchievements, TimeProvider clock)
{
    public async Task<LibraryFacts> ReadAsync(int userId, CancellationToken cancellationToken)
    {
        var entries = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .Select(entry => new
            {
                entry.Id,
                entry.Title,
                entry.GameKey,
                entry.CatalogGameId,
                entry.SteamAppId,
                entry.Genres,
                entry.ReleaseDate,
                entry.Status,
                Minutes = entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Sum(record => (long)record.Minutes),
                IsEndless = entry.CatalogGame != null && entry.CatalogGame.IsEndless,
                StoryMinutes = entry.CatalogGame == null ? null : entry.CatalogGame.StoryMinutes,
                CompleteMinutes = entry.CatalogGame == null ? null : entry.CatalogGame.CompleteMinutes,
                Traits = entry.CatalogGame == null ? null : entry.CatalogGame.Traits,
                // A save without a reader was stored but never understood.
                HasReadSave = context.SaveFiles.Any(save => save.LibraryEntryId == entry.Id && save.ReaderId != null),
            })
            .ToListAsync(cancellationToken);
        var cards = await cardProgress.ReadAsync(
            entries.Select(entry => new CardGame(entry.Id, entry.GameKey, entry.Title, entry.CatalogGameId, entry.SteamAppId)).ToList(), cancellationToken);
        var completed = await achievements.CountByDifficultyAsync(userId, cancellationToken);
        var progress = await achievements.GetProgressAsync(userId, completed, cancellationToken);

        // A title written by hand is the catalogue game of that title, when only one has it.
        var catalogIds = entries
            .Where(entry => entry.CatalogGameId is not null)
            .GroupBy(entry => GameKeys.Simplify(entry.Title))
            .Where(titled => titled.Select(entry => entry.CatalogGameId).Distinct().Count() == 1)
            .ToDictionary(titled => titled.Key, titled => titled.First().CatalogGameId);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        // The same game twice counts once, so that adding it again earns nothing.
        var games = entries
            .GroupBy(entry => hourAchievements.KeyOf(
                entry.CatalogGameId ?? catalogIds.GetValueOrDefault(GameKeys.Simplify(entry.Title)), entry.Title))
            .Select(copies => new MedalGame(
                copies.Max(entry => entry.Minutes),
                copies.Any(entry => entry.Status == GameStatus.Finished),
                copies.SelectMany(entry => entry.Genres).ToHashSet(StringComparer.Ordinal),
                // Each person can edit the date, and one game can only have one. A date still to come is not known.
                copies.Min(entry => entry.ReleaseDate <= today ? entry.ReleaseDate : null),
                copies.Any(entry => entry.IsEndless),
                copies.Max(entry => entry.StoryMinutes),
                copies.Max(entry => entry.CompleteMinutes),
                copies.Any(entry => entry.HasReadSave),
                copies.Any(entry => cards[entry.Id] is { Total: > 0 } card && card.Completed >= card.Total),
                copies.Select(entry => entry.Traits).FirstOrDefault(traits => traits is not null)))
            .ToList();
        return new LibraryFacts(games, completed, progress.Level);
    }
}
