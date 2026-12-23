namespace GameSphere_backend.Features.InstalledGames;

public static class InstalledGamesServiceCollectionExtensions
{
    public static IServiceCollection AddInstalledGamesFeature(this IServiceCollection services) =>
        services.AddScoped<InstalledGamesService>();
}
