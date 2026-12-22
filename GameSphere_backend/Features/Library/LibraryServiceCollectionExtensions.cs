using GameSphere_backend.Features.Shared;

namespace GameSphere_backend.Features.Library;

public static class LibraryServiceCollectionExtensions
{
    public const string CoverUploadRateLimit = "cover-uploads";
    public const string CoverReadRateLimit = "cover-reads";
    private const int CoverUploadsPerMinute = 20;
    // A library page asks for up to 48 images at once; the browser then keeps them.
    private const int CoverReadsPerMinute = 600;

    public static IServiceCollection AddLibraryFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CoverOptions>()
            .Bind(configuration.GetSection(CoverOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddUserRateLimit(CoverUploadRateLimit, CoverUploadsPerMinute);
        services.AddUserRateLimit(CoverReadRateLimit, CoverReadsPerMinute);
        return services
            .AddScoped<LibraryService>()
            .AddScoped<PlayTimeService>()
            .AddScoped<CoverService>();
    }
}
