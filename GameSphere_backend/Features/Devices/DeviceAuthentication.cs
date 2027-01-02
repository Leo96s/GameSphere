using System.Security.Claims;
using System.Text.Encodings.Web;
using GameSphere_backend.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Devices;

/// <summary>Lets a PC use the endpoint. Without it, a PC is refused.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowDeviceAttribute : Attribute;

/// <summary>The key of a PC is not looked up for this endpoint, which therefore does not know who calls.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IgnoreDeviceKeyAttribute : Attribute;

public static class DeviceAuthentication
{
    public const string Scheme = "Device";
    /// <summary>The default scheme, which hands each request to that of a PC or to that of a session.</summary>
    public const string SelectorScheme = "DeviceOrSession";
    public const string DeviceIdClaim = "gamesphere_device_id";
    private const string HeaderStart = Scheme + " ";

    public static bool IsFromDevice(HttpRequest request) =>
        request.Headers.Authorization.ToString().StartsWith(HeaderStart, StringComparison.OrdinalIgnoreCase);

    public static string ReadKey(HttpRequest request) => request.Headers.Authorization.ToString()[HeaderStart.Length..].Trim();

    /// <summary>The single place that keeps a PC out of every endpoint that does not allow it, whatever its authorization says.</summary>
    public static IApplicationBuilder UseDeviceRestriction(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        // With an exception, this is the error page answering it, and the PC must hear that it failed, not that it cannot.
        if (IsFromDevice(context.Request) && context.GetEndpoint()?.Metadata.GetMetadata<AllowDeviceAttribute>() is null
            && context.Features.Get<IExceptionHandlerFeature>() is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    });
}

/// <summary>Reads the key of a PC. The principal has no role and no email.</summary>
public sealed class DeviceAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, AppDbContext context, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    // Often enough for a limit of 90 days, without a write in every request.
    private static readonly TimeSpan UseRecorded = TimeSpan.FromHours(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!DeviceAuthentication.IsFromDevice(Request) || Context.GetEndpoint()?.Metadata.GetMetadata<IgnoreDeviceKeyAttribute>() is not null)
        {
            return AuthenticateResult.NoResult();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = DeviceSecrets.Hash(DeviceAuthentication.ReadKey(Request));
        var device = await context.Devices.AsNoTracking().Working(now)
            .SingleOrDefaultAsync(found => found.KeyHash == hash && found.User!.isActive, Context.RequestAborted);
        if (device is null)
        {
            return AuthenticateResult.Fail("The key of the PC is not valid.");
        }

        var due = now - UseRecorded;
        if (device.LastUsedAt <= due)
        {
            await context.Devices.Where(found => found.Id == device.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(found => found.LastUsedAt, now), Context.RequestAborted);
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, device.UserId.ToString()),
                new Claim("gamesphere_auth_version", device.AuthVersion.ToString()),
                new Claim(DeviceAuthentication.DeviceIdClaim, device.Id.ToString()),
            ],
            Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
