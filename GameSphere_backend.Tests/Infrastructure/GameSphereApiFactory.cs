using System;
using System.IO;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GameSphere_backend.Tests.Infrastructure;

public sealed class GameSphereApiFactory : WebApplicationFactory<Program>
{
    public const int MaxSaveBytes = 64 * 1024;

    private readonly PostgreSqlFixture _database;

    public string SavesPath { get; } = Path.Combine(Path.GetTempPath(), $"gamesphere-tests-{Guid.NewGuid():N}");

    public GameSphereApiFactory(PostgreSqlFixture database)
    {
        _database = database;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:GameSphereDB", _database.ConnectionString);
        builder.UseSetting("JwtSettings:SecretKey", "test-secret-with-at-least-thirty-two-bytes");
        builder.UseSetting("JwtSettings:Issuer", "gamesphere-tests");
        builder.UseSetting("JwtSettings:Audience", "gamesphere-tests");
        builder.UseSetting("JwtSettings:ExpirationMinutes", "60");
        builder.UseSetting("Firebase:ProjectId", "gamesphere-9f7dc");
        builder.UseSetting("EmailSettings:SmtpServer", "smtp.example.test");
        builder.UseSetting("EmailSettings:SmtpPort", "2525");
        builder.UseSetting("EmailSettings:SenderEmail", "no-reply@example.test");
        builder.UseSetting("EmailSettings:SenderName", "GameSphere Tests");
        builder.UseSetting("EmailSettings:Username", "test-user");
        builder.UseSetting("EmailSettings:Password", "test-email-password");
        builder.UseSetting("EmailSettings:EnableSSL", "false");
        builder.UseSetting("InitialAdmin:Email", "admin@example.test");
        builder.UseSetting("InitialAdmin:Password", "Test-only-admin-password-123");
        // A key of the developer must not change what the tests read.
        builder.UseSetting("Saves:RedDeadRedemption2:Key", "");
        builder.UseSetting("Contact:Recipient", "");
        builder.UseSetting("Saves:StoragePath", SavesPath);
        builder.UseSetting("Saves:MaxFileBytes", MaxSaveBytes.ToString());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(SavesPath))
        {
            Directory.Delete(SavesPath, recursive: true);
        }
    }
}
