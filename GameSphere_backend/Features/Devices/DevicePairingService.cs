using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Devices;

/// <summary>Links a PC with a code that the person confirms on the site, as in RFC 8628.</summary>
public sealed class DevicePairingService(AppDbContext context, TimeProvider clock)
{
    private const int MaxWaiting = 1000;
    private const int IntervalSeconds = 5;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResponse<PairingStartedDto>> StartAsync(string name, string platform, CancellationToken cancellationToken)
    {
        var now = Now;
        await context.DevicePairings.Where(pairing => pairing.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        if (await context.DevicePairings.CountAsync(cancellationToken) >= MaxWaiting)
        {
            return FeatureResponse.Fail<PairingStartedDto>("Unavailable", "pairing_unavailable");
        }

        var deviceCode = DeviceSecrets.NewDeviceCode();
        var userCode = DeviceSecrets.NewUserCode();
        context.DevicePairings.Add(new DevicePairing
        {
            DeviceCodeHash = DeviceSecrets.Hash(deviceCode),
            UserCodeHash = DeviceSecrets.Hash(userCode),
            Name = name.Trim(),
            Platform = platform,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        });
        await context.SaveChangesAsync(cancellationToken);
        return FeatureResponse.Ok(new PairingStartedDto(
            deviceCode, DeviceSecrets.Show(userCode), (int)Lifetime.TotalSeconds, IntervalSeconds));
    }

    public async Task<ServiceResponse<PairingDto>> GetAsync(string userCode, CancellationToken cancellationToken)
    {
        var pairing = Undecided(userCode) is { } waiting
            ? await waiting.Select(found => new PairingDto(found.Name, found.Platform, found.CreatedAt)).SingleOrDefaultAsync(cancellationToken)
            : null;
        return pairing is null ? NotFound<PairingDto>() : FeatureResponse.Ok(pairing);
    }

    public async Task<ServiceResponse<bool>> ApproveAsync(int userId, string userCode, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (Undecided(userCode) is not { } waiting || !await waiting.AnyAsync(cancellationToken))
        {
            return NotFound<bool>();
        }

        if (await IsFullAsync(userId, cancellationToken))
        {
            return FeatureResponse.Fail<bool>("Conflict", "device_limit");
        }

        var version = await context.Users.Where(user => user.Id == userId).Select(user => user.AuthVersion).SingleAsync(cancellationToken);
        // One command, so another person cannot decide it at the same time.
        var approved = await waiting.ExecuteUpdateAsync(
            set => set.SetProperty(pairing => pairing.UserId, userId).SetProperty(pairing => pairing.AuthVersion, version), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return approved == 0 ? NotFound<bool>() : FeatureResponse.Ok(true);
    }

    public async Task<ServiceResponse<bool>> DenyAsync(string userCode, CancellationToken cancellationToken)
    {
        var denied = Undecided(userCode) is { } waiting
            ? await waiting.ExecuteUpdateAsync(set => set.SetProperty(pairing => pairing.IsDenied, true), cancellationToken)
            : 0;
        return denied == 0 ? NotFound<bool>() : FeatureResponse.Ok(true);
    }

    /// <summary>Gives the key once. The PC is only created here, so the key is never kept.</summary>
    public async Task<ServiceResponse<DeviceTokenDto>> RedeemAsync(string deviceCode, CancellationToken cancellationToken)
    {
        var now = Now;
        var hash = DeviceSecrets.Hash(deviceCode);
        var pairing = await context.DevicePairings.AsNoTracking()
            .SingleOrDefaultAsync(found => found.DeviceCodeHash == hash && found.ExpiresAt > now, cancellationToken);
        if (pairing is null || pairing.IsDenied)
        {
            return Expired();
        }

        if (pairing.UserId is not { } userId)
        {
            return FeatureResponse.Fail<DeviceTokenDto>("BadRequest", "pairing_pending");
        }

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        // Another request may have taken it while this one waited for the lock.
        if (await context.DevicePairings.Where(found => found.Id == pairing.Id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return Expired();
        }

        var user = await context.Users.AsNoTracking().SingleAsync(found => found.Id == userId, cancellationToken);
        if (!user.isActive || user.AuthVersion != pairing.AuthVersion)
        {
            await transaction.CommitAsync(cancellationToken);
            return Expired();
        }

        if (await IsFullAsync(userId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return FeatureResponse.Fail<DeviceTokenDto>("Conflict", "device_limit");
        }

        var key = DeviceSecrets.NewKey();
        context.Devices.Add(new Device
        {
            UserId = userId,
            Name = pairing.Name,
            Platform = pairing.Platform,
            KeyHash = DeviceSecrets.Hash(key),
            AuthVersion = user.AuthVersion,
            CreatedAt = now,
            LastUsedAt = now,
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(new DeviceTokenDto(key));
    }

    /// <summary>The request with this code that nobody decided yet. Null when the text cannot be a code.</summary>
    private IQueryable<DevicePairing>? Undecided(string userCode)
    {
        if (DeviceSecrets.ReadUserCode(userCode) is not { } code)
        {
            return null;
        }

        var hash = DeviceSecrets.Hash(code);
        var now = Now;
        return context.DevicePairings.Where(pairing => pairing.UserCodeHash == hash && pairing.ExpiresAt > now
            && pairing.UserId == null && !pairing.IsDenied);
    }

    private async Task<bool> IsFullAsync(int userId, CancellationToken cancellationToken) =>
        await context.Devices.Working(Now).CountAsync(device => device.UserId == userId, cancellationToken) >= Device.MaxPerUser;

    private static ServiceResponse<T> NotFound<T>() => FeatureResponse.Fail<T>("NotFound", "pairing_not_found");

    private static ServiceResponse<DeviceTokenDto> Expired() => FeatureResponse.Fail<DeviceTokenDto>("BadRequest", "pairing_expired");
}
