using System.Net;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Written from the contract, B3, C and D3: the right measure and the right copy.</summary>
public sealed class MinecraftWorkIndependentTests
{
    private static string World(MinecraftDesk desk, string folder, string? name = null, long seed = 1) =>
        desk.Files.World(".minecraft", folder, name ?? folder, seed);

    private static void Big(string world)
    {
        var content = new byte[2_000_000];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(Path.Combine(world, "region.mca"), content);
    }

    private static void Touch(MinecraftDesk desk, string world) =>
        File.SetLastWriteTimeUtc(Path.Combine(world, "level.dat"), desk.Played);

    [Fact]
    public async Task Opening_the_game_again_stops_the_copy_and_it_is_made_after_the_next_close()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        Big(mill);
        await desk.PlayAsync(() => Touch(desk, mill));
        using var held = new ManualResetEventSlim();
        using var reached = new ManualResetEventSlim();
        var isHolding = true;
        desk.Copies.Changed += () =>
        {
            if (isHolding && desk.Copies.Progress is { Percent: > 0 })
            {
                isHolding = false;
                reached.Set();
                held.Wait(TimeSpan.FromSeconds(10));
            }
        };
        await desk.PlayAsyncUntil(() => Touch(desk, mill), () => reached.IsSet);

        await desk.OpenAsync();
        held.Set();
        await desk.Copies.Idle;

        var subject = Assert.Single(desk.Copies.Subjects);
        Assert.Equal((CopyWait.Cancelled, 1), (subject.Waiting, subject.Copies.Count));
        Assert.Single(Directory.GetFiles(desk.Copies.Folder));

        // Closed without any world change, as after playing on a server.
        for (var i = 0; i < 18; i++)
        {
            await desk.TickAsync();
        }

        await desk.CloseAsync();
        await desk.Copies.Idle;

        subject = Assert.Single(desk.Copies.Subjects);
        Assert.Equal((null, 2), (subject.Waiting, subject.Copies.Count));
    }

    [Fact]
    public async Task Two_worlds_of_the_same_name_have_their_own_copies_and_places_in_the_queue()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (one, two) = (World(desk, "a", "Same", 1), World(desk, "b", "Same", 2));
        desk.Site = request => request.Path.EndsWith("/saves") ? FakeHandler.Error((int)HttpStatusCode.ServiceUnavailable) : null;

        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(one, "me", desk.Played);
            desk.Files.Stats(two, "me", desk.Played);
        });

        Assert.Equal(2, desk.Outbox.Saves.Count);
        Assert.Equal(2, desk.Copies.Subjects.Select(subject => subject.Subject).Distinct().Count());
        Assert.Equal(2, Directory.GetFiles(desk.Copies.Folder).Length);
    }

    [Fact]
    public async Task The_report_waits_for_every_world()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var (mill, light) = (World(desk, "Mill"), World(desk, "Light"));
        var uploads = 0;
        var isDown = true;
        desk.Site = request => request.Method == HttpMethod.Post && request.Path.EndsWith("/saves") && uploads++ > 0 && isDown
            ? FakeHandler.Error((int)HttpStatusCode.ServiceUnavailable)
            : null;

        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "me", desk.Played);
            desk.Files.Stats(light, "me", desk.Played);
        });
        Assert.Single(desk.Outbox.Saves);
        Assert.Empty(desk.Summaries);

        isDown = false;
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Single(desk.Summaries);
    }

    [Fact]
    public async Task Two_instances_open_at_once_count_the_time_once()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var other = desk.Files.At(".local/share/ModrinthApp/profiles/Fabric");
        Directory.CreateDirectory(other);
        desk.Programs.Running =
        [
            new RunningProgram(1, "/usr/bin/java", ["--gameDir", desk.Files.At(".minecraft")]),
            new RunningProgram(2, "/usr/bin/java", ["--gameDir=" + other]),
        ];

        for (var i = 0; i < 25; i++)
        {
            await desk.TickAsync();
        }

        await desk.CloseAsync();

        Assert.Single(desk.Summaries);
        Assert.Equal(2, desk.Game.LastSession!.Minutes);
    }

    [Fact]
    public async Task A_question_about_a_world_that_was_deleted_does_not_stay_for_ever()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "a", desk.Played);
            desk.Files.Stats(mill, "b", desk.Played);
        });
        var question = desk.Work.PlayerQuestion!;
        Directory.Delete(mill, recursive: true);

        var answer = await desk.Work.AnswerPlayerAsync(question.Game, "a");
        await desk.PlayAsync(() => { });

        Assert.True(desk.Work.PlayerQuestion is null, $"Still asked about the deleted world; the answer was {answer}.");
    }

    [Fact]
    public async Task Linked_again_the_players_stay_and_what_was_sent_is_forgotten()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "a", desk.Played);
            desk.Files.Stats(mill, "b", desk.Played);
        });
        Assert.Equal(PlayerAnswer.Kept, await desk.Work.AnswerPlayerAsync(desk.Game.Id, "a"));
        await desk.Work.SendAsync();
        await desk.IdleAsync();
        Assert.Single(desk.Game.WorldHashes!);

        desk.Work.Clear();
        desk.State.ForgetLibrary();

        Assert.Null(desk.Game.WorldHashes);
        Assert.Equal(["a"], desk.Game.Players!);
        Assert.Single(Assert.Single(desk.Copies.Subjects).Copies);
    }

    [Fact]
    public async Task Names_of_players_are_never_sent()
    {
        using var desk = await MinecraftDesk.CreateAsync();
        var mill = World(desk, "Mill");
        desk.Files.Write(".minecraft/usercache.json", """[{"name":"Rita","uuid":"aaaa-1"},{"name":"Guest","uuid":"bbbb-2"}]""");
        await desk.PlayAsync(() =>
        {
            desk.Files.Stats(mill, "aaaa-1", desk.Played);
            desk.Files.Stats(mill, "bbbb-2", desk.Played);
        });
        await desk.Work.AnswerPlayerAsync(desk.Game.Id, "aaaa-1");
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.NotEmpty(desk.Uploads);
        Assert.DoesNotContain(desk.Library.Handler.Requests, request =>
            (request.Path + request.Body).Contains("Rita") || (request.Path + request.Body).Contains("Guest")
            || (request.Path + request.Body).Contains("aaaa-1") || (request.Path + request.Body).Contains("bbbb-2"));
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Where.Contains("Mill") || entry.Where.Contains("Rita"));
    }
}

internal static class MinecraftDeskIndependent
{
    /// <summary>A session that ends without waiting for the copy, until something happens.</summary>
    public static async Task PlayAsyncUntil(this MinecraftDesk desk, Action play, Func<bool> isThere)
    {
        await desk.OpenAsync();
        play();
        for (var i = 0; i < 18; i++)
        {
            await desk.TickAsync();
        }

        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            await desk.TickAsync();
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!isThere())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "The copy did not start.");
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }
}
