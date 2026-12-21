using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Searches the catalogue and keeps the games that people add to a library.</summary>
public sealed class CatalogService(AppDbContext context, CatalogCache catalog, IgdbClient client, IOptions<CatalogOptions> options, TimeProvider clock, ILogger<CatalogService> logger)
{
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

            await KeepAsync(details, cancellationToken);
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
            foreach (var details in games.Values.DistinctBy(game => game.Id).OrderBy(game => game.Id))
            {
                await KeepAsync(details, cancellationToken);
            }

            return FeatureResponse.Ok(games);
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<IReadOnlyDictionary<int, CatalogGameDetails>>(exception);
        }
    }

    /// <summary>Two people can choose the same new game at the same time.</summary>
    private Task KeepAsync(CatalogGameDetails details, CancellationToken cancellationToken) => context.Database.ExecuteSqlAsync(
        $"""
        INSERT INTO "CatalogGames" ("Id", "CoverImageId", "RefreshedAt")
        VALUES ({details.Id}, {details.CoverImageId}, {clock.GetUtcNow().UtcDateTime}) ON CONFLICT ("Id") DO NOTHING
        """,
        cancellationToken);

    private ServiceResponse<T> Unavailable<T>(CatalogUnavailableException exception)
    {
        logger.LogWarning(exception, "The game catalogue is not available.");
        return FeatureResponse.Fail<T>("Unavailable", "catalog_unavailable");
    }
}
