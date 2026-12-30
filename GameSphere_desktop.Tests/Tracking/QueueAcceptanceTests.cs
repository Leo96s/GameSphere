using System.Text.Json;
using System.Text.Json.Nodes;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Criteria 108, 109 and 111 to 115: what is counted and what is sent, seen from the site.</summary>
public sealed class QueueAcceptanceTests
{
    private static HttpResponseMessage Refused() => throw new HttpRequestException(HttpRequestError.ConnectionError);

    private static int Minutes(SentRequest request) => JsonDocument.Parse(request.Body).RootElement.GetProperty("minutes").GetInt32();

    private static string Session(SentRequest request) => request.Path[(request.Path.LastIndexOf('/') + 1)..];

    private static HttpResponseMessage Versions(BackgroundDesk desk, string name, int size) => FakeHandler.Json(
        $$"""[{"version":1,"fileName":"{{name}}","sizeBytes":{{size}},"uploadedAt":"{{desk.Clock.GetUtcNow().AddSeconds(1):O}}"}]""");

    /// <summary>Adds another game to the library, and gives its number there.</summary>
    private static async Task<string> AddSecondGameAsync(BackgroundDesk desk)
    {
        desk.Library.Known("Hades", 6);
        desk.State.Merge([new FoundGame("Hades", GameStore.Steam, "/games/hades", 1145360, null, false)]);
        await desk.Library.Importer(desk.State, desk.Log).RunAsync(TestContext.Current.CancellationToken);
        desk.State.Save();
        desk.Start();
        return desk.State.Games[1].GameId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task SendAsync(BackgroundDesk desk)
    {
        await desk.Work.SendAsync();
        await desk.IdleAsync();
    }

    private static async Task PlayAndSaveAsync(BackgroundDesk desk, string content, string name = "slot.sav")
    {
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave(name, content);
        await desk.CloseAsync();
    }

    // Criterion 112: the answer is lost, the next try has no connection, and only then the server answers.
    [Theory]
    [InlineData("offline")]
    [InlineData("limited")]
    public async Task A_save_that_arrived_is_not_sent_again_when_the_check_fails_once(string failure)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        // On a slow machine the clock of the test can reach the next try by itself, and that one has no connection either.
        desk.Site = request => request.Method == HttpMethod.Post ? throw new IOException("The answer was lost.")
            : request.Method == HttpMethod.Get ? Refused() : null;
        await PlayAndSaveAsync(desk, "progress");
        Assert.Single(desk.Uploads);

        desk.Site = _ => failure == "offline" ? Refused() : FakeHandler.Error(429, retryAfter: "1");
        await SendAsync(desk);

        desk.Site = request => request.Method == HttpMethod.Get ? Versions(desk, "slot.sav", 8) : null;
        await SendAsync(desk);

        Assert.Single(desk.Uploads);
        Assert.Equal(0, desk.Work.PendingCount);
    }

    // Criterion 108.
    [Fact]
    public async Task A_session_whose_answer_was_lost_is_sent_again_with_the_same_key_after_a_restart()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => throw new IOException("The answer was lost.");
        await desk.OpenAsync();
        await desk.PlayAsync(120);
        await desk.CloseAsync();
        var before = desk.Sessions.Count;

        desk.Site = null;
        desk.Start();
        await SendAsync(desk);
        await SendAsync(desk);

        Assert.Equal(before + 1, desk.Sessions.Count);
        Assert.Single(desk.Sessions.Select(Session).Distinct());
        Assert.Single(desk.Sessions.Select(Minutes).Distinct());
    }

    // Criterion 108: the app ends in the middle of the game, and the same time is never in two sessions.
    [Fact]
    public async Task A_restart_in_the_middle_of_a_game_does_not_count_the_time_twice()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(600);

        desk.Start();
        await desk.PlayAsync(600);
        await desk.CloseAsync();
        await SendAsync(desk);

        var last = desk.Sessions.GroupBy(Session).Select(group => group.Max(Minutes)).ToList();
        Assert.Equal(2, last.Count);
        Assert.InRange(last.Sum(), 19, 20);
        Assert.Equal(0, desk.Work.PendingCount);
    }

    // Criterion 109.
    [Fact]
    public async Task An_hour_asleep_in_the_middle_of_a_game_does_not_count()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(300);
        await desk.TickAsync(3600);
        await desk.PlayAsync(300);
        await desk.CloseAsync();

        Assert.Equal(10, Minutes(desk.Sessions[^1]));
        Assert.Single(desk.Sessions.Select(Session).Distinct());
    }

    [Fact]
    public async Task Two_games_open_at_once_each_have_their_own_whole_time()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var hades = await AddSecondGameAsync(desk);
        RunningProgram[] both =
        [
            new(1, "/games/celeste/Celeste", []), new(2, "/games/celeste/other", []), new(3, "/games/hades/Hades", []),
        ];
        desk.Programs.Running = both;
        await desk.PlayAsync(305);
        desk.Programs.Running = [both[2]];
        await desk.PlayAsync(300);
        await desk.CloseAsync();

        var sent = desk.Sessions.GroupBy(Session).Select(group => (Game: group.First().Path.Split('/')[3], Minutes: group.Max(Minutes))).ToList();
        Assert.Equal(2, sent.Count);
        Assert.Equal(5, sent.Single(session => session.Game != hades).Minutes);
        Assert.Equal(10, sent.Single(session => session.Game == hades).Minutes);
    }

    // Criterion 112: the version of the last close, as it was then.
    [Fact]
    public async Task After_two_closes_without_connection_only_the_last_save_goes_as_it_was_at_the_close()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Refused();
        await PlayAndSaveAsync(desk, "first-version");
        await PlayAndSaveAsync(desk, "second-version-kept");
        desk.WriteSave("slot.sav", "written-after-the-close-by-someone");

        desk.Site = null;
        desk.Start();
        await SendAsync(desk);

        var delivered = desk.Uploads.Where(upload => upload.Body.Contains("second-version-kept")).ToList();
        Assert.NotEmpty(delivered);
        Assert.DoesNotContain("written-after-the-close", delivered[^1].Body);
        Assert.DoesNotContain("first-version", delivered[^1].Body);
        Assert.Equal(0, desk.Work.PendingCount);
    }

    [Fact]
    public async Task What_the_game_writes_right_after_closing_is_in_the_save()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "half");
        desk.Programs.Running = [];
        await desk.PlayAsync(15);
        for (var second = 0; second < 6; second++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.Empty(desk.Uploads);
        desk.WriteSave("slot.sav", "whole-and-final");
        await desk.IdleAsync();

        Assert.Contains("whole-and-final", Assert.Single(desk.Uploads).Body);
    }

    [Fact]
    public async Task A_save_that_never_stops_changing_is_not_sent()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "x");
        desk.Programs.Running = [];
        await desk.PlayAsync(15);
        var length = 1;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (desk.Work.IsBusy)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The work did not end.");
            desk.WriteSave("slot.sav", new string('x', ++length));
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.Empty(desk.Uploads);
        Assert.Null(desk.Game.SaveChoice);
    }

    // Criterion 114.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unlinking_while_the_save_is_being_read_never_sends_it_by_itself(bool isUnlinkedHere)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(120);
        desk.Site = _ => Refused();
        desk.WriteSave("slot.sav", "of-the-first-account");
        desk.Programs.Running = [];
        await desk.PlayAsync(15);

        if (isUnlinkedHere)
        {
            desk.Work.Clear();
        }
        else
        {
            desk.Work.Hold();
        }

        await desk.IdleAsync();
        var tried = desk.Library.Handler.Requests.Count;
        desk.Site = null;
        using var link = new CancellationTokenSource();
        desk.Work.Activate(link.Token);
        await SendAsync(desk);

        Assert.Equal(tried, desk.Library.Handler.Requests.Count);
        Assert.Equal(isUnlinkedHere ? 0 : 2, desk.Work.HeldCount);
        Assert.Equal(isUnlinkedHere ? 0 : 2, desk.Work.PendingCount);
    }

    [Fact]
    public async Task What_is_played_after_a_new_link_goes_and_what_was_held_stays()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Refused();
        await desk.OpenAsync();
        await desk.PlayAsync(120);
        await desk.CloseAsync();
        desk.Work.Hold();
        var held = Assert.Single(desk.Outbox.Sessions).Key.ToString();
        desk.Start();
        desk.Site = null;
        var tried = desk.Sessions.Count;

        await desk.OpenAsync();
        await desk.PlayAsync(180);
        await desk.CloseAsync();
        await SendAsync(desk);

        Assert.DoesNotContain(desk.Sessions.Skip(tried), request => Session(request) == held);
        Assert.NotEmpty(desk.Sessions.Skip(tried));
        Assert.Equal(1, desk.Work.HeldCount);
    }

    // Criterion 113.
    [Fact]
    public async Task A_refused_item_does_not_stop_the_items_of_other_games()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var hades = await AddSecondGameAsync(desk);
        var first = desk.State.Games[0].Id;
        var (refused, fine) = (Guid.NewGuid(), Guid.NewGuid());
        var start = desk.Clock.GetUtcNow();
        desk.Outbox.Record(refused, first, start, 3, isOpen: false);
        desk.Outbox.Record(fine, desk.State.Games[1].Id, start, 4, isOpen: false);
        desk.Outbox.QueueSave(first, "a.sav", "refused-save"u8.ToArray(), start, null, null);
        desk.Outbox.QueueSave(desk.State.Games[1].Id, "b.sav", "fine-save"u8.ToArray(), start, null, null);
        desk.Site = request => !request.Path.Contains($"/{hades}/") ? FakeHandler.Error(400, request.Method == HttpMethod.Put ? "session_invalid" : "save_type") : null;

        await SendAsync(desk);

        Assert.Contains(desk.Sessions, request => request.Path.Contains($"/{hades}/"));
        Assert.Contains(desk.Uploads, request => request.Path.Contains($"/{hades}/"));
        Assert.Equal(0, desk.Work.PendingCount);
    }

    [Fact]
    public async Task A_skipped_game_takes_its_items_and_copies_out_of_the_queue()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Refused();
        await PlayAndSaveAsync(desk, "progress");
        var tried = desk.Uploads.Count;
        var path = desk.Data.Folder.FilePath("state.json");
        desk.State.Save();
        var state = JsonNode.Parse(File.ReadAllText(path))!;
        state["games"]![0]!["status"] = "skipped";
        File.WriteAllText(path, state.ToJsonString());
        desk.Start();
        desk.Site = null;

        await SendAsync(desk);

        Assert.Equal(0, desk.Work.PendingCount);
        Assert.Equal(tried, desk.Uploads.Count);
        Assert.Empty(Directory.GetFiles(desk.Data.Folder.FilePath("saves-pending")));
    }

    // Criterion 115.
    [Fact]
    public async Task The_session_and_its_save_give_one_summary_with_all_that_was_won_even_after_a_restart()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Refused();
        await PlayAndSaveAsync(desk, "progress");
        Assert.Empty(desk.Summaries);

        desk.Site = request => BackgroundDesk.Sent(request.Method == HttpMethod.Put ? (1, 10) : (2, 20));
        desk.Start();
        await SendAsync(desk);
        await SendAsync(desk);

        var summary = Assert.Single(desk.Summaries);
        Assert.Equal((2, 30), (summary.Achievements.Count, summary.Xp));
    }

    // Criterion 111.
    [Fact]
    public async Task A_second_session_before_the_answer_replaces_the_question_without_asking_again()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        foreach (var round in new[] { "one", "two" })
        {
            await desk.OpenAsync();
            desk.WriteSave(round + "-a.sav", round);
            desk.WriteSave(round + "-b.sav", round);
            await desk.CloseAsync();
        }

        Assert.Single(desk.Asked);
        Assert.Empty(desk.Uploads);
        var question = Assert.Single(desk.Work.Questions);
        Assert.Equal(["two-a.sav", "two-b.sav"], question.Candidates.Select(found => Path.GetFileName(found.Path)).Order());
    }
}
