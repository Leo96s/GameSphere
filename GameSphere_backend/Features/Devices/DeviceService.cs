using GameSphere_backend.Data;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Devices;

/// <summary>The PCs of an account.</summary>
public sealed class DeviceService(AppDbContext context, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<DeviceDto>> ListAsync(int userId, CancellationToken cancellationToken) =>
        await Of(userId).OrderBy(device => device.Id)
            .Select(device => new DeviceDto(device.Id, device.Name, device.Platform, device.CreatedAt, device.LastUsedAt))
            .ToListAsync(cancellationToken);

    public async Task<ServiceResponse<CurrentDeviceDto>> GetCurrentAsync(int userId, int id, CancellationToken cancellationToken)
    {
        var device = await Of(userId).Where(found => found.Id == id)
            .Select(found => new CurrentDeviceDto(
                found.Id, found.Name, found.Platform, found.CreatedAt, found.LastUsedAt,
                new DeviceAccountDto(found.User!.FirstName, found.User.LastName)))
            .SingleOrDefaultAsync(cancellationToken);
        return device is null ? NotFound<CurrentDeviceDto>() : FeatureResponse.Ok(device);
    }

    public async Task<ServiceResponse<bool>> DeleteAsync(int userId, int id, CancellationToken cancellationToken) =>
        await context.Devices.Where(device => device.Id == id && device.UserId == userId).ExecuteDeleteAsync(cancellationToken) == 0
            ? NotFound<bool>()
            : FeatureResponse.Ok(true);

    /// <summary>Deletes the PCs that stopped working, unused for too long or older than the password, and the requests that expired.</summary>
    public async Task DeleteUnusedAsync(CancellationToken cancellationToken)
    {
        var now = Now;
        var oldest = now - Device.Lifetime;
        await context.Devices.Where(device => device.LastUsedAt <= oldest || device.AuthVersion != device.User!.AuthVersion)
            .ExecuteDeleteAsync(cancellationToken);
        await context.DevicePairings.Where(pairing => pairing.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<Device> Of(int userId) => context.Devices.AsNoTracking().Working(Now).Where(device => device.UserId == userId);

    private static ServiceResponse<T> NotFound<T>() => FeatureResponse.Fail<T>("NotFound", "device_not_found");
}
