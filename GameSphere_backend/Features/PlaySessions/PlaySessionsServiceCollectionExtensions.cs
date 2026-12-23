using GameSphere_backend.Features.Shared;

namespace GameSphere_backend.Features.PlaySessions;

public static class PlaySessionsServiceCollectionExtensions
{
    public const string RateLimit = "play-sessions";
    private const int RequestsPerMinute = 60;

    public static IServiceCollection AddPlaySessionsFeature(this IServiceCollection services)
    {
        services.AddScoped<PlaySessionService>();
        services.AddUserRateLimit(RateLimit, RequestsPerMinute);
        return services;
    }
}
