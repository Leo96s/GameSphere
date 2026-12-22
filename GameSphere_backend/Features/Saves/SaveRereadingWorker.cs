using GameSphere_backend.Features.Achievements;

namespace GameSphere_backend.Features.Saves;

/// <summary>
/// Runs once, in the background, when the application starts: completes the stored sets of achievements with the new
/// steps and then runs <see cref="SaveRereader"/>.
/// </summary>
public sealed class SaveRereadingWorker(IServiceScopeFactory scopeFactory, ILogger<SaveRereadingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AchievementService>().CompleteStoredSetsAsync(stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // It must not stop the API; the next start tries again.
            logger.LogError(exception, "The stored achievement sets could not be completed.");
        }

        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(stoppingToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file that cannot be read must not stop the API; the next start tries again.
            logger.LogError(exception, "The stored saves could not be read again.");
        }
    }
}
