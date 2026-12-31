using GameSphere_backend.Features.Shared;

namespace GameSphere_backend.Features.RocketLeague;

public static class RocketLeagueServiceCollectionExtensions
{
    public const string RateLimit = "rocket-league";
    private const int RequestsPerMinute = 60;

    public static IServiceCollection AddRocketLeagueFeature(this IServiceCollection services)
    {
        services.AddScoped<RocketLeagueService>().AddScoped<RocketLeagueAchievements>();
        services.AddUserRateLimit(RateLimit, RequestsPerMinute);
        return services;
    }
}
