using GameSphere_backend.Features.Shared;

namespace GameSphere_backend.Features.StoreHours;

public static class StoreHoursServiceCollectionExtensions
{
    public const string RateLimit = "store-hours";
    // A reading of the app sends one request for each game whose total changed.
    private const int RequestsPerMinute = 120;

    public static IServiceCollection AddStoreHoursFeature(this IServiceCollection services)
    {
        services.AddScoped<StoreHoursService>();
        services.AddUserRateLimit(RateLimit, RequestsPerMinute);
        return services;
    }
}
