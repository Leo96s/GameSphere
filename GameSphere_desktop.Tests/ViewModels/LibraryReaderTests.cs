using Avalonia.Headless.XUnit;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the screens read of the account, through the session.</summary>
[Collection(nameof(TestDesk))]
public sealed class LibraryReaderTests
{
    private const string Cover = "/library/1/cover/0f8fad5bd9cb469fa165708677289501";

    private static async Task<TestDesk> StartedAsync(Action<FakeSite>? prepare = null, TemporaryData? data = null)
    {
        var desk = new TestDesk(data);
        desk.Server.Site.Games.Add(FakeSite.Game(1, coverUrl: Cover));
        prepare?.Invoke(desk.Server.Site);
        await desk.Session.StartAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        return desk;
    }

    private static int Count(TestDesk desk, string what) => desk.Server.Site.Asked.Count(asked => asked == what);

    [AvaloniaFact]
    public async Task Opening_the_app_reads_every_page()
    {
        using var desk = await StartedAsync(site => site.Games.AddRange(Enumerable.Range(2, 59).Select(id => FakeSite.Game(id))));

        var library = desk.Session.Library.Library!;
        Assert.Equal((60, "Rita", 100L), (library.Games.Count, library.Account!.FirstName, library.Progress.Xp));
        Assert.Single(library.Medals);
        Assert.Single(library.General);
        Assert.Equal((1, 1, 0), (Count(desk, "page 1"), Count(desk, "page 2"), Count(desk, "page 3")));
        Assert.Null(desk.Session.Library.Failure);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_last_one_read_is_shown_with_its_date_and_it_is_read_when_it_is_back()
    {
        using var data = new TemporaryData();
        DateTimeOffset readAt;
        using (var first = await StartedAsync(data: data))
        {
            readAt = first.Session.Library.Library!.ReadAt;
        }

        var isOnline = false;
        using var desk = await StartedAsync(
            site => site.Before = _ => isOnline ? Task.CompletedTask : Task.FromException(new ApiException(ApiFailure.Offline)), data);

        Assert.Equal((readAt, ApiFailure.Offline), (desk.Session.Library.Library!.ReadAt, desk.Session.Library.Failure!.Value));
        isOnline = true;
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        await TestDesk.Until(() => desk.Session.Library.Failure is null);
    }

    [AvaloniaFact]
    public async Task Asking_twice_is_one_read_and_something_added_meanwhile_reads_once_more()
    {
        using var desk = await StartedAsync();
        var held = new TaskCompletionSource();
        desk.Server.Site.Before = what => what == "progress" ? held.Task : Task.CompletedTask;
        desk.Server.Site.Asked.Clear();

        var first = desk.Session.Library.RefreshAsync();
        var second = desk.Session.Library.RefreshAsync();
        Assert.Same(first, second);
        await TestDesk.Until(() => Count(desk, "progress") == 1);
        desk.Server.Site.Xp = 200;
        desk.Finder.Games.Add(TestDesk.Game("Celeste"));
        desk.Library.Known("Celeste", 5);
        await desk.Session.SearchAsync();
        held.SetResult();
        await first;

        Assert.Equal(2, Count(desk, "page 1"));
        Assert.Equal(200, desk.Session.Library.Library!.Progress.Xp);
    }

    [AvaloniaFact]
    public async Task The_page_of_a_game_is_read_and_kept()
    {
        using var desk = await StartedAsync();

        await desk.Session.Library.OpenAsync(1);

        var page = desk.Session.Library.Game!;
        Assert.Equal((1, 2, "slot.sav"), (page.Game.Id, page.Achievements.Total, page.Saves[0].FileName));
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
        desk.Session.Library.Close();
        Assert.Null(desk.Session.Library.Game);
        await desk.Session.Library.OpenAsync(1);
        Assert.Equal((1, ApiFailure.Offline), (desk.Session.Library.Game!.Game.Id, desk.Session.Library.GameFailure!.Value));
    }

    [AvaloniaFact]
    public async Task A_cover_of_the_person_is_read_once()
    {
        using var desk = await StartedAsync();
        var game = desk.Session.Library.Library!.Games[0];

        var path = await desk.Session.Library.CoverAsync(game);

        Assert.Equal(path, await desk.Session.Library.CoverAsync(game));
        Assert.True(File.Exists(path));
        Assert.Equal(1, Count(desk, $"cover {Cover}"));
    }

    [AvaloniaFact]
    public async Task Unlinking_deletes_the_copy_and_a_read_on_the_way_does_not_bring_it_back()
    {
        using var desk = await StartedAsync();
        var held = new TaskCompletionSource();
        desk.Server.Site.Before = what => what == "progress" ? held.Task : Task.CompletedTask;
        var reading = desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => Count(desk, "progress") == 2);

        await desk.Session.UnlinkAsync();
        held.SetResult();
        await reading;

        Assert.Null(desk.Session.Library.Library);
        Assert.False(Directory.Exists(desk.Data.Folder.FilePath("library-cache")));
    }

    [AvaloniaFact]
    public async Task A_site_that_refuses_the_pc_takes_the_copy_with_it()
    {
        using var desk = await StartedAsync();
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Unauthorized));

        await desk.Session.Library.RefreshAsync();

        Assert.False(desk.Session.IsLinked);
        Assert.Null(desk.Session.Library.Library);
        Assert.False(Directory.Exists(desk.Data.Folder.FilePath("library-cache")));
    }

    [AvaloniaFact]
    public async Task A_pc_that_is_not_linked_has_no_copy_of_an_account()
    {
        using var data = new TemporaryData();
        (await StartedAsync(data: data)).Dispose();

        using var desk = new TestDesk(data, isLinked: false);
        await desk.Session.StartAsync();

        Assert.False(Directory.Exists(data.Folder.FilePath("library-cache")));
    }
}
