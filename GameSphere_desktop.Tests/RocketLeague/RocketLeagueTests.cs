using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GameSphere_desktop.Tests.RocketLeague;

public sealed class RocketLeagueTests : IDisposable
{
    private const string Me = "Epic|0123456789abcdef0123456789abcdef";
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private static string State(int goals, bool replay = false) =>
        """{"Event":"UpdateState","Data":{"MatchGuid":"ABC","Players":[{"Name":"Ana {1}","PrimaryId":"ME|0","Shortcut":1,"TeamNum":0,"Goals":GOALS,"Shots":4,"Score":310},{"Name":"Rui","PrimaryId":"Steam|7|0","Shortcut":2,"TeamNum":1,"Goals":9}],"Game":{"PlaylistId":11,"bOvertime":true,"bReplay":REPLAY}}}""".Replace("ME", Me).Replace("GOALS", goals.ToString()).Replace("REPLAY", replay ? "true" : "false");

    private const string Feat = """{"Event":"StatfeedEvent","Data":"{\"MatchGuid\":\"ABC\",\"EventName\":\"HatTrick\",\"MainTarget\":{\"Name\":\"Ana {1}\",\"Shortcut\":1,\"TeamNum\":0}}"}""";
    private const string Ended = """{"Event":"MatchEnded","Data":{"MatchGuid":"ABC","WinnerTeamNum":0}}""";
    private const string Destroyed = """{"Event":"MatchDestroyed","Data":{"MatchGuid":"ABC"}}""";

    [Fact]
    public void Objects_are_cut_out_of_any_pieces_and_garbage()
    {
        var stream = new StatsStream();
        var text = Encoding.UTF8.GetBytes("junk}{\"a\":\"}{\\\"\"}{\"b\":{}}xx{\"c\":1");
        var found = text.SelectMany(one => stream.Add([one])).ToList();

        Assert.Equal(["{\"a\":\"}{\\\"\"}", "{\"b\":{}}"], found.Select(Encoding.UTF8.GetString));
        Assert.Empty(stream.Add(Enumerable.Repeat((byte)'x', 2 * StatsStream.MaxMessage).Prepend((byte)'{').ToArray()));
        Assert.Single(stream.Add("{\"d\":2}"u8.ToArray()));
    }

    [Fact]
    public void A_finished_match_has_only_the_numbers_of_the_person()
    {
        var tracker = new MatchTracker(TimeProvider.System);
        var match = Play(tracker, "{broken", "{\"Event\":5}", State(3), Feat, Ended, State(4), Destroyed);

        Assert.Equal((4, 4, 310, true, true, 11), (match!.Goals, match.Shots, match.Score, match.Won, match.Overtime, match.Playlist));
        Assert.Equal(1, match.Feats["HatTrick"]);
        Assert.Equal(MatchTracker.KeyOf("ABC", Me), match.Key);
        Assert.DoesNotContain("Rui", System.Text.Json.JsonSerializer.Serialize(match, TestJson.Plain));
    }

    [Fact]
    public void Replays_do_not_count()
    {
        Assert.Null(Play(new MatchTracker(TimeProvider.System), State(1, replay: true), Destroyed));
        // Already on when the app began to read, so it was not played now.
        Assert.Null(Play(new MatchTracker(TimeProvider.System), State(1, replay: true), Feat, Ended, Destroyed));
        var match = Play(new MatchTracker(TimeProvider.System), State(1), State(1, replay: true), Feat, Ended, Destroyed);
        Assert.Empty(match!.Feats);
    }

    [Fact]
    public void The_file_of_the_game_changes_one_line_and_goes_back()
    {
        var path = Path.Combine(_folder, "DefaultStatsAPI.ini");
        var before = "[TAGame.MatchStatsExporter_TA]\r\nPacketSendRate=0\r\nPort=5001\r\n";
        File.WriteAllText(path, before);

        var change = StatsConfig.Enable(path, Path.Combine(_folder, "backups"));

        Assert.Equal(before.Replace("Rate=0", "Rate=1"), File.ReadAllText(path));
        Assert.Equal(5001, StatsConfig.PortOf(path));
        Assert.Single(Directory.GetFiles(Path.Combine(_folder, "backups")));
        StatsConfig.Restore(change!);
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void A_higher_rate_and_a_link_are_left_alone()
    {
        var path = Path.Combine(_folder, "DefaultStatsAPI.ini");
        File.WriteAllText(path, "PacketSendRate=30\n");
        Assert.Null(StatsConfig.Enable(path, _folder));
        var link = Path.Combine(_folder, "TAStatsAPI.ini");
        File.CreateSymbolicLink(link, path);
        Assert.Throws<IOException>(() => StatsConfig.Enable(link, _folder));
    }

    [Fact]
    public void A_file_with_the_section_and_no_line_gets_the_line_and_loses_it_again()
    {
        var path = Path.Combine(_folder, "TAStatsAPI.ini");
        var before = "[TAGame.MatchStatsExporter_TA]\r\nPort=5001\r\n\r\n[Other]\r\nPacketSendRate=0\r\n";
        File.WriteAllText(path, before);

        var change = StatsConfig.Enable(path, Path.Combine(_folder, "backups"));

        Assert.Equal(before.Replace("_TA]\r\n", "_TA]\r\nPacketSendRate=1\r\n"), File.ReadAllText(path));
        Assert.True(StatsConfig.IsStillOn(path));
        StatsConfig.Restore(change!);
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void A_file_without_the_section_is_not_the_one_and_is_left_alone()
    {
        var path = Path.Combine(_folder, "TAStatsAPI.ini");
        File.WriteAllText(path, "[Other]\nPort=1\n");

        Assert.False(StatsConfig.Counts(path));
        Assert.Null(StatsConfig.Enable(path, _folder));
        Assert.Equal("[Other]\nPort=1\n", File.ReadAllText(path));
    }

    [Fact]
    public async Task The_game_is_read_and_nothing_is_sent_to_it()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        var matches = new TaskCompletionSource<MatchResult>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var reading = StatsReader.RunAsync(
            ((IPEndPoint)game.LocalEndpoint).Port, new MatchTracker(TimeProvider.System), () => [Me], (match, _) => matches.TrySetResult(match),
            TimeProvider.System, stop.Token);

        using var client = await game.AcceptTcpClientAsync(stop.Token);
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(State(2) + Ended + Destroyed), stop.Token);

        Assert.Equal(2, (await matches.Task.WaitAsync(stop.Token)).Goals);
        Assert.Equal(0, client.Available);
        await stop.CancelAsync();
        await reading;
    }

    private static MatchResult? Play(MatchTracker tracker, params string[] messages)
    {
        MatchResult? result = null;
        foreach (var message in messages)
        {
            result = tracker.Read(Encoding.UTF8.GetBytes(message), [Me]) ?? result;
        }

        return result;
    }
}

public sealed class RocketLeagueQueueTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void A_match_waits_in_the_queue_and_counts_as_pending()
    {
        var data = new DataFolder(_folder);
        var match = new MatchResult(Guid.NewGuid(), DateTimeOffset.UnixEpoch, true, false, 1, 2, 0, 0, 0, 3, 100, 11, new Dictionary<string, int>());
        var outbox = new Outbox(data, new FileErrorLog(data, TimeProvider.System));
        outbox.QueueMatch(Guid.NewGuid(), match);
        outbox.QueueMatch(Guid.NewGuid(), match);
        outbox.Hold();

        var again = new Outbox(data, new FileErrorLog(data, TimeProvider.System));

        Assert.Equal((1, 1), (again.PendingCount, again.HeldCount));
        again.DropHeld();
        Assert.Empty(again.Items);
    }

    [Fact]
    public void The_end_takes_the_place_of_having_left_and_never_the_other_way()
    {
        var data = new DataFolder(_folder);
        var outbox = new Outbox(data, new FileErrorLog(data, TimeProvider.System));
        var game = Guid.NewGuid();
        var left = new MatchResult(
            Guid.NewGuid(), DateTimeOffset.UnixEpoch, false, false, 1, 2, 0, 0, 0, 3, 100, 11, new Dictionary<string, int>(), Left: true);
        var end = left with { EndedAt = left.EndedAt.AddMinutes(3), Won = true, Left = false };
        outbox.QueueMatch(game, left);
        var sending = outbox.Matches.Single();

        outbox.QueueMatch(game, end);
        // The answer to the one that was being sent does not take the newer one away.
        outbox.AcceptMatch(sending, []);
        outbox.QueueMatch(game, left);

        Assert.Equal(end.EndedAt, Assert.Single(outbox.Matches).Result.EndedAt);
        Assert.False(outbox.Matches[0].Result.Left);
        // Also when the clock of the PC went back in the meantime.
        var other = left with { Key = Guid.NewGuid() };
        outbox.QueueMatch(game, other);
        outbox.QueueMatch(game, other with { EndedAt = other.EndedAt.AddMinutes(-1), Left = false });
        Assert.False(outbox.Matches[1].Result.Left);
        outbox.DropMatch(other.Key);
        outbox.AcceptMatch(outbox.Matches[0], []);
        Assert.Empty(outbox.Matches);
    }
}
