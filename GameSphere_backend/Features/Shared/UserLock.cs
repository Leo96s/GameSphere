using GameSphere_backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GameSphere_backend.Features.Shared;

public static class UserLock
{
    /// <summary>Starts a transaction in which no other request can change the saves of the same user.</summary>
    public static async Task<IDbContextTransaction> LockUserAsync(this AppDbContext context, int userId, CancellationToken cancellationToken)
    {
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR UPDATE""", cancellationToken);
        return transaction;
    }
}
