using GameSphere_backend.Features.Shared;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

public static class SteamServiceCollectionExtensions
{
    public const string RateLimit = "steam";
    private const int RequestsPerMinute = 20;
    // Accounts with tens of thousands of games exist.
    private const int MaxAnswerBytes = 16 * 1024 * 1024;

    public static IServiceCollection AddSteamFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SteamOptions>().Bind(configuration.GetSection(SteamOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SteamOptions>, SteamOptionsValidator>();
        services.AddDataProtection();
        // Fixed addresses without redirects keep the key in Steam. No request logs, because the address has the Steam identifier.
        services.AddHttpClient(SteamClient.HttpClientName, client => client.MaxResponseContentBufferSize = MaxAnswerBytes)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddSingleton<SteamClient>();
        services.AddSingleton<SteamLogin>();
        services.AddScoped<SteamService>();
        services.AddScoped<SteamImporter>();
        services.AddHostedService<SteamSyncWorker>();
        services.AddScoped<SteamAchievementSets>();
        services.AddScoped<SteamRecordService>();
        services.AddUserRateLimit(SteamRecordService.RateLimit, SteamRecordService.RequestsPerMinute);
        services.AddScoped<SteamAchievementReader>();
        services.AddSingleton<SteamAchievementsSignal>();
        services.AddHostedService<SteamAchievementsWorker>();
        services.AddUserRateLimit(RateLimit, RequestsPerMinute);
        return services;
    }
}
