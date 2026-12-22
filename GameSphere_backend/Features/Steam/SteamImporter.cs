using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Steam;

/// <summary>Adds several Steam games to the library at once, with their details, cover and hours.</summary>
public sealed class SteamImporter(AppDbContext context, SteamService steam, CatalogService catalog, HourAchievements hourAchievements, SteamAchievementsSignal achievements,
    TimeProvider clock)
{
    private static readonly CardColor[] Colors = Enum.GetValues<CardColor>();

    public Task<ServiceResponse<SteamImportDto>> ImportAsync(int userId, IReadOnlyCollection<int> appIds, CancellationToken cancellationToken) =>
        steam.WithGamesAsync(userId, async (steamId, games) =>
        {
            // Only games that the account has, whatever was asked for.
            var chosen = games.Where(game => appIds.Contains(game.AppId)).ToList();
            if (chosen.Count == 0)
            {
                return FeatureResponse.Fail<SteamImportDto>("BadRequest", "steam_game_not_found");
            }

            var details = await catalog.AddFromSteamAsync(chosen.Select(game => game.AppId).ToList(), cancellationToken);
            return details.Success
                ? await AddAsync(userId, steamId, chosen, details.Data!, cancellationToken)
                : FeatureResponse.Fail<SteamImportDto>(details.Type!, details.Message!);
        }, cancellationToken);

    private async Task<ServiceResponse<SteamImportDto>> AddAsync(
        int userId, string steamId, List<SteamGame> games, IReadOnlyDictionary<int, CatalogGameDetails> details, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (!await steam.IsLinkedToAsync(userId, steamId, cancellationToken))
        {
            // Unlinked or linked to another account while Steam was answering.
            return FeatureResponse.Fail<SteamImportDto>("Conflict", "steam_not_linked");
        }

        var existing = await context.LibraryEntries.Where(entry => entry.UserId == userId)
            .Select(entry => new { entry.SteamAppId, entry.Title }).ToListAsync(cancellationToken);
        var ids = existing.Select(entry => entry.SteamAppId).ToHashSet();
        var titles = existing.Select(entry => SteamService.Simplify(entry.Title)).ToHashSet();
        var now = clock.GetUtcNow().UtcDateTime;
        var added = 0;
        foreach (var game in games)
        {
            var known = details.GetValueOrDefault(game.AppId);
            if (ids.Contains(game.AppId) || ChooseTitle(game, known, titles) is not { } title)
            {
                continue;
            }

            var entry = new LibraryEntry
            {
                UserId = userId,
                Title = title,
                Description = known?.Description ?? string.Empty,
                Genres = known?.Genres.ToList() ?? [],
                ReleaseDate = known?.ReleaseDate,
                CardColor = Colors[game.AppId % Colors.Length],
                CatalogGameId = known?.Id,
                SteamAppId = game.AppId,
                SteamAchievementsDueAt = now,
                SelectedPlayTimeSource = PlayTimeSource.Steam,
                CreatedAt = now,
                UpdatedAt = now,
            };
            entry.SetPlayTime(PlayTimeSource.Steam, game.Minutes, now);
            context.LibraryEntries.Add(entry);
            titles.Add(SteamService.Simplify(title));
            added++;
        }

        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncUserAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (added > 0)
        {
            achievements.Raise();
        }

        return FeatureResponse.Ok(new SteamImportDto(added, games.Count - added));
    }

    /// <summary>The catalogue title or, for another edition of a game that is there, the Steam name. Null when both are taken.</summary>
    private static string? ChooseTitle(SteamGame game, CatalogGameDetails? known, HashSet<string> taken)
    {
        // The game itself is already there when the Steam name matches.
        var name = game.Name.Trim();
        name = name.Length > LibraryEntry.MaxTitleLength ? name[..LibraryEntry.MaxTitleLength] : name;
        return taken.Contains(SteamService.Simplify(name)) ? null
            : known is not null && !taken.Contains(SteamService.Simplify(known.Title)) ? known.Title
            : name;
    }
}
