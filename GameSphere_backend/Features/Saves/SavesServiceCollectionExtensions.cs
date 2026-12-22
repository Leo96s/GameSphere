using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Shared;
using Microsoft.Extensions.Options;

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
        services.AddOptions<RedDeadRedemption2Options>()
            .Bind(configuration.GetSection(RedDeadRedemption2Options.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RedDeadRedemption2Options>, RedDeadRedemption2OptionsValidator>();
        services.AddSingleton<ISaveStorage, DiskSaveStorage>();
        // The order matters: the automatic reader is the last attempt.
        services.AddSingleton<ISaveReader, DaveTheDiverReader>();
        services.AddSingleton<ISaveReader, MinecraftStatsReader>();
        services.AddSingleton<ISaveReader, RedDeadRedemption2Reader>();
        services.AddSingleton<ISaveReader, AutomaticReader>();
        services.AddSingleton<SaveReaderCatalog>();
        services.AddScoped<SaveFileService>();
        services.AddScoped<SaveRereader>();
        services.AddHostedService<SaveRereadingWorker>();
        services.AddUserRateLimit(UploadRateLimit, UploadsPerMinute);
        return services;
    }
}
