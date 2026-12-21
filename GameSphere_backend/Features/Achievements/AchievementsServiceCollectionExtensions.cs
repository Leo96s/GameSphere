namespace GameSphere_backend.Features.Achievements;

public static class AchievementsServiceCollectionExtensions
{
    public static IServiceCollection AddAchievementsFeature(this IServiceCollection services) =>
        services.AddSingleton<GameKeys>().AddScoped<AchievementService>();
}
