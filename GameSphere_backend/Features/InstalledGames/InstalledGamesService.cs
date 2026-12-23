using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.InstalledGames;

/// <summary>Adds the games installed in a PC to the library, without repeating any.</summary>
public sealed class InstalledGamesService(
    AppDbContext context, CatalogService catalog, HourAchievements hourAchievements, SteamAchievementsSignal achievements, TimeProvider clock)
{
    private const int MaxCandidates = 5;

    /// <summary>Says which games are there and which ones the catalogue knows. Nothing is stored.</summary>
    public async Task<ServiceResponse<IReadOnlyList<InstalledMatchDto>>> MatchAsync(
        int userId, IReadOnlyList<InstalledGame> games, CancellationToken cancellationToken)
    {
        var bySteam = await catalog.FindBySteamAsync(
            games.Select(game => game.SteamAppId).OfType<int>().Distinct().ToList(), cancellationToken);
        if (!bySteam.Success)
        {
            return FeatureResponse.Fail<IReadOnlyList<InstalledMatchDto>>(bySteam.Type!, bySteam.Message!);
        }

        var owned = new OwnedGames(await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId).ToListAsync(cancellationToken));
        var answer = new List<InstalledMatchDto>(games.Count);
        foreach (var game in games)
        {
            var title = game.Title!.Trim();
            var match = game.SteamAppId is { } appId && bySteam.Data!.TryGetValue(appId, out var details) ? CatalogGameDto.From(details) : null;
            IReadOnlyList<CatalogGameDto> candidates = [];
            var isInDoubt = false;
            // A title without letters or numbers says nothing to the catalogue.
            if (match is null && catalog.IsEnabled && title.Any(char.IsLetterOrDigit))
            {
                var found = await catalog.SearchAsync(string.Concat(title.Where(character => character is not ('™' or '®' or '©'))), cancellationToken);
                if (!found.Success)
                {
                    return FeatureResponse.Fail<IReadOnlyList<InstalledMatchDto>>(found.Type!, found.Message!);
                }

                var name = SteamService.Simplify(title);
                var equal = found.Data!.Where(candidate => SteamService.Simplify(candidate.Title) == name).ToList();
                if (equal.Count == 1 && owned.Find(game.SteamAppId, equal[0].Id, title, null) is null && owned.HasTitle(title))
                {
                    // Another game with this name is there, and the name alone does not say which of them is installed.
                    candidates = equal;
                    isInDoubt = true;
                }
                else if (equal.Count == 1)
                {
                    match = equal[0];
                }
                else
                {
                    candidates = found.Data!.OrderByDescending(equal.Contains).Take(MaxCandidates).ToList();
                    isInDoubt = equal.Count > 1;
                }
            }

            var mine = owned.Find(game.SteamAppId, match?.Id, title, match?.Title);
            var isOnlyTheName = mine?.CatalogGameId is not null
                && (game.SteamAppId is null || mine.SteamAppId != game.SteamAppId);
            answer.Add(new InstalledMatchDto(
                isInDoubt && isOnlyTheName ? null : mine?.Id,
                match is null ? null : ToMatch(match),
                candidates.Select(ToMatch).ToList()));
        }

        return FeatureResponse.Ok<IReadOnlyList<InstalledMatchDto>>(answer);
    }

    public async Task<ServiceResponse<IReadOnlyList<InstalledImportDto>>> ImportAsync(
        int userId, IReadOnlyList<ImportedGame> games, CancellationToken cancellationToken)
    {
        // Before the lock, so that no call to IGDB runs while the user is locked.
        var known = await catalog.AddInstalledAsync(
            games.Select(game => game.CatalogId).OfType<int>().Distinct().ToList(),
            games.Where(game => game.CatalogId is null).Select(game => game.SteamAppId).OfType<int>().Distinct().ToList(),
            cancellationToken);
        if (!known.Success)
        {
            return FeatureResponse.Fail<IReadOnlyList<InstalledImportDto>>(known.Type!, known.Message!);
        }

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var isLinked = await context.SteamAccounts.AnyAsync(account => account.UserId == userId, cancellationToken);
        var owned = new OwnedGames(await context.LibraryEntries.Include(entry => entry.PlayTimes)
            .Where(entry => entry.UserId == userId).ToListAsync(cancellationToken));
        var now = clock.GetUtcNow().UtcDateTime;
        var imported = new List<(LibraryEntry Entry, bool IsNew)>(games.Count);
        foreach (var game in games)
        {
            var title = game.Title!.Trim();
            var details = game.CatalogId is { } catalogId ? known.Data!.ById.GetValueOrDefault(catalogId)
                : game.SteamAppId is { } appId ? known.Data!.BySteamId.GetValueOrDefault(appId)
                : null;
            // A number that the catalogue does not know says nothing against the title.
            var entry = owned.Find(game.SteamAppId, game.CatalogId ?? details?.Id, title, details?.Title)
                ?? (details is null ? owned.Find(null, null, title, null) : null);
            var isNew = entry is null;
            if (entry is null)
            {
                entry = LibraryEntry.FromCatalog(
                    userId, owned.FreeTitle(details?.Title ?? title, details?.ReleaseDate?.Year), details, game.SteamAppId, now);
                entry.SteamAchievementsDueAt = isLinked && game.SteamAppId is not null ? now : null;
                context.LibraryEntries.Add(entry);
                owned.Add(entry);
            }

            // Hours that already count stay as they are.
            if (game.Minutes is > 0 && entry.PlayTimes.Count == 0)
            {
                entry.AnchorAppTime(game.Minutes.Value, now, now).FollowsSteam =
                    game.SteamAppId is not null || entry.SteamAppId is not null;
                entry.SelectedPlayTimeSource = PlayTimeSource.Pc;
                entry.UpdatedAt = now;
            }

            imported.Add((entry, isNew));
        }

        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncUserAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (imported.Any(item => item.IsNew && item.Entry.SteamAchievementsDueAt is not null))
        {
            achievements.Raise();
        }

        return FeatureResponse.Ok<IReadOnlyList<InstalledImportDto>>(
            imported.Select(item => new InstalledImportDto(item.Entry.Id, item.IsNew)).ToList());
    }

    private static CatalogMatchDto ToMatch(CatalogGameDto game) => new(game.Id, game.Title, game.CoverUrl, game.ReleaseDate?.Year);
}
