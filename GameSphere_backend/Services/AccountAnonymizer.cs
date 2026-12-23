using System.Security.Cryptography;
using GameSphere_backend.Data;
using GameSphere_backend.Enums;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Services;

public sealed class AccountAnonymizer : IAccountAnonymizer
{
    private const int RecoveryWindowDays = 30;

    private readonly AppDbContext _context;
    private readonly ISaveStorage _saveStorage;

    public AccountAnonymizer(AppDbContext context, ISaveStorage saveStorage)
    {
        _context = context;
        _saveStorage = saveStorage;
    }

    public async Task<int> AnonymizeExpiredAccountsAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var cutoff = utcNow.AddDays(-RecoveryWindowDays);

        var expiredAccounts = await _context.Users
            .Where(user => !user.isActive
                && !user.IsAnonymized
                && user.DeactivatedAt != null
                && user.DeactivatedAt <= cutoff)
            .ToListAsync(cancellationToken);

        foreach (var user in expiredAccounts)
        {
            user.Email = $"deleted-user-{user.Id}@anonymized.gamesphere.invalid";
            user.FirstName = "Deleted";
            user.LastName = string.Empty;
            user.Image = null;
            user.UID = null;
            user.HashedPassword = BCrypt.Net.BCrypt.EnhancedHashPassword(
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                13);
            user.HasLocalPassword = false;
            user.ResetCodeHash = null;
            user.ResetCodeAttempts = 0;
            user.ResetCodeExpiration = null;
            user.PendingEmail = null;
            user.PendingEmailCodeHash = null;
            user.PendingEmailCodeAttempts = 0;
            user.PendingEmailCodeExpiration = null;
            user.RecoveryCodeHash = null;
            user.RecoveryCodeAttempts = 0;
            user.RecoveryCodeExpiration = null;
            user.IsAnonymized = true;
        }

        if (expiredAccounts.Count > 0)
        {
            var userIds = expiredAccounts.Select(user => user.Id).ToList();

            // Files first: if one fails, the account is still pending and the next sweep repeats it.
            var storageKeys = await _context.SaveFiles
                .Where(save => userIds.Contains(save.LibraryEntry!.UserId))
                .Select(save => save.StorageKey)
                .ToListAsync(cancellationToken);
            storageKeys.AddRange(await _context.LibraryEntries
                .Where(entry => userIds.Contains(entry.UserId) && entry.CoverKey != null)
                .Select(entry => entry.CoverKey!.Value)
                .ToListAsync(cancellationToken));
            storageKeys.ForEach(_saveStorage.Delete);

            // Same transaction as the anonymization; the database removes what belongs to each game.
            _context.LibraryEntries.RemoveRange(
                await _context.LibraryEntries.Where(entry => userIds.Contains(entry.UserId)).ToListAsync(cancellationToken));
            _context.SteamAccounts.RemoveRange(
                await _context.SteamAccounts.Where(account => userIds.Contains(account.UserId)).ToListAsync(cancellationToken));
            _context.Devices.RemoveRange(
                await _context.Devices.Where(device => userIds.Contains(device.UserId)).ToListAsync(cancellationToken));
            _context.DevicePairings.RemoveRange(
                await _context.DevicePairings.Where(pairing => pairing.UserId != null && userIds.Contains(pairing.UserId.Value))
                    .ToListAsync(cancellationToken));
            await _context.SaveChangesAsync(cancellationToken);
        }

        return expiredAccounts.Count;
    }
}
