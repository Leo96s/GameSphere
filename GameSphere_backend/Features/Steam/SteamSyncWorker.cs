using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Keeps the Steam hours up to date without the user asking.</summary>
public sealed class SteamSyncWorker(IServiceScopeFactory scopeFactory, IOptions<SteamOptions> options, ILogger<SteamSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SteamService>().SyncOldAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An unhandled error here would stop the whole API. The old hours stay until the next round.
                logger.LogError(exception, "The Steam hours could not be updated.");
            }
        }
    }
}
