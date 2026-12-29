using System.IO.Compression;
using System.Net;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

public sealed class MinecraftWorkTests
{
    private static string World(MinecraftDesk desk, string name) => desk.Files.World(".minecraft", name, name, seed: 1);

    private static void Touch(MinecraftDesk desk, string world) => File.SetLastWriteTimeUtc(Path.Combine(world, "level.dat"), desk.Played);

    [Fact]
    public async Task Each_changed_world_is_copied_and_its_statistics_sent_with_its_name()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, light, still) = (World(desk, "Mill"), World(desk, "Light"), World(desk, "Still"));
        desk.Files.Stats(still, "me");

        await desk.PlayAsync(() =>
        {
            Touch(desk, mill);
            desk.Files.Stats(mill, "me", desk.Played);
            desk.Files.Stats(light, "me", desk.Played, folder: "players/stats");
        });

        Assert.Equal(2, desk.Uploads.Count);
        Assert.Contains(desk.Uploads, upload => upload.Body.Contains("\"minecraft:play_time\""));
        Assert.Equal(["Light", "Mill"], desk.Copies.Subjects.Select(subject => subject.Name).Order());
        Assert.All(desk.Copies.Subjects, subject => Assert.Null(subject.Waiting));
        Assert.Equal(2, desk.Game.WorldHashes!.Count);
        Assert.Single(desk.Summaries);
        Assert.Null(desk.Game.SaveHash);
    }

    [Fact]
    public async Task Playing_on_a_server_changes_no_world_so_only_the_hours_go()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        desk.Files.Stats(World(desk, "Mill"), "me");

        await desk.PlayAsync(() => { });

        Assert.Empty(desk.Uploads);
        Assert.Empty(desk.Copies.Subjects);
        Assert.Single(desk.Summaries);
    }

    [Fact]
    public async Task With_several_players_it_asks_once_and_the_answer_serves_every_world()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, light) = (World(desk, "Mill"), World(desk, "Light"));
        desk.Files.Write(".minecraft/usercache.json", """[{"name":"Rita","uuid":"aaaa-1"},{"name":"Other","uuid":"bbbb-2"}]""");
        void Both()
        {
            foreach (var world in new[] { mill, light })
            {
                desk.Files.Stats(world, "aaaa-1", desk.Played, ticks: 144_000);
                desk.Files.Stats(world, "bbbb-2", desk.Played);
            }
        }

        await desk.PlayAsync(Both);

        Assert.Empty(desk.Uploads);
        Assert.Single(desk.Asked);
        var question = desk.Work.PlayerQuestion!;
        var own = question.World.Candidates.Single(candidate => candidate.Id == "aaaa-1");
        Assert.Equal(("Rita", 2.0), (own.Name, own.Hours));
        Assert.Equal(2, desk.Game.PlayerQuestions!.Count);
        Assert.Equal(2, desk.Copies.Subjects.Count);

        Assert.Equal(PlayerAnswer.Kept, await desk.Work.AnswerPlayerAsync(question.Game, "aaaa-1"));
        await TestDesk.Until(() => desk.Uploads.Count == 2);
        await desk.IdleAsync();

        Assert.Null(desk.Work.PlayerQuestion);
        Assert.Equal(["aaaa-1"], desk.Game.Players!);

        await desk.PlayAsync(Both);

        Assert.Null(desk.Work.PlayerQuestion);
        Assert.Single(desk.Asked);
    }

    [Fact]
    public async Task The_queue_keeps_one_save_of_each_world()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, light) = (World(desk, "Mill"), World(desk, "Light"));
        desk.Site = request => request.Path.EndsWith("/saves") ? FakeHandler.Error((int)HttpStatusCode.ServiceUnavailable) : null;

        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "me", desk.Played);
            desk.Files.Stats(light, "me", desk.Played);
        });
        await desk.PlayAsync(() => desk.Files.Stats(mill, "me", desk.Played, ticks: 90_000));

        Assert.Equal(["Light.json", "Mill.json"], desk.Outbox.Saves.Select(save => save.FileName).Order());
        // Read again as when the app starts.
        var data = new DataFolder(Directory.GetParent(desk.Outbox.CopyPath(desk.Outbox.Saves[0]))!.Parent!.FullName);
        Assert.Equal(2, new Outbox(data, desk.Log).Saves.Select(save => save.World).Distinct().Count());
    }

    [Fact]
    public async Task A_world_has_arrived_when_any_version_has_its_name_and_size()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        var isDown = true;
        long size = 0;
        desk.Site = request => !request.Path.EndsWith("/saves") ? null
            : request.Method == HttpMethod.Get
                ? FakeHandler.Json($$"""
                    [{"id":1,"version":1,"fileName":"Mill.json","sizeBytes":{{size}},"uploadedAt":"2030-01-01T00:00:00Z"},
                     {"id":2,"version":2,"fileName":"Light.json","sizeBytes":3,"uploadedAt":"2030-01-01T00:00:00Z"}]
                    """)
                : isDown ? FakeHandler.Error((int)HttpStatusCode.BadGateway) : null;
        await desk.PlayAsync(() => size = new FileInfo(desk.Files.Stats(mill, "me", desk.Played)).Length);
        var before = desk.Uploads.Count;
        isDown = false;

        await desk.Work.SendAsync();

        Assert.Empty(desk.Outbox.Saves);
        Assert.Equal(before, desk.Uploads.Count);
    }

    [Fact]
    public async Task Opened_again_before_the_end_the_worlds_of_both_sessions_are_read()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, light) = (World(desk, "Mill"), World(desk, "Light"));
        await desk.OpenAsync();
        desk.Files.Stats(mill, "me", desk.Played);
        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            await desk.TickAsync();
        }

        await desk.PlayAsync(() => desk.Files.Stats(light, "me", desk.Played));

        Assert.Equal(2, desk.Uploads.Count);
    }

    [Fact]
    public async Task A_chosen_save_is_never_taken_for_Minecraft()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var file = desk.Files.Write("some.sav", "progress");

        var answer = await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, file));

        Assert.Equal(SaveAnswer.NotAllowed, answer);
        Assert.Null(desk.Game.SaveChoice);
    }

    [Fact]
    public async Task A_removed_game_keeps_its_copies()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        await desk.PlayAsync(() => Touch(desk, mill));

        desk.Work.Forget(desk.Game.Id);
        desk.Work.Clear();

        var copy = Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
        Assert.False(copy.IsMissing);
        using var zip = ZipFile.OpenRead(Path.Combine(copy.Copy.Folder, copy.Copy.FileName));
        Assert.Contains(zip.Entries, entry => entry.FullName == "Mill/level.dat");
    }
}
