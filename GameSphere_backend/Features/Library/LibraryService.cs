using GameSphere_backend.Data;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GameSphere_backend.Features.Library;

/// <summary>Creates, lists and edits the games of one user.</summary>
public sealed class LibraryService(AppDbContext context, CatalogService catalog, TimeProvider clock)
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

        return new PagedResponse<LibraryEntryDto>(page.Select(LibraryEntryDto.From).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<ServiceResponse<LibraryEntryDto>> GetAsync(int userId, int id, CancellationToken cancellationToken)
    {
        var entry = await FindOwnedAsync(userId, id, cancellationToken);
        return entry is null ? NotFound() : FeatureResponse.Ok(LibraryEntryDto.From(entry));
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

    public async Task<ServiceResponse<LibraryEntryDto>> UpdateAsync(int userId, int id, LibraryEntryRequest request, CancellationToken cancellationToken)
    {
        var entry = await FindOwnedAsync(userId, id, cancellationToken);
        if (entry is null)
        {
            return NotFound();
        }

        Apply(entry, request, clock.GetUtcNow().UtcDateTime);
        return await LinkAsync(entry, request.CatalogId, cancellationToken) ?? await SaveAsync(entry, cancellationToken);
    }

    /// <summary>Loads a game only if it belongs to the user, so another user's game looks missing.</summary>
    internal Task<LibraryEntry?> FindOwnedAsync(int userId, int id, CancellationToken cancellationToken) =>
        context.LibraryEntries
            .Include(entry => entry.PlayTimes)
            .Include(entry => entry.CatalogGame)
            .SingleOrDefaultAsync(entry => entry.Id == id && entry.UserId == userId, cancellationToken);

    internal static ServiceResponse<LibraryEntryDto> NotFound() =>
        FeatureResponse.Fail<LibraryEntryDto>("NotFound", "game_not_found");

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
            await context.SaveChangesAsync(cancellationToken);
            return FeatureResponse.Ok(LibraryEntryDto.From(entry));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return FeatureResponse.Fail<LibraryEntryDto>("Conflict", "title_taken");
        }
    }
}
