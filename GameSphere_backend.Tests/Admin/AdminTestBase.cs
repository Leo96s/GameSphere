#nullable enable

using System;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Enums;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Admin;

public abstract class AdminTestBase : IAsyncLifetime
{
    private readonly PostgreSqlFixture _database;
    protected readonly GameSphereApiFactory Factory;
    protected int AdminId;
    protected int InactiveAdminId;
    protected int UserId;

    protected AdminTestBase(PostgreSqlFixture database)
    {
        _database = database;
        Factory = new GameSphereApiFactory(database);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = CreateContext();
        var admin = CreateSeedUser("admin", UserRole.Admin, isActive: true);
        var inactiveAdmin = CreateSeedUser("inactive-admin", UserRole.Admin, isActive: false);
        var user = CreateSeedUser("user", UserRole.User, isActive: true);
        context.Users.AddRange(admin, inactiveAdmin, user);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        AdminId = admin.Id;
        InactiveAdminId = inactiveAdmin.Id;
        UserId = user.Id;
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();

    protected AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_database.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static User CreateSeedUser(string prefix, UserRole role, bool isActive) => new()
    {
        Email = $"{prefix}-{Guid.NewGuid():N}@example.test",
        FirstName = "Test",
        LastName = "User",
        HashedPassword = "Test-password-123",
        RegistrationDate = DateTime.UtcNow,
        Gender = Gender.OUTRO,
        isActive = isActive,
        Role = role,
    };
}
