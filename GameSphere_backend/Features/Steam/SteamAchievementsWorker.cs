using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Wakes <see cref="SteamAchievementsWorker"/>. Raised after the commit that marked games.</summary>
public sealed class SteamAchievementsSignal
{
    // One waiting signal is enough, however many times it is raised.
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Raise() => _channel.Writer.TryWrite(true);

    /// <summary>Returns when the signal is raised or after <paramref name="limit"/>.</summary>
    public async Task WaitAsync(TimeSpan limit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);
        try
        {
            await _channel.Reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }
}

/// <summary>Reads the Steam achievements in the background, so that no request waits for them.</summary>
public sealed class SteamAchievementsWorker(
    IServiceScopeFactory scopeFactory, SteamAchievementsSignal signal, IOptions<SteamOptions> options,
    ILogger<SteamAchievementsWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var more = false;
            try
            {
                using var scope = scopeFactory.CreateScope();
                more = await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadDueAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An unhandled error here would stop the whole API. The next round tries again.
                logger.LogError(exception, "The Steam achievements could not be read.");
            }

            if (!more)
            {
                await signal.WaitAsync(Interval, stoppingToken);
            }
        }
    }
}
