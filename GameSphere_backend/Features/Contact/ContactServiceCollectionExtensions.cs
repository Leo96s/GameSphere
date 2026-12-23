using GameSphere_backend.Features.Shared;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Contact;

public static class ContactServiceCollectionExtensions
{
    public const string RateLimit = "contact";
    private const int MessagesPerMinute = 3;

    public static IServiceCollection AddContactFeature(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ContactOptions>().Bind(configuration.GetSection(ContactOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ContactOptions>, ContactOptionsValidator>();
        services.AddSingleton<ContactDailyLimit>();
        services.AddSingleton<ContactAttachmentSlots>();
        services.AddScoped<ContactService>();
        services.AddUserRateLimit(RateLimit, MessagesPerMinute);
        return services;
    }
}
