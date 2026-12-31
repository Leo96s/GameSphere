using System.Text;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>The two files of the game, in temporary folders, and the choice of the person.</summary>
public sealed class RocketLeagueFilesIndependentTests : IDisposable
{
    private const string Section = "[TAGame.MatchStatsExporter_TA]";
    private const string Before = Section + "\nPacketSendRate=0\nPort=5001\n";
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-files-").FullName;
    private readonly LocalGame _game;
    private RocketLeagueSettings? _settings;

    public RocketLeagueFilesIndependentTests()
    {
        _game = new LocalGame(Guid.NewGuid(), "Rocket League", GameStore.Steam, Path.Combine(_folder, "game"), 252950, 0, false, LocalGameStatus.InLibrary);
        Directory.CreateDirectory(Path.GetDirectoryName(Ini)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        File.WriteAllText(Ini, Before);
        File.WriteAllText(Own, Before);
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.GetDirectoryName(Own)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.Delete(_folder, true);
    }

    private string Ini => Path.Combine(_game.Path, "TAGame", "Config", "DefaultStatsAPI.ini");

    private string Own => Path.Combine(_folder, "person", "TAGame", "Config", "TAStatsAPI.ini");

    private string Backups => Path.Combine(_folder, "backups");

    private RocketLeagueLink Link(Func<RocketLeagueSettings, Task>? save = null) => new(new RocketLeagueParts(
        () => _settings,
        save ?? (settings =>
        {
            _settings = settings;
            return Task.CompletedTask;
        }),
        () => [_game], _ => [Path.Combine(_folder, "person")], _ => [], () => true, (_, _) => { },
        Backups, new ManualClock { SkipsWaits = false }, new MemoryLog()));

    [Theory]
    [InlineData(Section + "\r\nPacketSendRate = 0.000000\r\nPort=5001\r\n", Section + "\r\nPacketSendRate = 1\r\nPort=5001\r\n")]
    [InlineData(Section + "\nPacketSendRate=0", Section + "\nPacketSendRate=1")]
    [InlineData(Section, Section + "\nPacketSendRate=1")]
    [InlineData(Section + "\r\nPort=1\r\n" + Section, Section + "\r\nPacketSendRate=1\r\nPort=1\r\n" + Section)]
    [InlineData("; comentário com acentos\r\n" + Section + "\r\n;PacketSendRate=30\r\nPacketSendRate=0\r\n",
        "; comentário com acentos\r\n" + Section + "\r\n;PacketSendRate=30\r\nPacketSendRate=1\r\n")]
    public void Only_the_line_changes_and_every_byte_comes_back(string before, string on)
    {
        // With the mark at the start, as some editors write it.
        foreach (var encoding in new[] { new UTF8Encoding(false), new UTF8Encoding(true) })
        {
            File.WriteAllText(Own, before, encoding);
            var bytes = File.ReadAllBytes(Own);
            if (encoding.GetPreamble().Length > 0 && before.StartsWith('['))
            {
                continue;
            }

            var change = StatsConfig.Enable(Own, Backups)!;

            Assert.Equal(on, File.ReadAllText(Own));
            StatsConfig.Restore(change);
            Assert.Equal(bytes, File.ReadAllBytes(Own));
        }
    }

    [Fact]
    public void A_file_that_starts_with_the_mark_and_the_section_is_still_the_one()
    {
        File.WriteAllText(Own, Section + "\r\nPacketSendRate=0\r\n", new UTF8Encoding(true));
        var bytes = File.ReadAllBytes(Own);

        var change = StatsConfig.Enable(Own, Backups);

        Assert.NotNull(change);
        Assert.Equal((byte)0xEF, File.ReadAllBytes(Own)[0]);
        Assert.Contains("PacketSendRate=1", File.ReadAllText(Own));
        StatsConfig.Restore(change);
        Assert.Equal(bytes, File.ReadAllBytes(Own));
    }

    [Fact]
    public async Task A_higher_value_and_the_ports_of_the_person_stay()
    {
        var mine = Section + "\nPacketSendRate=30\nPort=6001\nWebPort=6002\n";
        File.WriteAllText(Own, mine);
        using var link = Link();

        Assert.Equal(RocketLeagueAnswer.Done, await link.EnableAsync());
        Assert.Equal(mine, File.ReadAllText(Own));
        Assert.Equal(Before.Replace("Rate=0", "Rate=1"), File.ReadAllText(Ini));
        await link.DisableAsync();
        Assert.Equal(mine, File.ReadAllText(Own));
        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task Turning_off_keeps_what_the_person_changed_since()
    {
        using var link = Link();
        await link.EnableAsync();
        File.WriteAllText(Ini, Before.Replace("Rate=0", "Rate=1").Replace("5001", "7000") + "Extra=1\n");
        File.WriteAllText(Own, Before.Replace("Rate=0", "Rate=60"));

        await link.DisableAsync();

        Assert.Equal(Before.Replace("5001", "7000") + "Extra=1\n", File.ReadAllText(Ini));
        Assert.Equal(Before.Replace("Rate=0", "Rate=60"), File.ReadAllText(Own));
    }

    [Fact]
    public async Task A_copy_is_kept_and_the_permissions_stay()
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Ini, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        using var link = Link();
        await link.EnableAsync();

        Assert.Equal([Before, Before], Directory.GetFiles(Backups).Select(File.ReadAllText));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Ini));
        }

        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(Ini)!, "*.tmp"));
    }

    [Fact]
    public async Task When_the_second_file_cannot_be_written_the_first_goes_back()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(Path.GetDirectoryName(Own)!, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        using var link = Link();

        Assert.Equal(RocketLeagueAnswer.Failed, await link.EnableAsync());

        Assert.Equal(Before, File.ReadAllText(Ini));
        Assert.Equal(Before, File.ReadAllText(Own));
        Assert.Equal(RocketLeagueState.Off, link.State);
        Assert.False(_settings!.Enabled);
    }

    [Fact]
    public async Task A_line_that_could_not_be_put_back_is_tried_again_at_the_next_start()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = Path.GetDirectoryName(Own)!;
        using var link = Link();
        await link.EnableAsync();
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        Assert.Equal(RocketLeagueAnswer.Failed, await link.DisableAsync());
        Assert.Equal(Before, File.ReadAllText(Ini));
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var next = Link();
        await next.RecoverAsync();

        Assert.Equal(Before, File.ReadAllText(Own));
        Assert.Empty(_settings!.Changes);
    }

    [Fact]
    public async Task One_file_put_back_by_an_update_can_be_turned_on_again_and_both_go_back()
    {
        using var link = Link();
        await link.EnableAsync();
        File.WriteAllText(Ini, Before);

        Assert.Equal(RocketLeagueAnswer.Done, await link.EnableAsync());
        Assert.All([Ini, Own], file => Assert.Contains("PacketSendRate=1", File.ReadAllText(file)));
        await link.DisableAsync();

        Assert.All([Ini, Own], file => Assert.Equal(Before, File.ReadAllText(file)));
    }

    [Fact]
    public async Task A_choice_that_could_not_be_saved_keeps_the_question_to_try_again()
    {
        File.Delete(Own);
        using var game = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        game.Start();
        var port = ((System.Net.IPEndPoint)game.LocalEndpoint).Port;
        File.WriteAllText(Ini, Before.Replace("5001", port.ToString()));
        var fails = false;
        using var link = Link(settings =>
        {
            if (fails)
            {
                throw new IOException("The disk is full.");
            }

            _settings = settings;
            return Task.CompletedTask;
        });
        await link.EnableAsync();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        link.Look(new HashSet<Guid> { _game.Id });
        using var client = await game.AcceptTcpClientAsync(stop.Token);
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(
            """{"Event":"UpdateState","Data":{"MatchGuid":"G","Players":[{"Name":"a","PrimaryId":"Steam|1|0","Shortcut":1,"TeamNum":0}]}}"""
            + """{"Event":"MatchEnded","Data":{"MatchGuid":"G","WinnerTeamNum":0}}{"Event":"MatchDestroyed","Data":{"MatchGuid":"G"}}"""), stop.Token);
        while (link.Candidates.Count == 0)
        {
            await Task.Delay(5, stop.Token);
        }

        fails = true;
        await Assert.ThrowsAsync<IOException>(() => link.ChooseAsync("Steam|1"));

        Assert.NotEmpty(link.Candidates);
    }
}
