using System.ComponentModel;
using System.Text;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>"Who are you?", with the whole app and a game on a free port.</summary>
[Collection(nameof(TestDesk))]
public sealed class RocketLeagueQuestionIndependentTests
{
    private const string Mine = "Zulmira Inventada";
    private const string Theirs = "Baltasar Inventado";
    private static readonly (string, string, int, int, int)[] Players =
        [(Mine, "Steam|111222333|0", 0, 3, 1), (Theirs, "Epic|fedcba98765432100123456789abcdef|0", 1, 1, 4)];

    private static async Task<(TestDesk Desk, FakeRocketGame Game)> ArrangeAsync()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        Assert.Equal(RocketLeagueAnswer.Done, await desk.Session.RocketLeague.EnableAsync());
        var game = new FakeRocketGame(RocketLeagueScreens.IniOf(folder));
        await game.OpenAsync(desk);
        return (desk, game);
    }

    private static string Everything(TestDesk desk)
    {
        var files = Directory.EnumerateFiles(desk.Data.Folder.Path, "*", SearchOption.AllDirectories)
            .Select(file => file + "\n" + Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        var log = desk.Log.Entries.Select(entry => entry.Where + " " + entry.Error);
        var requests = desk.Library.Handler.Requests.Select(request => request.Uri + " " + request.Body);
        return string.Join('\n', files.Concat(log).Concat(requests));
    }

    private static void AssertNothingOfOthers(TestDesk desk, params string[] also)
    {
        var all = Everything(desk);
        foreach (var secret in also.Concat([Theirs, Mine, "fedcba98765432100123456789abcdef"]))
        {
            Assert.DoesNotContain(secret, all);
        }
    }

    [AvaloniaFact]
    public async Task The_question_appears_at_the_end_of_a_match_and_the_screen_is_told()
    {
        var (desk, game) = await ArrangeAsync();
        using var _ = desk;
        using var __ = game;
        var library = desk.Main.Library;
        var told = new List<string?>();
        PropertyChangedEventHandler listen = (_, change) => told.Add(change.PropertyName);
        library.Rocket.PropertyChanged += listen;
        Assert.False(library.Rocket.IsAsking);

        await game.PlayAsync("GUID-SECRET-1", Players);
        await TestDesk.Until(() => library.Rocket.IsAsking);

        Assert.True(told.Count > 0);
        Assert.Equal([Mine, Theirs], library.Rocket.Players.Select(player => player.Name));
        Assert.False(library.ShowsCards);
        Assert.False(library.Rocket.MeCommand.CanExecute(null));
        // While it asks, nothing was written, logged or sent.
        AssertNothingOfOthers(desk, "111222333", "GUID-SECRET-1");
        Assert.Empty(desk.Outbox.Matches);
    }

    [AvaloniaFact]
    public async Task After_choosing_the_names_are_gone_and_only_the_own_number_stays_in_the_pc()
    {
        var (desk, game) = await ArrangeAsync();
        using var _ = desk;
        using var __ = game;
        var rocket = desk.Main.Library.Rocket;
        await game.PlayAsync("GUID-SECRET-1", Players);
        await TestDesk.Until(() => rocket.IsAsking);

        rocket.Players[0].IsPicked = true;
        await rocket.MeCommand.RunAsync();
        await TestDesk.Until(() => !rocket.IsAsking);

        Assert.Empty(rocket.Players);
        Assert.Empty(desk.Session.RocketLeague.Candidates);
        Assert.Equal("Steam|111222333", desk.State.Settings.RocketLeague!.PlayerId);
        var queued = Assert.Single(desk.Outbox.Matches).Result;
        Assert.Equal((3, 1, true), (queued.Goals, queued.Saves, queued.Won));
        AssertNothingOfOthers(desk, "GUID-SECRET-1");
        Assert.DoesNotContain("111222333", File.ReadAllText(desk.Data.Folder.FilePath("outbox.json")));
        Assert.True(desk.Main.Library.ShowsCards || desk.Main.Library.ShowsGame || desk.Main.Library.ShowsPc);

        // Known now: the next match counts without asking.
        await game.PlayAsync("GUID-SECRET-2", Players);
        await TestDesk.Until(() => desk.Outbox.Matches.Count == 2);
        Assert.False(rocket.IsAsking);
    }

    [AvaloniaFact]
    public async Task Closing_keeps_nothing_and_asks_again_next_time()
    {
        var (desk, game) = await ArrangeAsync();
        using var _ = desk;
        using var __ = game;
        var rocket = desk.Main.Library.Rocket;
        await game.PlayAsync("GUID-SECRET-1", Players);
        await TestDesk.Until(() => rocket.IsAsking);

        await rocket.NotHereCommand.RunAsync();
        await TestDesk.Until(() => !rocket.IsAsking);

        Assert.Empty(rocket.Players);
        Assert.Empty(desk.Session.RocketLeague.Candidates);
        Assert.Null(desk.State.Settings.RocketLeague!.PlayerId);
        Assert.Empty(desk.Outbox.Matches);
        AssertNothingOfOthers(desk, "111222333", "GUID-SECRET-1");

        await game.PlayAsync("GUID-SECRET-2", Players);
        await TestDesk.Until(() => rocket.IsAsking);
    }

    [AvaloniaFact]
    public async Task This_is_not_me_asks_again_after_the_next_match()
    {
        var (desk, game) = await ArrangeAsync();
        using var _ = desk;
        using var __ = game;
        var rocket = desk.Main.Library.Rocket;
        await game.PlayAsync("M1", Players);
        await TestDesk.Until(() => rocket.IsAsking);
        rocket.Players[1].IsPicked = true;
        await rocket.MeCommand.RunAsync();
        Assert.True(rocket.CanForget);

        await rocket.ForgetCommand.RunAsync();

        Assert.Null(desk.State.Settings.RocketLeague!.PlayerId);
        Assert.False(rocket.CanForget);
        Assert.False(rocket.IsAsking);
        await game.PlayAsync("M2", Players);
        await TestDesk.Until(() => rocket.IsAsking);
    }

    [AvaloniaFact]
    public async Task When_the_site_ends_the_link_the_file_goes_back()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        await desk.Session.RocketLeague.EnableAsync();
        Assert.Contains("PacketSendRate=1", File.ReadAllText(RocketLeagueScreens.IniOf(folder)));
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Unauthorized));

        await desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => !desk.Session.IsLinked);
        await TestDesk.Until(() => desk.Session.RocketLeague.State == RocketLeagueState.Off);

        Assert.Equal(RocketLeagueScreens.Ini, File.ReadAllText(RocketLeagueScreens.IniOf(folder)));
    }
}
