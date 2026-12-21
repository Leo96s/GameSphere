using GameSphere_backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

/// <summary>
/// Asks again for the covers read more than a week ago. IGDB deletes a replaced image after 30 days,
/// so an old address would stop working.
/// </summary>
public sealed class CoverRefresher(AppDbContext context, IgdbClient client, TimeProvider clock)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public async Task RefreshOldAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        while (true)
        {
            var games = await context.CatalogGames
                .Where(game => game.RefreshedAt < now - MaxAge)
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
            }

            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
        }
    }
}

/// <summary>Runs <see cref="CoverRefresher"/> when the application starts and then once a day.</summary>
public sealed class CoverRefreshWorker(
    IServiceScopeFactory scopeFactory, IOptions<CatalogOptions> options, ILogger<CoverRefreshWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<CoverRefresher>().RefreshOldAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An unhandled error here would stop the whole API. The old covers stay until tomorrow.
                logger.LogError(exception, "The covers could not be refreshed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
