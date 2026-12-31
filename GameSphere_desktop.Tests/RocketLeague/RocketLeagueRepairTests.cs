using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>The line comes back on its own after an update of the game, with real files in temporary folders.</summary>
public sealed class RocketLeagueRepairTests : IDisposable
{
    private const string Section = "[TAGame.MatchStatsExporter_TA]";
    private const string Before = Section + "\nPacketSendRate=0\nPort=5001\n";
    private const string On = Section + "\nPacketSendRate=1\nPort=5001\n";
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-repair-").FullName;
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();
    private readonly LocalGame _game;
    private RocketLeagueSettings? _settings;
    private Func<Task>? _saving;
    private bool _canRead = true;
    private int _saves;
    private Func<IEnumerable<string>>? _folders;
    private Func<Action, Task>? _apart;
    private bool _isApart;
    private bool _savedApart;

    public RocketLeagueRepairTests()
    {
        _game = new LocalGame(Guid.NewGuid(), "Rocket League", GameStore.Steam, Path.Combine(_folder, "game"), 252950, 0, false, LocalGameStatus.InLibrary);
        Directory.CreateDirectory(Path.GetDirectoryName(Ini)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        File.WriteAllText(Ini, Before);
        File.WriteAllText(Own, Before);
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, "*.ini", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, true);
    }

    private string Ini => Path.Combine(_game.Path, "TAGame", "Config", "DefaultStatsAPI.ini");

    private string Own => Path.Combine(_folder, "person", "TAGame", "Config", "TAStatsAPI.ini");

    private string Backups => Path.Combine(_folder, "backups");

    private HashSet<Guid> Open => [_game.Id];

    private RocketLeagueLink Link() => new(new RocketLeagueParts(
        () => _settings,
        async settings =>
        {
            if (_saving is { } saving)
            {
                await saving();
            }

            _saves++;
            _savedApart |= _isApart;
            _settings = settings;
        },
        () => [_game], _ => _folders?.Invoke() ?? [Path.Combine(_folder, "person")], _ => [], () => _canRead, (_, _) => { },
        Backups, _clock, _log)
    {
        // In the same call, unless the test holds it, so that the file can be looked at right after.
        Apart = work => _apart is { } apart ? apart(work) : Run(work),
    });

    private Task Run(Action work)
    {
        _isApart = true;
        work();
        _isApart = false;
        return Task.CompletedTask;
    }

    private async Task<RocketLeagueLink> TurnedOnAsync()
    {
        var link = Link();
        Assert.Equal(RocketLeagueAnswer.Done, await link.EnableAsync());
        Closed(link);
        return link;
    }

    // Two looks in a row, as a file has to be the same in both.
    private static void Closed(RocketLeagueLink link)
    {
        link.Look(new HashSet<Guid>());
        link.Look(new HashSet<Guid>());
    }

    // With a date of its own, as two writes in the same instant could keep one.
    private static void Update(string file, string text, int minutes = 1)
    {
        File.WriteAllText(file, text);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(minutes));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task An_update_that_puts_back_one_or_both_files_is_put_right(bool ofGame, bool ofPerson)
    {
        using var link = await TurnedOnAsync();
        if (ofGame)
        {
            Update(Ini, Before);
        }

        if (ofPerson)
        {
            Update(Own, Before);
        }

        Closed(link);

        Assert.All([Ini, Own], file => Assert.Equal(On, File.ReadAllText(file)));
        Assert.Equal(RocketLeagueState.On, link.State);
    }

    [Fact]
    public async Task A_line_that_was_taken_out_is_added_again_and_leaves_when_turned_off()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Section + "\nPort=5001\n");

        Closed(link);

        Assert.Equal(On, File.ReadAllText(Ini));
        await link.DisableAsync();
        Assert.Equal(Section + "\nPort=5001\n", File.ReadAllText(Ini));
    }

    [Fact]
    public async Task The_app_opened_after_an_update_puts_the_line_back()
    {
        using (await TurnedOnAsync())
        {
        }

        Update(Ini, Before);
        using var next = Link();

        next.Look(new HashSet<Guid>());
        Assert.Equal(Before, File.ReadAllText(Ini));
        next.Look(new HashSet<Guid>());

        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task Nothing_is_written_in_a_pause_and_it_is_put_right_after_it()
    {
        using var link = await TurnedOnAsync();
        _canRead = false;
        link.Pause();
        Update(Ini, Before);
        Closed(link);
        Assert.Equal(Before, File.ReadAllText(Ini));

        _canRead = true;
        link.Look(new HashSet<Guid>());
        Assert.Equal(Before, File.ReadAllText(Ini));
        link.Look(new HashSet<Guid>());

        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task With_the_game_open_it_is_said_and_the_line_comes_back_when_it_closes()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        var changes = 0;
        link.Changed += () => changes++;

        link.Look(Open);
        link.Look(Open);
        link.Look(Open);

        Assert.Equal(Before, File.ReadAllText(Ini));
        Assert.True(link.IsForNextTime);
        Assert.Equal(RocketLeagueState.On, link.State);
        Assert.True(changes > 0);
        link.Look(new HashSet<Guid>());
        Assert.Equal(On, File.ReadAllText(Ini));
        Assert.False(link.IsForNextTime);
    }

    [Fact]
    public async Task Nothing_is_said_while_the_game_sends()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        var port = ((IPEndPoint)game.LocalEndpoint).Port.ToString();
        File.WriteAllText(Ini, Before.Replace("5001", port));
        File.Delete(Own);
        using var link = await TurnedOnAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        link.Look(Open);
        using var client = await game.AcceptTcpClientAsync(limit.Token);
        Update(Ini, Before.Replace("5001", port));
        link.Look(Open);
        link.Look(Open);
        Assert.True(link.IsForNextTime);

        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(RocketMessages.State()), limit.Token);

        while (link.IsForNextTime)
        {
            await Task.Delay(5, limit.Token);
        }
    }

    [Fact]
    public async Task A_file_that_is_still_changing_is_left_alone()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Section + "\nPacketSendRate=0\n");
        link.Look(new HashSet<Guid>());
        Update(Ini, Before, 2);

        link.Look(new HashSet<Guid>());

        Assert.Equal(Before, File.ReadAllText(Ini));
        link.Look(new HashSet<Guid>());
        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task A_write_that_fails_is_tried_again_with_waits_up_to_five_minutes()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        File.SetAttributes(Ini, FileAttributes.ReadOnly);
        Closed(link);
        Assert.Equal(RocketLeagueState.Broken, link.State);

        foreach (var seconds in new[] { 5, 10, 20, 40, 80, 160, 300, 300 })
        {
            var tries = _log.Entries.Count;
            _clock.Advance(TimeSpan.FromSeconds(seconds - 1));
            link.Look(new HashSet<Guid>());
            Assert.Equal(tries, _log.Entries.Count);
            _clock.Advance(TimeSpan.FromSeconds(1));
            link.Look(new HashSet<Guid>());
            Assert.Equal(tries + 1, _log.Entries.Count);
        }

        Assert.Equal(Before, File.ReadAllText(Ini));
        File.SetAttributes(Ini, FileAttributes.Normal);
        _clock.Advance(TimeSpan.FromMinutes(5));
        link.Look(new HashSet<Guid>());

        Assert.Equal(On, File.ReadAllText(Ini));
        Assert.Equal(RocketLeagueState.On, link.State);
    }

    [Fact]
    public async Task A_missing_folder_is_waited_for()
    {
        using var link = await TurnedOnAsync();
        var folder = Path.Combine(_folder, "person");
        var away = Path.Combine(_folder, "away");
        Directory.Move(folder, away);

        Closed(link);

        Assert.Equal(RocketLeagueState.On, link.State);
        Assert.False(Directory.Exists(folder));
        Update(Path.Combine(away, "TAGame", "Config", "TAStatsAPI.ini"), Before);
        Directory.Move(away, folder);
        Closed(link);
        Assert.Equal(On, File.ReadAllText(Own));
    }

    [Fact]
    public async Task A_higher_value_put_by_the_person_stays()
    {
        using var link = await TurnedOnAsync();
        Update(Own, Before.Replace("Rate=0", "Rate=30"));
        var saves = _saves;

        Closed(link);

        Assert.Equal(Before.Replace("Rate=0", "Rate=30"), File.ReadAllText(Own));
        Assert.Equal(saves, _saves);
    }

    [Fact]
    public async Task Only_the_latest_copy_of_each_file_is_kept()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before + "Extra=1\n");
        Closed(link);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Update(Ini, Before + "Extra=2\n", 2);
        Closed(link);

        Assert.Equal(
            [Before, Before + "Extra=2\n"], Directory.GetFiles(Backups).Select(File.ReadAllText).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Turning_off_puts_back_the_value_of_the_new_file()
    {
        const string renewed = Section + "\r\nPacketSendRate = 0.000000\r\nPort=6001\r\n";
        using var link = await TurnedOnAsync();
        Update(Ini, renewed);
        Closed(link);
        Assert.Contains("PacketSendRate = 1\r\n", File.ReadAllText(Ini));

        await link.DisableAsync();

        Assert.Equal(renewed, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task When_the_choice_cannot_be_saved_the_file_is_not_touched()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        _saving = () => throw new IOException("The disk is full.");

        Closed(link);

        Assert.Equal(Before, File.ReadAllText(Ini));
        Assert.Equal(RocketLeagueState.Broken, link.State);
        _saving = null;
        _clock.Advance(TimeSpan.FromSeconds(5));
        link.Look(new HashSet<Guid>());
        Assert.Equal(On, File.ReadAllText(Ini));
        Assert.Equal(RocketLeagueState.On, link.State);
    }

    [Fact]
    public async Task Files_that_did_not_change_are_not_read()
    {
        using var link = await TurnedOnAsync();
        var date = File.GetLastWriteTimeUtc(Ini);
        // The same size and date: only reading it would tell.
        File.WriteAllText(Ini, Before);
        File.SetLastWriteTimeUtc(Ini, date);

        Closed(link);

        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task Turning_off_waits_for_a_write_and_the_write_does_not_come_after()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        var held = new TaskCompletionSource();
        _saving = () => held.Task;
        Closed(link);
        _saving = null;

        var off = link.DisableAsync();
        Assert.False(off.IsCompleted);
        held.SetResult();
        Assert.Equal(RocketLeagueAnswer.Done, await off);

        Assert.All([Ini, Own], file => Assert.Equal(Before, File.ReadAllText(file)));
        Assert.False(_settings!.Enabled);
        Closed(link);
        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task Nothing_is_put_back_while_it_is_being_turned_on()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        var held = new TaskCompletionSource();
        _saving = () => held.Task;
        var on = link.EnableAsync();
        _saving = null;
        var saves = _saves;

        Closed(link);

        Assert.Equal(saves, _saves);
        Assert.Equal(Before, File.ReadAllText(Ini));
        held.SetResult();
        Assert.Equal(RocketLeagueAnswer.Done, await on);
        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task A_line_that_keeps_being_lost_is_put_back_with_longer_waits()
    {
        using var link = await TurnedOnAsync();
        var minutes = 0;
        void Lose()
        {
            Update(Ini, Before, ++minutes);
            Closed(link);
        }

        Lose();
        Assert.Equal(On, File.ReadAllText(Ini));
        foreach (var seconds in new[] { 5, 10, 20, 40, 80, 160, 300, 300 })
        {
            Lose();
            Assert.Equal(Before, File.ReadAllText(Ini));
            _clock.Advance(TimeSpan.FromSeconds(seconds - 1));
            link.Look(new HashSet<Guid>());
            Assert.Equal(Before, File.ReadAllText(Ini));
            _clock.Advance(TimeSpan.FromSeconds(1));
            link.Look(new HashSet<Guid>());
            Assert.Equal(On, File.ReadAllText(Ini));
            Assert.Equal(RocketLeagueState.On, link.State);
        }

        // It stayed for five minutes: the count starts again.
        _clock.Advance(TimeSpan.FromMinutes(5));
        Lose();
        Assert.Equal(On, File.ReadAllText(Ini));
        Lose();
        Assert.Equal(Before, File.ReadAllText(Ini));

        // And so it does when it is turned on again.
        await link.EnableAsync();
        Lose();
        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task While_the_disk_is_looked_at_a_pause_does_not_wait_and_no_other_look_starts()
    {
        using var link = await TurnedOnAsync();
        using var release = new ManualResetEventSlim();
        var inside = 0;
        _folders = () =>
        {
            Interlocked.Increment(ref inside);
            release.Wait(TimeSpan.FromSeconds(30));
            return [Path.Combine(_folder, "person")];
        };
        // Its date changes, so where the files are is asked again.
        Update(Ini, On);
        var first = Task.Run(() => link.Look(new HashSet<Guid>()), TestContext.Current.CancellationToken);
        while (inside == 0)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        var asked = Task.Run(
            () =>
            {
                _ = link.IsForNextTime;
                link.Pause();
            },
            TestContext.Current.CancellationToken);
        var second = Task.Run(() => link.Look(new HashSet<Guid>()), TestContext.Current.CancellationToken);
        // The look is still inside. The time is long because a busy machine can take a while to begin.
        var waited = await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken)) != asked;
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var together = inside;
        release.Set();
        await Task.WhenAll(first, asked, second);

        Assert.False(waited);
        Assert.Equal(1, together);
    }

    [Fact]
    public async Task A_look_that_a_pause_cut_does_not_start_reading()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        File.WriteAllText(Ini, Before.Replace("5001", ((IPEndPoint)game.LocalEndpoint).Port.ToString()));
        File.Delete(Own);
        using var link = Link();
        await link.EnableAsync();
        using var release = new ManualResetEventSlim();
        var isInside = false;
        _folders = () =>
        {
            isInside = true;
            release.Wait(TimeSpan.FromSeconds(5));
            return [Path.Combine(_folder, "person")];
        };
        var look = Task.Run(() => link.Look(Open), TestContext.Current.CancellationToken);
        while (!Volatile.Read(ref isInside))
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        var pause = Task.Run(link.Pause, TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        release.Set();
        await Task.WhenAll(look, pause);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.False(game.Pending());
    }

    [Fact]
    public async Task The_files_are_read_and_written_apart_and_the_choice_is_saved_outside_it()
    {
        using var link = await TurnedOnAsync();
        Update(Ini, Before);
        var held = new TaskCompletionSource();
        var works = 0;
        _apart = async work =>
        {
            await held.Task;
            works++;
            await Run(work);
        };
        var saves = _saves;

        Closed(link);

        Assert.Equal(saves, _saves);
        Assert.Equal(Before, File.ReadAllText(Ini));
        held.SetResult();
        while (File.ReadAllText(Ini) != On)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal(2, works);
        Assert.False(_savedApart);
    }

    [Fact]
    public async Task A_game_that_opened_since_the_look_is_not_written_over()
    {
        var isOpen = false;
        using var link = OpenNowLink(() => isOpen);
        await link.EnableAsync();
        Update(Ini, Before);
        link.Look(new HashSet<Guid>());
        isOpen = true;

        link.Look(new HashSet<Guid>());

        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task A_game_that_opens_while_the_choice_is_saved_is_not_written_over()
    {
        var isOpen = false;
        using var link = OpenNowLink(() => isOpen);
        await link.EnableAsync();
        Update(Ini, Before);
        _saving = () =>
        {
            isOpen = true;
            return Task.CompletedTask;
        };

        Closed(link);

        Assert.Equal(Before, File.ReadAllText(Ini));
        (isOpen, _saving) = (false, null);
        Closed(link);
        Assert.Equal(On, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task A_pause_forgets_that_the_game_was_sending()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        var port = ((IPEndPoint)game.LocalEndpoint).Port.ToString();
        File.WriteAllText(Ini, Before.Replace("5001", port));
        File.Delete(Own);
        using var link = await TurnedOnAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        link.Look(Open);
        using var client = await game.AcceptTcpClientAsync(limit.Token);
        Update(Ini, Before.Replace("5001", port));
        link.Look(Open);
        link.Look(Open);
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(RocketMessages.State()), limit.Token);
        while (link.IsForNextTime)
        {
            await Task.Delay(5, limit.Token);
        }

        link.Pause();
        link.Look(Open);
        link.Look(Open);

        Assert.True(link.IsForNextTime);
    }

    private RocketLeagueLink OpenNowLink(Func<bool> isOpen) => new(new RocketLeagueParts(
        () => _settings,
        async settings =>
        {
            if (_saving is { } saving)
            {
                await saving();
            }

            _settings = settings;
        },
        () => [_game], _ => [Path.Combine(_folder, "person")], _ => [], () => true, (_, _) => { },
        Backups, _clock, _log)
    {
        OpenNow = () => Task.FromResult<IReadOnlySet<Guid>>(isOpen() ? Open : new HashSet<Guid>()),
        Apart = Run,
    });
}

/// <summary>The same inside the app, with what the page says.</summary>
[Collection(nameof(TestDesk))]
public sealed class RocketLeagueRepairAppTests
{
    [AvaloniaFact]
    public async Task The_app_puts_the_line_back_and_says_when_it_cannot_and_when_it_counts()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var link = desk.Session.RocketLeague;
        await link.EnableAsync();
        var library = desk.Main.Library;
        library.ShowPc(library.Games.Single());
        var rocket = library.Rocket;
        var ini = RocketLeagueScreens.IniOf(folder);
        void Looks(params Guid[] open)
        {
            link.Look(open.ToHashSet());
            link.Look(open.ToHashSet());
        }

        Looks();
        File.WriteAllText(ini, RocketLeagueScreens.Ini);
        Looks(desk.State.Games.Single().Id);
        Assert.Equal(desk.Texts[TextKey.RlNextTime], rocket.Status);
        Assert.False(rocket.IsCounting);
        Looks();
        await TestDesk.Until(() =>
        {
            try
            {
                return TemporaryData.TextOf(ini).Contains("PacketSendRate=1");
            }
            catch (IOException)
            {
                // The app is writing it, which Windows does not let others read.
                return false;
            }
        });

        // Too large to be read, so it cannot be written.
        File.WriteAllText(ini, RocketLeagueScreens.Ini + new string('\n', 70_000));
        await TestDesk.Until(() =>
        {
            Looks();
            return link.State == RocketLeagueState.Broken;
        });

        Assert.Equal(desk.Texts[TextKey.RlBroken], rocket.Status);
        Assert.False(rocket.CanTurnOn);
        Assert.True(rocket.CanTurnOff);
    }

    [AvaloniaTheory]
    [InlineData("[Other]\nPacketSendRate2=1\n")]
    [InlineData(null)]
    public async Task With_the_game_open_and_no_line_known_it_does_not_say_that_it_counts(string? text)
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        await desk.Session.RocketLeague.EnableAsync();
        var library = desk.Main.Library;
        library.ShowPc(library.Games.Single());
        // Without the section, or too large to be read.
        File.WriteAllText(RocketLeagueScreens.IniOf(folder), text ?? RocketLeagueScreens.Ini + new string('\n', 70_000));
        var open = new HashSet<Guid> { desk.State.Games.Single().Id };

        desk.Session.RocketLeague.Look(open);
        desk.Session.RocketLeague.Look(open);

        Assert.Equal(desk.Texts[TextKey.RlWaiting], library.Rocket.Status);
        Assert.False(library.Rocket.IsCounting);
    }

    [AvaloniaFact]
    public async Task The_warning_of_the_disk_comes_once_for_failures_in_a_row()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var link = desk.Session.RocketLeague;
        await link.EnableAsync();
        var state = desk.Data.Folder.FilePath("state.json");
        File.Delete(state);
        Directory.CreateDirectory(state);
        File.WriteAllText(RocketLeagueScreens.IniOf(folder), RocketLeagueScreens.Ini);
        int Failures() => desk.Log.Entries.Count(entry => entry.Where == "Session.Save");
        link.Look(new HashSet<Guid>());
        link.Look(new HashSet<Guid>());
        await TestDesk.Until(() => link.State == RocketLeagueState.Broken);
        Assert.Equal(SessionProblem.Storage, desk.Session.Problem);
        desk.Session.DismissProblem();
        var before = Failures();

        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        await TestDesk.Until(() =>
        {
            link.Look(new HashSet<Guid>());
            return Failures() > before;
        });

        Assert.Null(desk.Session.Problem);
    }
}
