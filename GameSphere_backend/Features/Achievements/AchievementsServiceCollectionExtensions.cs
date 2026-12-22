using GameSphere_backend.Features.Medals;

namespace GameSphere_backend.Features.Achievements;

public static class AchievementsServiceCollectionExtensions
{
    public static IServiceCollection AddAchievementsFeature(this IServiceCollection services) =>
        services.AddSingleton<GameKeys>().AddScoped<AchievementService>().AddScoped<MedalService>()
            .AddScoped<MedalFacts>().AddScoped<CardProgress>()
            .AddScoped<HourAchievements>().AddScoped<GeneralAchievements>().AddHostedService<HourAchievementsWorker>();
}
