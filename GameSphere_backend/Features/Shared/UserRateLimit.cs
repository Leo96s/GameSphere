using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Shared;

public static class UserRateLimit
{
    /// <summary>Adds a named limit that counts the requests of each user on their own.</summary>
    public static IServiceCollection AddUserRateLimit(this IServiceCollection services, string policy, int requestsPerMinute) =>
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(policy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = requestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));
}
