using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.WarmUp;

public static class WarmUpServiceCollectionExtensions
{
    public const string RateLimit = "warm-up";
    private const int RequestsPerMinute = 30;

    public static IServiceCollection AddWarmUpFeature(this IServiceCollection services) =>
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(RateLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = RequestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));
}
