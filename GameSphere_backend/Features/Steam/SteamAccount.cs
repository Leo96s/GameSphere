using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameSphere_backend.Features.Steam;

/// <summary>The Steam account that a user proved to own.</summary>
public sealed class SteamAccount
{
    public int UserId { get; set; }

    /// <summary>The 64-bit identifier of the account, in digits.</summary>
    public required string SteamId { get; set; }

    public DateTime LinkedAt { get; set; }

    /// <summary>The last time the hours were read.</summary>
    public DateTime? SyncedAt { get; set; }

    /// <summary>The last attempt, also when it failed, so that a hidden profile is not asked for all the time.</summary>
    public DateTime? CheckedAt { get; set; }
}

public sealed class SteamAccountConfiguration : IEntityTypeConfiguration<SteamAccount>
{
    public void Configure(EntityTypeBuilder<SteamAccount> builder)
    {
        builder.HasKey(account => account.UserId);
        builder.Property(account => account.SteamId).HasMaxLength(20);
        builder.HasOne<User>().WithOne().HasForeignKey<SteamAccount>(account => account.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
