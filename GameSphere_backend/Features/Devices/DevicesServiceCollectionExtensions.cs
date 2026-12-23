using System.Threading.RateLimiting;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Devices;

public static class DevicesServiceCollectionExtensions
{
    public const string DecisionRateLimit = "device-decision";
    public const string StartRateLimit = "device-start";
    public const string TokenRateLimit = "device-token";
    private const int DecisionsPerMinute = 10;
    private const int StartsPerMinute = 20;
    // A waiting PC asks every five seconds.
    private const int TokenRequestsPerMinute = 120;

    public static IServiceCollection AddDevicesFeature(this IServiceCollection services)
    {
        services.AddScoped<DevicePairingService>();
        services.AddScoped<DeviceService>();
        services.AddUserRateLimit(DecisionRateLimit, DecisionsPerMinute);
        AddAddressRateLimit(services, StartRateLimit, StartsPerMinute);
        AddAddressRateLimit(services, TokenRateLimit, TokenRequestsPerMinute);
        return services;
    }

    private static void AddAddressRateLimit(IServiceCollection services, string policy, int requestsPerMinute) =>
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(policy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = requestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));
}
