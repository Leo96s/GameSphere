using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop.Tests.RocketLeague;

internal static class RocketMessages
{
    public static string State(string guid = "G1", int goals = 1, string extra = "") =>
        """{"Event":"UpdateState","Data":{"MatchGuid":"GUID","Players":[{"Name":"Ana","PrimaryId":"Steam|1|0","Shortcut":1,"TeamNum":0,"Goals":GOALS}]EXTRA}}"""
            .Replace("GUID", guid).Replace("GOALS", goals.ToString()).Replace("EXTRA", extra);

    public static string Ended(string guid = "G1") =>
        """{"Event":"MatchEnded","Data":{"MatchGuid":"GUID","WinnerTeamNum":0}}""".Replace("GUID", guid);

    public static string Named(string name, string guid = "G1") =>
        """{"Event":"NAME","Data":{"MatchGuid":"GUID"}}""".Replace("NAME", name).Replace("GUID", guid);

    public static string Feat(string name, string guid = "G1", string team = ",\"TeamNum\":0") =>
        """{"Event":"StatfeedEvent","Data":{"MatchGuid":"GUID","EventName":"NAME","MainTarget":{"Name":"x","Shortcut":1TEAM}}}"""
            .Replace("GUID", guid).Replace("NAME", name).Replace("TEAM", team);

    public static string Whole(string guid = "G1") => State(guid) + Ended(guid) + Named("MatchDestroyed", guid);
}

public sealed class RocketLeagueTrackerFixesTests
{
    private readonly MatchTracker _tracker = new(TimeProvider.System);

    private MatchResult? Read(IReadOnlyCollection<string> mine, params string[] messages)
    {
        MatchResult? result = null;
        foreach (var message in messages)
        {
            result = _tracker.Read(Encoding.UTF8.GetBytes(message), mine) ?? result;
        }

        return result;
    }

    [Fact]
    public void A_replay_of_the_history_closes_the_pending_match_and_never_counts()
    {
        string[] mine = ["Steam|1"];
        Assert.Null(Read(mine, RocketMessages.State(), RocketMessages.Ended()));

        Assert.NotNull(Read(mine, RocketMessages.Named("ReplayCreated")));
        Assert.Null(Read(mine, RocketMessages.State(), RocketMessages.Ended(), RocketMessages.Named("MatchDestroyed")));
    }

    [Fact]
    public void A_replay_of_the_history_asks_nothing()
    {
        var asked = 0;
        _tracker.Asked += () => asked++;

        Read(
            [], RocketMessages.Named("ReplayCreated"), RocketMessages.State(), RocketMessages.Ended(),
            RocketMessages.Named("MatchDestroyed"));

        Assert.Equal(0, asked);
    }

    [Fact]
    public void A_name_that_is_not_utf8_does_not_lose_the_message()
    {
        var state = Encoding.UTF8.GetBytes(RocketMessages.State());
        state[Array.IndexOf(state, (byte)'A')] = 0xFF;
        Assert.Null(_tracker.Read(state, ["Steam|1"]));

        Assert.NotNull(Read(["Steam|1"], RocketMessages.Ended(), RocketMessages.Named("MatchDestroyed")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"TeamNum\":\"0\"")]
    public void A_feat_without_a_known_team_is_not_of_the_team_zero(string team)
    {
        var match = Read(
            ["Steam|1"], RocketMessages.State(), RocketMessages.Feat("Save", team: team), RocketMessages.Ended(),
            RocketMessages.Named("MatchDestroyed"));

        Assert.Empty(match!.Feats);
    }
}

/// <summary>The link alone, with real files in temporary folders and a game on a free port.</summary>
public sealed class RocketLeagueLinkFixesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-fixes-").FullName;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(10));
    private readonly LocalGame _game;
    private readonly List<MatchResult> _finished = [];
    private RocketLeagueSettings? _settings;
    private bool _canRead = true;
    private bool _failsToSave;
    private int _accountReads;
    private int _changes;
    private IReadOnlyList<string> _accounts = [];

    public RocketLeagueLinkFixesTests()
    {
        _listener.Start();
        _game = new LocalGame(Guid.NewGuid(), "Rocket League", GameStore.Steam, Path.Combine(_folder, "game"), 252950, 0, false, LocalGameStatus.InLibrary);
        Directory.CreateDirectory(Path.GetDirectoryName(Ini)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        File.WriteAllText(Ini, Text(((IPEndPoint)_listener.LocalEndpoint).Port));
    }

    public void Dispose()
    {
        _listener.Stop();
        _limit.Dispose();
        Directory.Delete(_folder, true);
    }

    private static string Text(int port) => $"[TAGame.MatchStatsExporter_TA]\nPacketSendRate=0\nPort={port}\n";

    private string Ini => Path.Combine(_game.Path, "TAGame", "Config", "DefaultStatsAPI.ini");

    private string Own => Path.Combine(_folder, "person", "TAGame", "Config", "TAStatsAPI.ini");

    private HashSet<Guid> Open => [_game.Id];

    private RocketLeagueLink Link()
    {
        var link = new RocketLeagueLink(new RocketLeagueParts(
            () => _settings,
            settings =>
            {
                if (_failsToSave)
                {
                    throw new IOException("The disk is full.");
                }

                _settings = settings;
                return Task.CompletedTask;
            },
            () => [_game], _ => [Path.Combine(_folder, "person")],
            _ =>
            {
                Interlocked.Increment(ref _accountReads);
                return _accounts;
            },
            () => _canRead, (_, match) =>
            {
                lock (_finished)
                {
                    _finished.Add(match);
                }
            },
            Path.Combine(_folder, "backups"), new ManualClock { SkipsWaits = false }, new MemoryLog()));
        link.Changed += () => Interlocked.Increment(ref _changes);
        return link;
    }

    private Task<TcpClient> AcceptAsync() => _listener.AcceptTcpClientAsync(_limit.Token).AsTask();

    private async Task SendAsync(TcpClient client, string text) =>
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(text), _limit.Token);

    private async Task Until(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(5, _limit.Token);
        }
    }

    [Fact]
    public async Task With_the_folder_of_a_file_gone_the_change_is_kept()
    {
        File.WriteAllText(Own, Text(1));
        using var link = Link();
        await link.EnableAsync();
        Directory.Delete(Path.Combine(_folder, "person"), true);

        Assert.Equal(RocketLeagueAnswer.Failed, await link.DisableAsync());

        Assert.Equal(Own, Assert.Single(_settings!.Changes).Path);
    }

    [Fact]
    public async Task A_file_that_was_deleted_from_its_folder_is_forgotten()
    {
        File.WriteAllText(Own, Text(1));
        using var link = Link();
        await link.EnableAsync();
        File.Delete(Own);

        Assert.Equal(RocketLeagueAnswer.Done, await link.DisableAsync());

        Assert.Empty(_settings!.Changes);
    }

    [Fact]
    public async Task The_question_stays_when_the_game_opens_again_and_after_a_pause_and_is_asked_once()
    {
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var first = await AcceptAsync();
        await SendAsync(first, RocketMessages.Whole());
        await Until(() => link.Candidates.Count > 0);

        link.Look(new HashSet<Guid>());
        link.Look(Open);
        using var second = await AcceptAsync();
        Assert.NotEmpty(link.Candidates);
        link.Pause();
        link.Look(Open);
        using var third = await AcceptAsync();
        Assert.NotEmpty(link.Candidates);

        var before = _changes;
        await SendAsync(third, RocketMessages.Whole("G2"));
        await Until(() => _changes > before);
        Assert.Equal(before + 1, _changes);
        await link.ChooseAsync("Steam|1");
        Assert.Single(_finished);
    }

    [Fact]
    public async Task A_match_that_a_pause_cut_keeps_what_it_had()
    {
        _accounts = ["Steam|1"];
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var first = await AcceptAsync();
        await SendAsync(first, RocketMessages.State() + RocketMessages.Feat("Save"));
        // Read, before the pause.
        await Until(() => _accountReads > 0);
        await Task.Delay(200, _limit.Token);

        link.Pause();
        link.Look(Open);
        using var second = await AcceptAsync();
        await SendAsync(second, RocketMessages.Whole());
        await Until(() => _finished.Count > 0);

        Assert.Equal(1, _finished[0].Feats.GetValueOrDefault("Save"));
    }

    [Fact]
    public async Task An_answer_given_while_paused_counts_when_reading_again()
    {
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var client = await AcceptAsync();
        await SendAsync(client, RocketMessages.Whole());
        await Until(() => link.Candidates.Count > 0);

        _canRead = false;
        link.Pause();
        await link.ChooseAsync("Steam|1");
        Assert.Empty(_finished);
        _canRead = true;
        link.Look(Open);

        Assert.Single(_finished);
    }

    [Fact]
    public async Task The_account_is_read_once_for_each_reading()
    {
        _accounts = ["Steam|1"];
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var client = await AcceptAsync();

        await SendAsync(client, RocketMessages.Whole() + RocketMessages.Whole("G2"));
        await Until(() => _finished.Count == 2);

        Assert.Equal(1, _accountReads);
    }

    [Fact]
    public async Task A_file_of_the_person_without_a_port_keeps_the_one_of_the_game()
    {
        File.WriteAllText(Own, "[TAGame.MatchStatsExporter_TA]\nPacketSendRate=0\n");
        using var link = Link();
        await link.EnableAsync();

        link.Look(Open);

        using var client = await AcceptAsync();
        Assert.True(client.Connected);
    }

    [Fact]
    public async Task When_turning_on_cannot_be_saved_no_file_is_touched()
    {
        using var link = Link();
        var before = File.ReadAllText(Ini);
        _failsToSave = true;

        Assert.Equal(RocketLeagueAnswer.Failed, await link.EnableAsync());

        Assert.Equal(before, File.ReadAllText(Ini));
        Assert.False(Directory.Exists(Path.Combine(_folder, "backups")));
    }

    [Fact]
    public async Task Turning_off_closes_the_question()
    {
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var client = await AcceptAsync();
        await SendAsync(client, RocketMessages.Whole());
        await Until(() => link.Candidates.Count > 0);

        await link.DisableAsync();

        Assert.Empty(link.Candidates);
        await link.ChooseAsync("Steam|1");
        Assert.Empty(_finished);
    }

    [Fact]
    public async Task Turning_off_forgets_the_pending_match()
    {
        _accounts = ["Steam|1"];
        using var link = Link();
        await link.EnableAsync();
        link.Look(Open);
        using var client = await AcceptAsync();
        await SendAsync(client, RocketMessages.State() + RocketMessages.Ended());
        await Until(() => _accountReads > 0);
        await Task.Delay(200, _limit.Token);

        await link.DisableAsync();
        // The reading that was cancelled ends.
        Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1], _limit.Token));
        await Task.Delay(200, _limit.Token);

        Assert.Empty(_finished);
    }
}

/// <summary>The link inside the app.</summary>
[Collection(nameof(TestDesk))]
public sealed class RocketLeagueAppFixesTests
{
    private static readonly (string, string, int, int, int)[] Players = [("Ana", "Steam|7|0", 0, 1, 1), ("Rui", "Epic|9|0", 1, 0, 0)];

    private static async Task<(TestDesk Desk, string Folder, FakeRocketGame Game)> AskingAsync(TestDesk desk, string folder)
    {
        await desk.Session.RocketLeague.EnableAsync();
        var game = new FakeRocketGame(RocketLeagueScreens.IniOf(folder));
        await game.OpenAsync(desk);
        await game.PlayAsync("M1", Players);
        await TestDesk.Until(() => desk.Main.Library.Rocket.IsAsking);
        return (desk, folder, game);
    }

    [AvaloniaFact]
    public async Task Unlinking_counts_the_matches_that_were_not_sent()
    {
        var (desk, _) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        desk.Outbox.QueueMatch(
            desk.State.Games.Single().Id,
            new MatchResult(Guid.NewGuid(), DateTimeOffset.UnixEpoch, true, false, 1, 1, 0, 0, 0, 1, 100, 11, new Dictionary<string, int>()));

        desk.Main.Preferences.UnlinkCommand.Execute(null);

        var dialog = desk.Main.Dialog!;
        Assert.Equal(desk.Texts[TextKey.UnlinkAndDelete], dialog.ConfirmText);
        Assert.Contains(desk.Texts.Count(1, TextKey.MatchesOne, TextKey.MatchesMany), dialog.Lead);
        Assert.Matches("partidas|matches", dialog.Body);
        desk.Main.CancelDialogCommand.Execute(null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_that_could_not_go_back_is_said_and_can_still_be_turned_off(bool byTheSite)
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        await desk.Session.RocketLeague.EnableAsync();
        Directory.Delete(folder, true);

        if (byTheSite)
        {
            desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Unauthorized));
            await desk.Session.Library.RefreshAsync();
            await TestDesk.Until(() => !desk.Session.IsLinked);
        }
        else
        {
            Assert.Null(await desk.Session.UnlinkAsync());
        }

        await TestDesk.Until(() => desk.Main.Problem == desk.Texts[TextKey.RlOffFailed]);
        Assert.True(desk.Main.Library.Rocket.CanTurnOff);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_the_game_open_it_is_not_turned_on_also_in_pause(bool isPaused)
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        if (isPaused)
        {
            desk.Session.Background.Pause();
        }

        desk.Programs.Running = [new RunningProgram(1, Path.Combine(folder, "Binaries", "RocketLeague.exe"), [])];

        desk.Main.Library.Rocket.TurnOnCommand.Execute(null);
        var dialog = desk.Main.Dialog!;

        await TestDesk.Until(() => !dialog.CanConfirm);
        Assert.Equal(RocketLeagueAnswer.GameRunning, await desk.Session.RocketLeague.EnableAsync());
        Assert.Equal(RocketLeagueScreens.Ini, File.ReadAllText(RocketLeagueScreens.IniOf(folder)));
    }

    [AvaloniaFact]
    public async Task When_the_app_cannot_save_nothing_is_turned_on()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var state = desk.Data.Folder.FilePath("state.json");
        File.Delete(state);
        Directory.CreateDirectory(state);

        Assert.Equal(RocketLeagueAnswer.Failed, await desk.Session.RocketLeague.EnableAsync());

        Assert.Null(desk.State.Settings.RocketLeague);
        Assert.Equal(RocketLeagueScreens.Ini, File.ReadAllText(RocketLeagueScreens.IniOf(folder)));
    }

    [AvaloniaFact]
    public async Task The_question_waits_behind_another_one_on_the_screen_too()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var (_, _, game) = await AskingAsync(desk, folder);
        using var __ = game;
        var library = desk.Main.Library;
        using var shown = new ShownView(new LibraryView(), library);
        Assert.NotEmpty(shown.Visible<RocketLeagueWhoView>());

        library.IsConfirming = true;
        shown.Settle();

        Assert.Empty(shown.Visible<RocketLeagueWhoView>());
    }

    [AvaloniaFact]
    public async Task Nothing_else_is_offered_over_the_question()
    {
        var desk = new TestDesk(texts: Texts.Shared);
        using var _ = desk;
        desk.Autostart.State = GameSphere_desktop.Startup.AutostartState.Off;
        desk.Desktop.IsWindowHidden = true;
        var folder = Path.Combine(desk.Data.Folder.Path, "rocket");
        Directory.CreateDirectory(Path.GetDirectoryName(RocketLeagueScreens.IniOf(folder))!);
        File.WriteAllText(RocketLeagueScreens.IniOf(folder), RocketLeagueScreens.Ini);
        desk.With(new FoundGame("Rocket League", GameStore.Steam, folder, 252950, 90, false));
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await TestDesk.Until(() => desk.Session.Library is { Library: not null, IsReading: false });
        var games = desk.Server.Site.Games;
        games[0] = games[0] with { CatalogId = 11198 };
        await desk.Session.Library.RefreshAsync();
        var (_, _, game) = await AskingAsync(desk, folder);
        using var __ = game;

        desk.Desktop.IsWindowHidden = false;
        desk.Main.ComeBack();

        Assert.Null(desk.Main.Dialog);
    }

    [AvaloniaFact]
    public async Task The_numbers_and_what_was_typed_stay_after_an_answer_and_another_tab()
    {
        var (desk, _) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single());
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        library.Sheet.Tab = GameTab.Achievements;
        library.Rocket.Fields[1].Text = "123";

        library.Sheet.Tab = GameTab.Saves;
        library.Sheet.Tab = GameTab.Achievements;
        Assert.Equal("123", library.Rocket.Fields[1].Text);

        // What the site answers to a change has no numbers.
        var answer = desk.Session.Library.Game!.Game with { RocketLeague = null };
        typeof(LibraryReader).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(desk.Session.Library, [answer]);

        Assert.NotNull(desk.Session.Library.Game!.Game.RocketLeague);
        Assert.NotNull(desk.Session.Library.Library!.Games.Single().RocketLeague);
    }

    [AvaloniaFact]
    public async Task The_gear_reads_the_page_for_the_last_match()
    {
        var (desk, _) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        await desk.Session.RocketLeague.EnableAsync();
        var library = desk.Main.Library;

        library.ShowPc(library.Games.Single());

        await TestDesk.Until(() => library.Rocket.HasLastMatch);
    }

    [AvaloniaFact]
    public async Task Counting_has_the_mark_of_the_approved_screen()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        await desk.Session.RocketLeague.EnableAsync();
        var library = desk.Main.Library;
        library.ShowPc(library.Games.Single());
        using var shown = new ShownView(new RocketLeagueBlockView(), library.Rocket);
        Assert.Empty(shown.Visible<Icon>());

        using var game = new FakeRocketGame(RocketLeagueScreens.IniOf(folder));
        await game.OpenAsync(desk);
        await TestDesk.Until(() => library.Rocket.Status == desk.Texts[TextKey.RlCounting]);
        shown.Settle();

        Assert.Single(shown.Visible<Icon>());
    }
}
