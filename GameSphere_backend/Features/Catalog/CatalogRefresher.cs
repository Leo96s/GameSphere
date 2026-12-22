using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

/// <summary>
/// Asks again for the covers, lengths and traits read more than a week ago, and for lengths and traits that are missing.
/// IGDB deletes a replaced image after 30 days, so an old address would stop working.
/// </summary>
public sealed class CatalogRefresher(
    AppDbContext context, IgdbClient client, GameLengthReader lengths, HourAchievements achievements, TimeProvider clock)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public async Task RefreshOldAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        while (true)
        {
            var games = await context.CatalogGames
                .Where(game => game.RefreshedAt < now - MaxAge || game.LengthReadAt == null || game.Traits == null)
                .OrderBy(game => game.RefreshedAt)
                .Take(IgdbClient.MaxGamesPerRequest)
                .ToListAsync(cancellationToken);
            if (games.Count == 0)
            {
                return;
            }

            var details = (await client.FindAsync(games.Select(game => game.Id).ToList(), cancellationToken))
                .ToDictionary(game => game.Id);
            foreach (var game in games)
            {
                game.CoverImageId = details.GetValueOrDefault(game.Id)?.CoverImageId;
                game.RefreshedAt = now;
                // Also for a game that left IGDB, or it would be asked for forever.
                game.LengthReadAt ??= now;
                game.Traits = details.GetValueOrDefault(game.Id)?.Traits ?? game.Traits ?? new CatalogTraits();
            }

            // First, so that a failure leaves these games for the next time.
            await lengths.ReadAsync(details.Values, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
            await achievements.SyncGamesAsync(games.Select(game => game.Id).ToList(), cancellationToken);
        }
    }
}

/// <summary>Runs <see cref="CatalogRefresher"/> when the application starts and then every hour.</summary>
public sealed class CatalogRefreshWorker(
    IServiceScopeFactory scopeFactory, IOptions<CatalogOptions> options, ILogger<CatalogRefreshWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<CatalogRefresher>().RefreshOldAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An unhandled error here would stop the whole API. The old covers stay until the next time.
                logger.LogError(exception, "The catalogue could not be refreshed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
