using System.Text.Json;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Criteria 108 to 115 of the plan of the work in the background.</summary>
public sealed class BackgroundWorkTests
{
    private static HttpResponseMessage Offline() => throw new HttpRequestException("No connection.");

    private static int Minutes(SentRequest request) => JsonDocument.Parse(request.Body).RootElement.GetProperty("minutes").GetInt32();

    private static void AssertNothingPending(BackgroundDesk desk)
    {
        Assert.Equal(0, desk.Work.PendingCount);
        Assert.Empty(Copies(desk));
    }

    private static string[] Copies(BackgroundDesk desk)
    {
        var folder = desk.Data.Folder.FilePath("saves-pending");
        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    [Fact]
    public async Task Opening_and_closing_a_game_sends_the_hours_and_the_save_once()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => request.Method == HttpMethod.Put ? BackgroundDesk.Sent((1, 50)) : BackgroundDesk.Sent((2, 100));
        var start = desk.Clock.GetUtcNow() + TimeSpan.FromSeconds(5);

        await desk.OpenAsync();
        Assert.Equal(desk.Game.Id, Assert.Single(desk.Work.Playing).Game);
        await desk.PlayAsync(120);
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();

        var last = desk.Sessions[^1];
        Assert.Equal(2, Minutes(last));
        Assert.Single(desk.Sessions.Select(request => request.Path).Distinct());
        Assert.Contains("progress", Assert.Single(desk.Uploads).Body);
        Assert.Contains("slot.sav", desk.Uploads[0].Body);
        Assert.DoesNotContain(desk.SavePath(""), desk.Uploads[0].Body);
        var summary = Assert.Single(desk.Summaries);
        Assert.Equal((desk.Game.Id, 2, 2, 150), (summary.Game, summary.Minutes, summary.Achievements.Count, summary.Xp));
        Assert.Equal((start, 2), (desk.Game.LastSession!.StartedAt, desk.Game.LastSession.Minutes));
        Assert.Equal(new SaveChoice(SaveChoiceKind.File, desk.SavePath("slot.sav")), desk.Game.SaveChoice);
        Assert.Empty(desk.Work.Playing);
        AssertNothingPending(desk);
    }

    [Fact]
    public async Task Something_accepted_by_the_site_is_told_once()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var told = 0;
        desk.Work.Delivered += () => told++;
        desk.Site = _ => BackgroundDesk.Sent();

        await desk.OpenAsync();
        await desk.PlayAsync(120);
        await desk.CloseAsync();
        await desk.Work.SendAsync();

        Assert.Equal(1, told);
    }

    [Fact]
    public async Task A_session_under_a_minute_is_not_sent_but_its_save_is()
    {
        using var desk = await BackgroundDesk.CreateAsync();

        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();

        Assert.Empty(desk.Sessions);
        Assert.Single(desk.Uploads);
    }

    [Fact]
    public async Task A_long_session_is_sent_every_5_minutes()
    {
        using var desk = await BackgroundDesk.CreateAsync();

        await desk.OpenAsync();
        for (var i = 0; i < 11 * 60; i += 5)
        {
            await desk.TickAsync();
            // Each sending ends before the next look, so that it takes the minutes of its moment.
            await TestWait.Until(() => !desk.Work.IsBusy);
        }

        Assert.Equal([4, 9], desk.Sessions.Select(Minutes));
    }

    [Fact]
    public async Task Without_connection_everything_waits_and_goes_once_after_a_restart()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Offline();
        await desk.OpenAsync();
        await desk.PlayAsync(180);
        desk.WriteSave("slot.sav", "at the close");
        await desk.CloseAsync();
        desk.WriteSave("slot.sav", "changed later, outside a game");
        Assert.Equal(2, desk.Work.PendingCount);
        var sessionPath = desk.Sessions[0].Path;
        var tried = (desk.Sessions.Count, desk.Uploads.Count);

        desk.Site = null;
        desk.Start();
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Equal(sessionPath, desk.Sessions[^1].Path);
        Assert.Equal(3, Minutes(desk.Sessions[^1]));
        Assert.Equal(tried.Item1 + 1, desk.Sessions.Count);
        Assert.Contains("at the close", Assert.Single(desk.Uploads.Skip(tried.Item2)).Body);
        AssertNothingPending(desk);
    }

    [Fact]
    public async Task Open_sessions_close_with_the_saved_minutes_when_the_app_starts()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(125);
        desk.Programs.Running = [];
        desk.Clock.Advance(TimeSpan.FromHours(3));

        desk.Start();
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Equal(2, Minutes(desk.Sessions[^1]));
        AssertNothingPending(desk);
    }

    [Fact]
    public async Task The_time_in_pause_does_not_count_and_no_save_is_read()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("slot.sav", "progress");

        desk.Work.Pause();
        await desk.IdleAsync();
        await desk.PlayAsync(600);

        Assert.True(desk.Work.IsPaused);
        Assert.Empty(desk.Work.Playing);
        Assert.Equal(1, Minutes(Assert.Single(desk.Sessions)));
        Assert.Empty(desk.Uploads);
        desk.Work.Resume();
        await desk.TickAsync();
        Assert.Equal(0, Assert.Single(desk.Work.Playing).Minutes);
    }

    [Fact]
    public async Task In_doubt_it_asks_once_and_sends_nothing_until_answered()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        for (var round = 0; round < 2; round++)
        {
            await desk.OpenAsync();
            desk.WriteSave("a.sav", $"a{round}");
            desk.WriteSave("b.sav", $"bb{round}");
            await desk.CloseAsync();
        }

        Assert.Empty(desk.Uploads);
        Assert.Equal(desk.Game.Id, Assert.Single(desk.Asked));
        var question = Assert.Single(desk.Work.Questions);
        Assert.Equal(2, question.Candidates.Count);

        var answer = await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("a.sav")));
        await desk.IdleAsync();

        Assert.Equal(SaveAnswer.Kept, answer);
        Assert.Contains("a1", Assert.Single(desk.Uploads).Body);
        Assert.Empty(desk.Work.Questions);
    }

    [Fact]
    public async Task A_game_without_saves_stays_so_and_the_answer_can_change()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.None, null));
        await desk.OpenAsync();
        desk.WriteSave("a.sav", "data");
        await desk.CloseAsync();
        Assert.Empty(desk.Uploads);

        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("a.sav")));
        await desk.IdleAsync();

        Assert.Single(desk.Uploads);
    }

    [Fact]
    public async Task A_file_that_cannot_be_a_save_is_not_accepted()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.WriteSave("a.png", "data");
        desk.WriteSave("b.sav", "MZ program");

        Assert.Equal(SaveAnswer.NotAllowed, await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("a.png"))));
        Assert.Equal(SaveAnswer.NotAllowed, await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("b.sav"))));
        Assert.Equal(SaveAnswer.Unreadable, await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("none.sav"))));
        Assert.Null(desk.Game.SaveChoice);
        Assert.Empty(desk.Uploads);
    }

    [Fact]
    public async Task The_same_content_is_not_sent_twice()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        for (var round = 0; round < 2; round++)
        {
            await desk.OpenAsync();
            desk.WriteSave("slot.sav", "same");
            File.SetLastWriteTimeUtc(desk.SavePath("slot.sav"), DateTime.UtcNow.AddMinutes(round));
            await desk.CloseAsync();
        }

        Assert.Single(desk.Uploads);
    }

    [Theory]
    [InlineData(400, "save_type")]
    [InlineData(400, "save_empty")]
    [InlineData(409, "save_other_game")]
    [InlineData(409, "storage_full")]
    [InlineData(413, "save_too_large")]
    public async Task A_refused_save_leaves_the_queue_and_says_why(int status, string code)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => request.Method == HttpMethod.Post ? FakeHandler.Error(status, code) : null;

        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();

        Assert.Equal(code, desk.Game.SaveRefusal);
        Assert.Single(desk.Uploads);
        Assert.Single(desk.Summaries);
        AssertNothingPending(desk);
    }

    [Theory]
    [InlineData(400, "session_invalid")]
    [InlineData(404, "game_not_found")]
    public async Task A_refused_session_leaves_the_queue_and_says_why(int status, string code)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => FakeHandler.Error(status, code);

        await desk.OpenAsync();
        await desk.PlayAsync(60);
        await desk.CloseAsync();

        Assert.Equal(code, desk.Game.SessionRefusal);
        Assert.Empty(desk.Summaries);
        AssertNothingPending(desk);
    }

    [Fact]
    public async Task A_save_that_arrived_without_an_answer_is_not_sent_again()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => request.Method == HttpMethod.Post ? throw new IOException("The answer was lost.") : null;
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();
        var uploadedAt = desk.Clock.GetUtcNow().AddSeconds(1).ToString("O");
        desk.Site = request => request.Method == HttpMethod.Get
            ? FakeHandler.Json($$"""[{"version":1,"fileName":"slot.sav","sizeBytes":8,"uploadedAt":"{{uploadedAt}}"}]""")
            : null;

        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Single(desk.Uploads);
        AssertNothingPending(desk);
        Assert.NotNull(desk.Game.SaveHash);
    }

    [Fact]
    public async Task What_waited_from_another_link_is_only_sent_when_the_person_says_so()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => FakeHandler.Error(401);
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();
        Assert.True(desk.Lost > 0);
        desk.Work.Hold();
        var tried = desk.Library.Handler.Requests.Count;
        desk.Site = null;
        await desk.Library.DeviceKey!.SaveAsync(FakeLibrary.Key);
        desk.Start();

        await desk.Work.SendAsync();
        await desk.IdleAsync();
        Assert.Equal(tried, desk.Library.Handler.Requests.Count);
        Assert.Equal(2, desk.Work.HeldCount);

        await desk.Work.SendHeldAsync();
        await desk.IdleAsync();

        Assert.Equal(0, desk.Work.HeldCount);
        AssertNothingPending(desk);
        Assert.Single(desk.Summaries);
    }

    [Fact]
    public async Task What_waited_from_another_link_can_be_deleted()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Offline();
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();
        desk.Work.Hold();

        desk.Work.DeleteHeld();

        Assert.Equal(0, desk.Work.HeldCount);
        AssertNothingPending(desk);
    }

    [Fact]
    public async Task Clearing_deletes_the_queue_and_the_copies()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Offline();
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();
        Assert.Single(Copies(desk));

        desk.Work.Clear();

        AssertNothingPending(desk);
    }

    [Fact]
    public async Task The_copies_are_only_for_the_owner()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix modes.");
            return;
        }

        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Offline();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "progress");
        await desk.CloseAsync();

        var copy = Assert.Single(Copies(desk));

        Assert.DoesNotContain("slot", Path.GetFileName(copy));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(copy));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(Path.GetDirectoryName(copy)!));
    }

    [Fact]
    public async Task Copies_without_owner_are_deleted_and_a_broken_queue_is_set_aside_at_start()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        Directory.CreateDirectory(desk.Data.Folder.FilePath("saves-pending"));
        File.WriteAllText(Path.Combine(desk.Data.Folder.FilePath("saves-pending"), "orphan"), "old");
        File.WriteAllText(desk.Data.Folder.FilePath("outbox.json"), "{");

        desk.Start();

        Assert.Empty(Copies(desk));
        Assert.True(File.Exists(desk.Data.Folder.FilePath("outbox.json.bad")));
    }

    [Fact]
    public async Task A_refused_session_is_not_queued_again_while_the_game_stays_open()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => FakeHandler.Error(400, "session_invalid");

        await desk.OpenAsync();
        await desk.PlayAsync(12 * 60);
        await desk.IdleAsync();

        Assert.Single(desk.Sessions);
        Assert.Equal(0, desk.Work.PendingCount);
    }

    [Fact]
    public async Task A_game_opened_again_before_its_save_was_read_keeps_what_changed()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "first");
        desk.Programs.Running = [];
        await desk.PlayAsync(15);

        await desk.OpenAsync();
        await desk.CloseAsync();

        Assert.Contains("first", Assert.Single(desk.Uploads).Body);
    }

    [Fact]
    public async Task A_file_chosen_while_the_game_is_open_goes_when_it_closes()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.WriteSave("chosen.dat", "kept");
        await desk.OpenAsync();

        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("chosen.dat")));
        await desk.PlayAsync(10);
        Assert.Empty(desk.Uploads);
        await desk.CloseAsync();

        Assert.Contains("kept", Assert.Single(desk.Uploads).Body);
    }

    [Fact]
    public async Task A_file_chosen_while_the_save_is_being_read_is_the_one_that_goes()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        // The chosen files are outside the folders of the game.
        desk.Folders.Folders.Clear();
        desk.WriteSave("slot1.dat", "the chosen one");
        desk.WriteSave("slot2.dat", "another");
        File.SetLastWriteTimeUtc(desk.SavePath("slot2.dat"), DateTime.UtcNow.AddMinutes(1));
        await desk.OpenAsync();
        desk.Programs.Running = [];
        await desk.PlayAsync(15);

        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("slot1.dat")));
        await desk.IdleAsync();

        Assert.Contains("the chosen one", Assert.Single(desk.Uploads).Body);
    }

    [Fact]
    public async Task Nothing_is_noted_with_paths_or_names()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => Offline();
        await desk.OpenAsync();
        await desk.PlayAsync(60);
        desk.WriteSave("secretname.sav", "progress");
        await desk.CloseAsync();

        Assert.DoesNotContain(desk.Log.Entries, entry => (entry.Where + entry.Error).Contains("secretname")
            || (entry.Where + entry.Error).Contains(desk.SavePath("")));
    }
}
