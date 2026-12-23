using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

public sealed record InstalledCatalogGames(
    IReadOnlyDictionary<int, CatalogGameDetails> ById, IReadOnlyDictionary<int, CatalogGameDetails> BySteamId);

/// <summary>Searches the catalogue and keeps the games that people add to a library.</summary>
public sealed class CatalogService(AppDbContext context, CatalogCache catalog, IgdbClient client, GameLengthReader lengths, IOptions<CatalogOptions> options, TimeProvider clock, ILogger<CatalogService> logger)
{
    private static readonly TimeSpan LengthTimeLimit = TimeSpan.FromSeconds(5);

    public bool IsEnabled => options.Value.IsEnabled;

    public async Task<ServiceResponse<IReadOnlyList<CatalogGameDto>>> SearchAsync(string title, CancellationToken cancellationToken)
    {
        try
        {
            var games = await catalog.SearchAsync(title, cancellationToken);
            return FeatureResponse.Ok<IReadOnlyList<CatalogGameDto>>(games.Select(CatalogGameDto.From).ToList());
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<IReadOnlyList<CatalogGameDto>>(exception);
        }
    }

    /// <summary>Gets a game from our database, or from the catalogue the first time someone chooses it.</summary>
    public async Task<ServiceResponse<CatalogGame>> GetOrAddAsync(int id, CancellationToken cancellationToken)
    {
        if (await context.CatalogGames.FindAsync([id], cancellationToken) is { } known)
        {
            return FeatureResponse.Ok(known);
        }

        try
        {
            if (await catalog.FindAsync(id, cancellationToken) is not { } details)
            {
                return FeatureResponse.Fail<CatalogGame>("BadRequest", "catalog_game_not_found");
            }

            await KeepAsync([details], cancellationToken);
            return FeatureResponse.Ok(await context.CatalogGames.SingleAsync(game => game.Id == id, cancellationToken));
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<CatalogGame>(exception);
        }
    }

    /// <summary>
    /// Gets the details of games by their Steam number, and keeps those games. The ones that the catalogue
    /// does not know are missing. Without a catalogue, all of them are.
    /// </summary>
    public async Task<ServiceResponse<IReadOnlyDictionary<int, CatalogGameDetails>>> AddFromSteamAsync(IReadOnlyCollection<int> steamIds, CancellationToken cancellationToken)
    {
        if (!options.Value.IsEnabled)
        {
            return FeatureResponse.Ok<IReadOnlyDictionary<int, CatalogGameDetails>>(new Dictionary<int, CatalogGameDetails>());
        }

        try
        {
            var games = await client.FindBySteamIdAsync(steamIds, cancellationToken);
            await KeepAsync(games.Values.DistinctBy(game => game.Id).OrderBy(game => game.Id).ToList(), cancellationToken);
            return FeatureResponse.Ok(games);
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<IReadOnlyDictionary<int, CatalogGameDetails>>(exception);
        }
    }

    /// <summary>Gets games by their Steam number without keeping them. Without a catalogue, none is found.</summary>
    public async Task<ServiceResponse<IReadOnlyDictionary<int, CatalogGameDetails>>> FindBySteamAsync(
        IReadOnlyCollection<int> steamIds, CancellationToken cancellationToken)
    {
        if (!IsEnabled || steamIds.Count == 0)
        {
            return FeatureResponse.Ok<IReadOnlyDictionary<int, CatalogGameDetails>>(new Dictionary<int, CatalogGameDetails>());
        }

        try
        {
            return FeatureResponse.Ok(await client.FindBySteamIdAsync(steamIds, cancellationToken));
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<IReadOnlyDictionary<int, CatalogGameDetails>>(exception);
        }
    }

    /// <summary>
    /// Gets and keeps the games of an import, by their catalogue number and, for the others, by their Steam number.
    /// Nothing is kept when one of them cannot be read. Without a catalogue, none is found.
    /// </summary>
    public async Task<ServiceResponse<InstalledCatalogGames>> AddInstalledAsync(
        IReadOnlyCollection<int> ids, IReadOnlyCollection<int> steamIds, CancellationToken cancellationToken)
    {
        var none = new Dictionary<int, CatalogGameDetails>();
        if (!IsEnabled)
        {
            return FeatureResponse.Ok(new InstalledCatalogGames(none, none));
        }

        try
        {
            var byId = ids.Count == 0 ? none : await catalog.FindManyAsync(ids, cancellationToken);
            if (ids.Any(id => !byId.ContainsKey(id)))
            {
                return FeatureResponse.Fail<InstalledCatalogGames>("BadRequest", "catalog_game_not_found");
            }

            var bySteam = steamIds.Count == 0 ? none : await client.FindBySteamIdAsync(steamIds, cancellationToken);
            await KeepAsync(byId.Values.Concat(bySteam.Values).DistinctBy(game => game.Id).OrderBy(game => game.Id).ToList(), cancellationToken);
            return FeatureResponse.Ok(new InstalledCatalogGames(byId, bySteam));
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<InstalledCatalogGames>(exception);
        }
    }

    private async Task KeepAsync(IReadOnlyCollection<CatalogGameDetails> games, CancellationToken cancellationToken)
    {
        foreach (var details in games)
        {
            // Two people can choose the same new game at the same time.
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "CatalogGames" ("Id", "CoverImageId", "RefreshedAt", "IsEndless", "Traits")
                VALUES ({details.Id}, {details.CoverImageId}, {clock.GetUtcNow().UtcDateTime}, {details.IsEndless},
                    CAST({CatalogTraits.ToJson(details.Traits)} AS jsonb)) ON CONFLICT ("Id") DO NOTHING
                """,
                cancellationToken);
        }

        var ids = games.Select(game => game.Id).ToList();
        var missing = await context.CatalogGames.Where(game => ids.Contains(game.Id) && game.LengthReadAt == null)
            .Select(game => game.Id).ToListAsync(cancellationToken);
        if (missing.Count == 0)
        {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LengthTimeLimit);
        try
        {
            await lengths.ReadAsync(games.Where(game => missing.Contains(game.Id)).ToList(), limit.Token);
        }
        catch (Exception exception) when (exception is CatalogUnavailableException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The game matters more than its length, which CatalogRefresher asks for again.
            logger.LogWarning(exception, "The length of the new games could not be read.");
        }
    }

    private ServiceResponse<T> Unavailable<T>(CatalogUnavailableException exception)
    {
        logger.LogWarning(exception, "The game catalogue is not available.");
        return FeatureResponse.Fail<T>("Unavailable", "catalog_unavailable");
    }
}
