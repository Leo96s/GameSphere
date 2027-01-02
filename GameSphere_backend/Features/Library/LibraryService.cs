using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Npgsql;

using GameSphere_backend.Features.RocketLeague;
namespace GameSphere_backend.Features.Library;

/// <summary>Creates, lists and changes the games of one user.</summary>
public sealed class LibraryService(AppDbContext context, CatalogService catalog, HourAchievements hourAchievements, CardProgress cardProgress,
    RocketLeagueAchievements rocketLeague, TimeProvider clock)
{
    public async Task<PagedResponse<LibraryEntryDto>> ListAsync(int userId, LibraryQuery query, CancellationToken cancellationToken)
    {
        var entries = Filter(context.LibraryEntries.AsNoTracking().Where(entry => entry.UserId == userId), query);
        var total = await entries.CountAsync(cancellationToken);
        var page = await Sort(entries, query.Sort)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Include(entry => entry.PlayTimes)
            .Include(entry => entry.CatalogGame)
            .ToListAsync(cancellationToken);

        return new PagedResponse<LibraryEntryDto>(await WithProgressAsync(page, cancellationToken), total, query.Page, query.PageSize);
    }

    public async Task<ServiceResponse<LibraryEntryDto>> GetAsync(int userId, int id, CancellationToken cancellationToken)
    {
        var entry = await FindOwnedAsync(userId, id, cancellationToken);
        if (entry is null)
        {
            return NotFound();
        }

        var dto = (await WithProgressAsync([entry], cancellationToken))[0];
        return FeatureResponse.Ok(entry.CatalogGameId != RocketLeagueLadder.CatalogGameId
            ? dto
            : dto with { RocketLeague = (await rocketLeague.ReadAsync(id, cancellationToken)).View });
    }

    public async Task<ServiceResponse<LibraryEntryDto>> CreateAsync(int userId, LibraryEntryRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var entry = new LibraryEntry { UserId = userId, Title = string.Empty, CreatedAt = now };
        Apply(entry, request, now);
        if (await LinkAsync(entry, request.CatalogId, cancellationToken) is { } failure)
        {
            return failure;
        }

        context.LibraryEntries.Add(entry);
        return await SaveAsync(entry, cancellationToken);
    }

    // Each change writes only its own columns, in one command, so simultaneous changes keep each other. A change
    // with its own date is refused by that same command when the field already has a newer one.
    public Task<ServiceResponse<LibraryEntryDto>> SetStatusAsync(
        int userId, int id, GameStatus status, DateTime? changedAt, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var at = MadeAt(changedAt, now);
        return ChangeAsync(userId, id, entries => entries
            .Where(entry => changedAt == null || entry.StatusChangedAt == null || entry.StatusChangedAt <= at)
            .ExecuteUpdateAsync(set => set
                .SetProperty(entry => entry.Status, status)
                .SetProperty(entry => entry.StatusChangedAt, at)
                .SetProperty(entry => entry.UpdatedAt, now), cancellationToken),
            entry => entry.Status == status, cancellationToken);
    }

    public Task<ServiceResponse<LibraryEntryDto>> SetColorAsync(
        int userId, int id, CardColor color, DateTime? changedAt, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var at = MadeAt(changedAt, now);
        return ChangeAsync(userId, id, entries => entries
            .Where(entry => changedAt == null || entry.ColorChangedAt == null || entry.ColorChangedAt <= at)
            .ExecuteUpdateAsync(set => set
                .SetProperty(entry => entry.CardColor, color)
                .SetProperty(entry => entry.ColorChangedAt, at)
                .SetProperty(entry => entry.UpdatedAt, now), cancellationToken),
            entry => entry.CardColor == color, cancellationToken);
    }

    public Task<ServiceResponse<LibraryEntryDto>> SetReviewAsync(
        int userId, int id, int score, string? text, DateTime? changedAt, CancellationToken cancellationToken) =>
        WriteReviewAsync(userId, id, score, text?.Trim() ?? string.Empty, changedAt, cancellationToken);

    public Task<ServiceResponse<LibraryEntryDto>> DeleteReviewAsync(
        int userId, int id, DateTime? changedAt, CancellationToken cancellationToken) =>
        WriteReviewAsync(userId, id, null, null, changedAt, cancellationToken);

    private Task<ServiceResponse<LibraryEntryDto>> WriteReviewAsync(
        int userId, int id, int? score, string? text, DateTime? changedAt, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var at = MadeAt(changedAt, now);
        DateTime? reviewedAt = score is null ? null : at;
        return ChangeAsync(userId, id, entries => entries
            .Where(entry => changedAt == null || entry.ReviewChangedAt == null || entry.ReviewChangedAt <= at)
            .ExecuteUpdateAsync(set => set
                .SetProperty(entry => entry.ReviewScore, score)
                .SetProperty(entry => entry.ReviewText, text)
                .SetProperty(entry => entry.ReviewedAt, reviewedAt)
                .SetProperty(entry => entry.ReviewChangedAt, at)
                .SetProperty(entry => entry.UpdatedAt, now), cancellationToken),
            entry => entry.ReviewScore == score && entry.ReviewText == text, cancellationToken);
    }

    /// <param name="isAlreadyThere">An outdated change that asks for what is there is not a conflict.</param>
    private async Task<ServiceResponse<LibraryEntryDto>> ChangeAsync(
        int userId, int id, Func<IQueryable<LibraryEntry>, Task<int>> change, Func<LibraryEntry, bool> isAlreadyThere,
        CancellationToken cancellationToken)
    {
        var changed = await change(context.LibraryEntries.Where(entry => entry.Id == id && entry.UserId == userId));
        var entry = await FindOwnedAsync(userId, id, cancellationToken);
        if (entry is null)
        {
            return NotFound();
        }

        return changed > 0 || isAlreadyThere(entry) ? FeatureResponse.Ok(LibraryEntryDto.From(entry)) : Outdated();
    }

    /// <summary>When a change was made: now, unless it says an earlier moment. A later one is a wrong clock.</summary>
    internal static DateTime MadeAt(DateTime? changedAt, DateTime now) => changedAt < now ? changedAt.Value : now;

    internal static ServiceResponse<LibraryEntryDto> Outdated() =>
        FeatureResponse.Fail<LibraryEntryDto>("Conflict", "change_outdated");

    /// <summary>Loads a game only if it belongs to the user, so another user's game looks missing.</summary>
    internal Task<LibraryEntry?> FindOwnedAsync(int userId, int id, CancellationToken cancellationToken) =>
        context.LibraryEntries
            .Include(entry => entry.PlayTimes)
            .Include(entry => entry.CatalogGame)
            .SingleOrDefaultAsync(entry => entry.Id == id && entry.UserId == userId, cancellationToken);

    internal static ServiceResponse<LibraryEntryDto> NotFound() =>
        FeatureResponse.Fail<LibraryEntryDto>("NotFound", "game_not_found");

    /// <summary>Reads the progress of all the given games with six queries, however many games there are.</summary>
    private async Task<List<LibraryEntryDto>> WithProgressAsync(List<LibraryEntry> entries, CancellationToken cancellationToken)
    {
        var ids = entries.Select(entry => entry.Id).ToList();
        var cards = await cardProgress.ReadAsync(
            entries.Select(entry => new CardGame(entry.Id, entry.GameKey, entry.Title, entry.CatalogGameId)).ToList(), cancellationToken);
        var lastSaves = await context.SaveFiles
            .Where(save => ids.Contains(save.LibraryEntryId))
            .GroupBy(save => save.LibraryEntryId)
            .Select(group => new { group.Key, At = group.Max(save => save.UploadedAt) })
            .ToDictionaryAsync(group => group.Key, group => group.At, cancellationToken);

        return entries.Select(entry => LibraryEntryDto.From(entry) with
        {
            Progress = new GameProgressDto(
                cards[entry.Id].Completed,
                cards[entry.Id].Total,
                lastSaves.TryGetValue(entry.Id, out var at) ? at : null),
        }).ToList();
    }

    private static IQueryable<LibraryEntry> Filter(IQueryable<LibraryEntry> entries, LibraryQuery query)
    {
        if (query.Status is { } status)
        {
            entries = entries.Where(entry => entry.Status == status);
        }

        if (query.Genre is { } genre)
        {
            entries = entries.Where(entry => entry.Genres.Contains(genre));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
            entries = entries.Where(entry => EF.Functions.ILike(entry.Title, $"%{search}%", @"\"));
        }

        return entries;
    }

    private static IQueryable<LibraryEntry> Sort(IQueryable<LibraryEntry> entries, LibrarySort sort) => sort switch
    {
        LibrarySort.Title => entries.OrderBy(entry => entry.Title).ThenBy(entry => entry.Id),
        LibrarySort.Hours => entries
            .OrderByDescending(entry => entry.PlayTimes
                .Where(record => record.Source == entry.SelectedPlayTimeSource)
                .Sum(record => record.Minutes))
            .ThenBy(entry => entry.Id),
        _ => entries.OrderByDescending(entry => entry.UpdatedAt).ThenByDescending(entry => entry.Id),
    };

    private static void Apply(LibraryEntry entry, LibraryEntryRequest request, DateTime now)
    {
        entry.Title = request.Title!.Trim();
        entry.Description = request.Description?.Trim() ?? string.Empty;
        entry.Genres = request.Genres!;
        entry.ReleaseDate = request.ReleaseDate;
        entry.CardColor = request.CardColor;
        entry.Status = request.Status;
        entry.UpdatedAt = now;
    }

    /// <returns>The failure, or null when the entry can be saved.</returns>
    private async Task<ServiceResponse<LibraryEntryDto>?> LinkAsync(LibraryEntry entry, int? catalogId, CancellationToken cancellationToken)
    {
        if (catalogId is not { } id)
        {
            entry.CatalogGame = null;
            entry.CatalogGameId = null;
            return null;
        }

        var game = await catalog.GetOrAddAsync(id, cancellationToken);
        if (!game.Success)
        {
            return FeatureResponse.Fail<LibraryEntryDto>(game.Type!, game.Message!);
        }

        entry.CatalogGame = game.Data;
        entry.CatalogGameId = id;
        return null;
    }

    private async Task<ServiceResponse<LibraryEntryDto>> SaveAsync(LibraryEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            // After the link, so that no call to IGDB runs while the user is locked.
            await using var transaction = await context.LockUserAsync(entry.UserId, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
            await hourAchievements.SyncAsync(entry.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return FeatureResponse.Ok(LibraryEntryDto.From(entry));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return FeatureResponse.Fail<LibraryEntryDto>("Conflict", "title_taken");
        }
    }
}
