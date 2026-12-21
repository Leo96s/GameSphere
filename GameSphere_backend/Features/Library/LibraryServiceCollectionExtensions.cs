namespace GameSphere_backend.Features.Library;

public static class LibraryServiceCollectionExtensions
{
    public static IServiceCollection AddLibraryFeature(this IServiceCollection services) => services
        .AddScoped<LibraryService>()
        .AddScoped<PlayTimeService>();
}
