#nullable enable

using System.Linq;
using System.Threading.Tasks;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace GameSphere_backend.Tests.StoreHours;

/// <summary>Going back must leave a database that the previous version can read. It has its own database.</summary>
public sealed class EpicMigrationTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task Down_leaves_no_epic_source_and_up_applies_again()
    {
        var (owner, _) = await SeedUsersAsync();
        (PlayTimeSource Selected, PlayTimeSource[] Sources, string? After)[] cases =
        [
            (PlayTimeSource.Epic, [PlayTimeSource.Manual, PlayTimeSource.Steam, PlayTimeSource.Pc, PlayTimeSource.Epic], "Pc"),
            (PlayTimeSource.Epic, [PlayTimeSource.File, PlayTimeSource.Manual, PlayTimeSource.Steam, PlayTimeSource.Epic], "Steam"),
            (PlayTimeSource.Epic, [PlayTimeSource.File, PlayTimeSource.Manual, PlayTimeSource.Epic], "Manual"),
            (PlayTimeSource.Epic, [PlayTimeSource.File, PlayTimeSource.Epic], "File"),
            (PlayTimeSource.Epic, [PlayTimeSource.Epic], null),
            (PlayTimeSource.Manual, [PlayTimeSource.Manual, PlayTimeSource.Pc, PlayTimeSource.Epic], "Manual"),
        ];
        var games = new int[cases.Length];
        for (var index = 0; index < cases.Length; index++)
        {
            games[index] = await CreateGameAsync(owner, $"Game {index}");
            await using var context = CreateContext();
            var entry = await context.LibraryEntries.Include(found => found.PlayTimes).SingleAsync(found => found.Id == games[index], Token);
            foreach (var source in cases[index].Sources)
            {
                entry.SetPlayTime(source, 10, Clock.GetUtcNow().UtcDateTime);
            }

            entry.SelectedPlayTimeSource = cases[index].Selected;
            await context.SaveChangesAsync(Token);
        }

        await using var migrated = CreateContext();
        var migrator = migrated.GetService<IMigrator>();
        await migrator.MigrateAsync("AddPcApp", Token);

        for (var index = 0; index < cases.Length; index++)
        {
            var id = games[index];
            var selected = await migrated.Database
                .SqlQuery<string?>($"""SELECT "SelectedPlayTimeSource" AS "Value" FROM "LibraryEntries" WHERE "Id" = {id}""")
                .SingleAsync(Token);
            var sources = await migrated.Database
                .SqlQuery<string>($"""SELECT "Source" AS "Value" FROM "PlayTimeRecords" WHERE "LibraryEntryId" = {id}""")
                .ToListAsync(Token);
            Assert.Equal(cases[index].After, selected);
            Assert.Equal(cases[index].Sources.Where(source => source != PlayTimeSource.Epic).Select(source => source.ToString()).Order(), sources.Order());
        }

        await migrator.MigrateAsync(cancellationToken: Token);
        Assert.Empty(await migrated.Database.GetPendingMigrationsAsync(Token));
    }
}
