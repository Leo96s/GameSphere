namespace GameSphere_backend.Features.Saves;

/// <summary>Runs <see cref="SaveRereader"/> once, in the background, when the application starts.</summary>
public sealed class SaveRereadingWorker(IServiceScopeFactory scopeFactory, ILogger<SaveRereadingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
