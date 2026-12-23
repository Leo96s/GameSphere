using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Devices;

/// <summary>A PC linked to an account. Only the hash of its key is kept.</summary>
public sealed class Device
{
    public const int MaxNameLength = 60;
    public const int MaxPlatformLength = 10;
    public const int HashLength = 64;
    public const int MaxPerUser = 10;

    /// <summary>A PC that was not used for this long is gone.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    public int Id { get; set; }

    public int UserId { get; set; }

    public User? User { get; set; }

    public required string Name { get; set; }

    public required string Platform { get; set; }

    public required string KeyHash { get; set; }

    /// <summary>That of the account when the PC was approved, so that a new password unlinks it.</summary>
    public int AuthVersion { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime LastUsedAt { get; set; }
}

/// <summary>A PC that waits to be confirmed. The codes are kept as hashes.</summary>
public sealed class DevicePairing
{
    public int Id { get; set; }

    public required string DeviceCodeHash { get; set; }

    public required string UserCodeHash { get; set; }

    public required string Name { get; set; }

    public required string Platform { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    /// <summary>Who approved it. Null while nobody did.</summary>
    public int? UserId { get; set; }

    public User? User { get; set; }

    public int? AuthVersion { get; set; }

    public bool IsDenied { get; set; }
}

public static class DeviceQueries
{
    /// <summary>The PCs that still work: used lately and approved with the current password.</summary>
    public static IQueryable<Device> Working(this IQueryable<Device> devices, DateTime now)
    {
        var oldest = now - Device.Lifetime;
        return devices.Where(device => device.LastUsedAt > oldest && device.AuthVersion == device.User!.AuthVersion);
    }
}

public sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>, IEntityTypeConfiguration<DevicePairing>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.Property(device => device.Name).HasMaxLength(Device.MaxNameLength);
        builder.Property(device => device.Platform).HasMaxLength(Device.MaxPlatformLength);
        builder.Property(device => device.KeyHash).HasMaxLength(Device.HashLength);
        builder.HasOne(device => device.User).WithMany().HasForeignKey(device => device.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(device => device.KeyHash).IsUnique();
    }

    public void Configure(EntityTypeBuilder<DevicePairing> builder)
    {
        builder.Property(pairing => pairing.Name).HasMaxLength(Device.MaxNameLength);
        builder.Property(pairing => pairing.Platform).HasMaxLength(Device.MaxPlatformLength);
        builder.Property(pairing => pairing.DeviceCodeHash).HasMaxLength(Device.HashLength);
        builder.Property(pairing => pairing.UserCodeHash).HasMaxLength(Device.HashLength);
        builder.HasOne(pairing => pairing.User).WithMany().HasForeignKey(pairing => pairing.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(pairing => pairing.DeviceCodeHash).IsUnique();
        builder.HasIndex(pairing => pairing.UserCodeHash).IsUnique();
    }
}
