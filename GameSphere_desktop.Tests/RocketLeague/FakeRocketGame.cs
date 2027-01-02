using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>A game on a free port of this PC, with invented matches. The app must already have turned the link on.</summary>
internal sealed class FakeRocketGame : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(30));
    private TcpClient? _client;

    public FakeRocketGame(string ini)
    {
        _listener.Start();
        File.WriteAllText(ini, $"[TAGame.MatchStatsExporter_TA]\nPacketSendRate=1\nPort={((IPEndPoint)_listener.LocalEndpoint).Port}\n");
    }

    /// <summary>The app sees the game open and connects.</summary>
    public async Task OpenAsync(TestDesk desk)
    {
        desk.Session.RocketLeague.Look(new HashSet<Guid> { desk.State.Games.Single().Id });
        _client = await _listener.AcceptTcpClientAsync(_limit.Token);
    }

    /// <summary>A whole match: the last state, the end and leaving.</summary>
    public async Task PlayAsync(string guid, params (string Name, string Id, int Team, int Goals, int Saves)[] players)
    {
        var state = new
        {
            Event = "UpdateState",
            Data = new
            {
                MatchGuid = guid,
                Players = players.Select((player, index) => new
                {
                    player.Name, PrimaryId = player.Id, Shortcut = index + 1, TeamNum = player.Team, player.Goals, player.Saves,
                }),
                Game = new { PlaylistId = 11 },
            },
        };
        var text = JsonSerializer.Serialize(state, TestJson.Plain)
            + JsonSerializer.Serialize(new { Event = "MatchEnded", Data = new { MatchGuid = guid, WinnerTeamNum = 0 } }, TestJson.Plain)
            + JsonSerializer.Serialize(new { Event = "MatchDestroyed", Data = new { MatchGuid = guid } }, TestJson.Plain);
        await _client!.GetStream().WriteAsync(Encoding.UTF8.GetBytes(text), _limit.Token);
    }

    public void Dispose()
    {
        _client?.Dispose();
        _listener.Stop();
        _limit.Dispose();
    }
}
