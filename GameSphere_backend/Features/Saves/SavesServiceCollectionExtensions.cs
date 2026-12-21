using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using GameSphere_backend.Features.Saves.Readers;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Saves;

public static class SavesServiceCollectionExtensions
{
    public const string UploadRateLimit = "save-uploads";
    private const int UploadsPerMinute = 20;

    public static IServiceCollection AddSavesFeature(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<SaveOptions>()
            .Bind(configuration.GetSection(SaveOptions.Section))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.StoragePath) && environment.IsDevelopment())
                {
                    options.StoragePath = Path.Combine(environment.ContentRootPath, "App_Data", "saves");
                }
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<ISaveStorage, DiskSaveStorage>();
        // The order matters: the reader for any JSON is the last attempt.
        services.AddSingleton<ISaveReader, DaveTheDiverReader>();
        services.AddSingleton<ISaveReader, MinecraftStatsReader>();
        services.AddSingleton<ISaveReader, JsonCounterReader>();
        services.AddSingleton<SaveReaderCatalog>();
        services.AddScoped<SaveFileService>();
        services.AddScoped<SaveRereader>();
        services.AddHostedService<SaveRereadingWorker>();
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(UploadRateLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = UploadsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                })));
        return services;
    }
}
