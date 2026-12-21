using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Searches the catalogue and keeps the games that people add to a library.</summary>
public sealed class CatalogService(AppDbContext context, CatalogCache catalog, TimeProvider clock, ILogger<CatalogService> logger)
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

            // Two people can choose the same new game at the same time.
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "CatalogGames" ("Id", "CoverImageId", "RefreshedAt")
                VALUES ({id}, {details.CoverImageId}, {clock.GetUtcNow().UtcDateTime}) ON CONFLICT ("Id") DO NOTHING
                """,
                cancellationToken);
            return FeatureResponse.Ok(await context.CatalogGames.SingleAsync(game => game.Id == id, cancellationToken));
        }
        catch (CatalogUnavailableException exception)
        {
            return Unavailable<CatalogGame>(exception);
        }
    }

    private ServiceResponse<T> Unavailable<T>(CatalogUnavailableException exception)
    {
        logger.LogWarning(exception, "The game catalogue is not available.");
        return FeatureResponse.Fail<T>("Unavailable", "catalog_unavailable");
    }
}
