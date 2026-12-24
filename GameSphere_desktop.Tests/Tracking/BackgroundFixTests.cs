using GameSphere_desktop.Saves;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Cases of criteria 108 to 115 that the review of the work in the background found.</summary>
public sealed class BackgroundFixTests
{
    private static readonly TimeSpan NotBlocked = TimeSpan.FromSeconds(5);

    private static async Task PlayAsync(BackgroundDesk desk, Action play, int seconds = 0)
    {
        await desk.OpenAsync();
        await desk.PlayAsync(seconds);
        play();
        await desk.CloseAsync();
    }

    /// <summary>As a program that keeps the file only for itself.</summary>
    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static void WriteTooBig(string path)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
        file.SetLength(SaveRules.MaxBytes + 1);
    }

    [Fact]
    public async Task While_a_question_waits_nothing_goes_by_itself_and_it_takes_the_new_files()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        await PlayAsync(desk, () =>
        {
            desk.WriteSave("a.sav", "a");
            desk.WriteSave("b.sav", "b");
        });

        await PlayAsync(desk, () => desk.WriteSave("c.sav", "c"));

        Assert.Empty(desk.Uploads);
        Assert.Null(desk.Game.SaveChoice);
        Assert.Single(desk.Asked);
        Assert.Equal(desk.SavePath("c.sav"), Assert.Single(Assert.Single(desk.Work.Questions).Candidates).Path);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_counts_as_possible_so_it_asks()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        FileStream? locked = null;

        await PlayAsync(desk, () =>
        {
            desk.WriteSave("slot.sav", "progress");
            locked = Lock(desk.SavePath("slot.sav"));
        });
        locked!.Dispose();

        Assert.Empty(desk.Uploads);
        Assert.Single(Assert.Single(desk.Work.Questions).Candidates);
    }

    [Fact]
    public async Task One_clear_file_next_to_an_unreadable_one_is_not_sent_by_itself()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        FileStream? locked = null;

        await PlayAsync(desk, () =>
        {
            desk.WriteSave("slot.sav", "progress");
            desk.WriteSave("other.bin", "data");
            locked = Lock(desk.SavePath("other.bin"));
        });
        locked!.Dispose();

        Assert.Empty(desk.Uploads);
        Assert.Equal(2, Assert.Single(desk.Work.Questions).Candidates.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_chosen_save_that_changed_but_cannot_go_is_not_replaced_by_another_slot(bool isTooBig)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.WriteSave("slot1.sav", "one");
        desk.WriteSave("slot2.sav", "two");
        await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.File, desk.SavePath("slot1.sav")));
        await desk.IdleAsync();
        FileStream? locked = null;

        await PlayAsync(desk, () =>
        {
            desk.WriteSave("slot2.sav", "two, changed first");
            File.SetLastWriteTimeUtc(desk.SavePath("slot2.sav"), DateTime.UtcNow.AddMinutes(1));
            if (isTooBig)
            {
                WriteTooBig(desk.SavePath("slot1.sav"));
            }
            else
            {
                desk.WriteSave("slot1.sav", "one, changed last");
            }

            File.SetLastWriteTimeUtc(desk.SavePath("slot1.sav"), DateTime.UtcNow.AddMinutes(2));
            if (!isTooBig)
            {
                locked = Lock(desk.SavePath("slot1.sav"));
            }
        }, 65);
        locked?.Dispose();

        Assert.Single(desk.Uploads);
        Assert.Equal(isTooBig ? SaveFlaw.TooLarge : SaveFlaw.Unreadable, desk.Game.SaveProblem);
        Assert.False(desk.Game.LastSession!.IsSaveUnchanged);
    }

    [Fact]
    public async Task A_slow_reading_of_the_files_does_not_stop_the_looks_and_then_nothing_goes_by_itself()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        using var release = new ManualResetEventSlim();
        var reads = 0;
        desk.Folders.OnRead = () =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                release.Wait(TimeSpan.FromSeconds(10));
            }
        };
        desk.Programs.Running = [new RunningProgram(1, "/steam/reaper", ["reaper", "SteamLaunch", $"AppId={BackgroundDesk.AppId}"])];
        for (var i = 0; i < 14; i++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await desk.Work.TickAsync().WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        }

        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await desk.Work.TickAsync().WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        }

        Assert.Empty(desk.Work.Playing);
        release.Set();
        await desk.Work.Registered.WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        desk.WriteSave("slot.sav", "progress");
        await desk.IdleAsync();

        Assert.Single(desk.Sessions);
        Assert.Empty(desk.Uploads);
        Assert.Null(desk.Game.SaveChoice);
        Assert.Single(Assert.Single(desk.Work.Questions).Candidates);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("unlink")]
    [InlineData("site")]
    [InlineData("close")]
    public async Task Pausing_unlinking_and_closing_the_app_cancel_the_reading_of_the_files(string how)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        using var release = new ManualResetEventSlim();
        using var reading = new ManualResetEventSlim();
        desk.Folders.OnRead = () =>
        {
            reading.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };
        desk.WriteSave("old.sav", "old");
        desk.Programs.Running = [new RunningProgram(1, "/steam/reaper", ["reaper", "SteamLaunch", $"AppId={BackgroundDesk.AppId}"])];
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        await desk.Work.TickAsync().WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        Assert.True(reading.Wait(NotBlocked, TestContext.Current.CancellationToken));
        var registered = desk.Work.Registered;

        Action act = how switch
        {
            "pause" => desk.Work.Pause,
            "unlink" => desk.Work.Clear,
            "site" => desk.Work.Hold,
            _ => desk.Work.Dispose,
        };
        act();
        release.Set();
        await registered.WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        await desk.IdleAsync();

        Assert.Empty(desk.Uploads);
        Assert.Empty(desk.Work.Questions);
    }

    [Fact]
    public async Task Writing_the_copy_keeps_nobody_waiting_and_the_summary_goes_after_the_save_is_queued()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        using var release = new ManualResetEventSlim();
        using var writing = new ManualResetEventSlim();
        desk.WriteCopy = (path, content) =>
        {
            writing.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            File.WriteAllBytes(path, content);
        };
        desk.Start();
        await desk.OpenAsync();
        await desk.PlayAsync(65);
        desk.WriteSave("slot.sav", "progress");
        await CloseUntilAsync(desk, writing);

        var (playing, pending) = await Task.Run(() => (desk.Work.Playing, desk.Work.Pending), TestContext.Current.CancellationToken)
            .WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        await TestWait.Until(() => desk.Sessions.Count > 0 && desk.Work.PendingCount == 0);

        Assert.Empty(playing);
        Assert.Empty(desk.Summaries);
        release.Set();
        await desk.IdleAsync();
        Assert.Single(desk.Uploads);
        Assert.Single(desk.Summaries);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("unlink")]
    public async Task A_copy_that_stops_being_wanted_while_it_is_written_is_deleted(string how)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        using var release = new ManualResetEventSlim();
        using var writing = new ManualResetEventSlim();
        desk.WriteCopy = (path, content) =>
        {
            writing.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            File.WriteAllBytes(path, content);
        };
        desk.Start();
        await desk.OpenAsync();
        desk.WriteSave("slot.sav", "progress");
        await CloseUntilAsync(desk, writing);

        await Task.Run(async () =>
        {
            if (how == "none")
            {
                await desk.Work.AnswerAsync(desk.Game.Id, new SaveChoice(SaveChoiceKind.None, null));
            }
            else
            {
                desk.Work.Clear();
            }
        }, TestContext.Current.CancellationToken).WaitAsync(NotBlocked, TestContext.Current.CancellationToken);
        release.Set();
        await desk.IdleAsync();

        Assert.Empty(desk.Uploads);
        Assert.Equal(0, desk.Work.PendingCount);
        Assert.Empty(Directory.GetFiles(desk.Data.Folder.FilePath("saves-pending")));
    }

    [Fact]
    public async Task A_check_that_finds_the_game_removed_takes_it_out()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = request => request.Method == HttpMethod.Post ? throw new IOException("The answer was lost.") : null;
        await PlayAsync(desk, () => desk.WriteSave("slot.sav", "progress"));

        desk.Site = _ => FakeHandler.Error(404, "game_not_found");
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Equal(0, desk.Work.PendingCount);
        Assert.Equal("game_not_found", desk.Game.SaveRefusal);
    }

    [Fact]
    public async Task A_wait_to_try_again_that_was_cancelled_does_not_stop_the_sending_of_later()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        using var first = new CancellationTokenSource();
        desk.Work.Activate(first.Token);
        desk.Site = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);
        await PlayAsync(desk, () => { }, 65);
        await first.CancelAsync();
        desk.Work.Hold();
        desk.Site = null;
        using var second = new CancellationTokenSource();
        desk.Work.Activate(second.Token);
        var tried = desk.Sessions.Count;

        await desk.OpenAsync();
        await desk.PlayAsync(6 * 60);
        await desk.IdleAsync();

        Assert.True(desk.Sessions.Count > tried);
    }

    [Fact]
    public async Task The_hours_of_the_notice_are_the_ones_of_the_site_also_after_a_restart()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var minutes = desk.Game.Minutes;
        desk.Site = request => request.Method == HttpMethod.Post
            ? throw new HttpRequestException(HttpRequestError.ConnectionError)
            : FakeHandler.Json("""{"unlocked":[{"id":1,"xp":5}],"playTime":{"minutes":600,"selectedSource":"pc","sources":[]}}""");
        await PlayAsync(desk, () => desk.WriteSave("slot.sav", "progress"), 65);

        desk.Site = null;
        desk.Start();
        await desk.Work.SendAsync();
        await desk.IdleAsync();

        Assert.Equal(600, Assert.Single(desk.Summaries).GameMinutes);
        Assert.Equal(minutes, desk.Game.Minutes);
    }

    [Theory]
    [InlineData("""{"unlocked":[]}""", true)]
    [InlineData("""{"unlocked":[],"playTime":{"minutes":null}}""", true)]
    [InlineData("""{"unlocked":[],"playTime":null}""", true)]
    [InlineData("""{"unlocked":[],"playTime":{"minutes":-1}}""", false)]
    public async Task The_hours_of_the_site_are_optional_and_never_negative(string answer, bool isAccepted)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => FakeHandler.Json(answer);

        await PlayAsync(desk, () => { }, 65);

        Assert.Equal(isAccepted ? 0 : 1, desk.Work.PendingCount);
    }

    /// <summary>Closes the game and moves the clock until the copy of its save is being written.</summary>
    private static async Task CloseUntilAsync(BackgroundDesk desk, ManualResetEventSlim writing)
    {
        desk.Programs.Running = [];
        await desk.PlayAsync(15);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!writing.IsSet)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "The copy was never written.");
            // From another thread, because the clock runs what waited for it, and the writing blocks.
            _ = Task.Run(() => desk.Clock.Advance(TimeSpan.FromSeconds(1)), TestContext.Current.CancellationToken);
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }
}

internal static class TestWait
{
    /// <summary>Waits for work in other threads. The limit is only there so that a broken app does not hang the tests.</summary>
    public static async Task Until(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "It did not happen.");
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }
}
