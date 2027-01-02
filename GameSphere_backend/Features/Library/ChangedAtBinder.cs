using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace GameSphere_backend.Features.Library;

/// <summary>
/// Reads <c>?changedAt=</c>, the moment a change was made, in UTC. It must be ISO 8601 with a time zone:
/// without one, the moment would depend on where the server is.
/// </summary>
public sealed class ChangedAtBinder : IModelBinder
{
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
        "yyyy-MM-dd'T'HH:mm'Z'", "yyyy-MM-dd'T'HH:mmzzz",
    ];

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (value == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);
        if (DateTimeOffset.TryParseExact(
            value.FirstValue, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment))
        {
            // The database keeps microseconds, so the same change sent again is not older than what was stored.
            var ticks = moment.UtcTicks - (moment.UtcTicks % TimeSpan.TicksPerMicrosecond);
            bindingContext.Result = ModelBindingResult.Success(new DateTime(ticks, DateTimeKind.Utc));
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "The date is invalid.");
        }

        return Task.CompletedTask;
    }
}
