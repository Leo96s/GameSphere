using GameSphere_backend.Features.Shared;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public const string RateLimit = "catalog";
    private const int RequestsPerMinute = 60;
    private const int MaxAnswerBytes = 4 * 1024 * 1024;

    public static IServiceCollection AddCatalogFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CatalogOptions>().Bind(configuration.GetSection(CatalogOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<CatalogOptions>, CatalogOptionsValidator>();
        // The addresses are fixed, so an answer cannot send our credentials somewhere else.
        services.AddHttpClient(IgdbClient.HttpClientName, client => client.MaxResponseContentBufferSize = MaxAnswerBytes)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<IgdbClient>();
        services.AddSingleton<CatalogCache>();
        services.AddScoped<CatalogService>();
        services.AddScoped<GameLengthReader>();
        services.AddScoped<CatalogRefresher>();
        services.AddHostedService<CatalogRefreshWorker>();
        services.AddUserRateLimit(RateLimit, RequestsPerMinute);
        return services;
    }
}
