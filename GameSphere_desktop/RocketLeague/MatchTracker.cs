using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace GameSphere_desktop.RocketLeague;

/// <summary>A match of the person, with nothing about anyone else. It is what the server takes.</summary>
/// <param name="Left">The person left before the end: it is not won, and it is replaced if they go back and finish it.</param>
public sealed record MatchResult(
    Guid Key, DateTimeOffset EndedAt, bool Won, bool Overtime, int Goals, int Shots, int Assists, int Saves, int Demos, int Touches,
    int Score, int Playlist, IReadOnlyDictionary<string, int> Feats, bool Left = false);

/// <summary>Who played a match, only to ask the person once which one they are. Never stored.</summary>
public sealed record MatchPlayer(string Name, string Id, int Goals, int Saves);

/// <summary>Follows the messages of one match at a time. Anything unexpected in a message is left out.</summary>
public sealed class MatchTracker(TimeProvider clock)
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);
    private static readonly HashSet<string> KnownFeats =
    [
        "HatTrick", "EpicSave", "Savior", "AerialGoal", "BicycleHit", "OvertimeGoal", "MVP", "Assist", "Save", "Goal", "Shot",
        "Demolish", "Win",
    ];
    private Match? _match;
    // Kept in case the person goes back to it.
    private Match? _left;
    // The number of the last one that ended. What still comes of it is not a match that was left.
    private string? _ended;

    /// <summary>The players of the last match that ended without the person being known, until they choose or close.</summary>
    public IReadOnlyList<MatchPlayer> Unknown { get; private set; } = [];

    private Func<string, MatchResult?>? _unknownResult;

    /// <summary>There is someone to ask about.</summary>
    public event Action? Asked;

    /// <summary>The game sent a message.</summary>
    public event Action? Received;

    /// <summary>The match of the one the person chose, when it can count. The names are forgotten.</summary>
    public MatchResult? Choose(string? id)
    {
        var result = id is null ? null : _unknownResult?.Invoke(id);
        (Unknown, _unknownResult) = ([], null);
        _left?.KeepOnly(id);
        return result;
    }

    /// <summary><c>platform|account</c> of an id of the game. Null for a second player of the same screen.</summary>
    public static string? Account(string? primaryId) =>
        primaryId?.Split('|') is [var platform, var account, .. var rest] && account.Length > 0 && rest is [] or ["0"]
            ? $"{platform}|{account}"
            : null;

    public static Guid KeyOf(string matchGuid, string account) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(matchGuid + "\n" + account)).AsSpan(0, 16));

    /// <param name="message">One JSON object of the game.</param>
    /// <param name="mine">The accounts that the person is known to be.</param>
    /// <returns>The match that this message finished.</returns>
    public MatchResult? Read(ReadOnlyMemory<byte> message, IReadOnlyCollection<string> mine)
    {
        Received?.Invoke();
        try
        {
            // Bad bytes, as of a name, are replaced, so that the rest of the message is not lost.
            if (!Utf8.IsValid(message.Span))
            {
                message = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(message.Span));
            }

            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            if (Text(root, "Event") is not { } name || !root.TryGetProperty("Data", out var data))
            {
                return null;
            }

            using var inner = data.ValueKind == JsonValueKind.String ? JsonDocument.Parse(data.GetString()!) : null;
            data = inner?.RootElement ?? data;
            return data.ValueKind == JsonValueKind.Object ? Handle(name, data, mine) : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            // The message is not kept or logged, because it has the names of others.
            return null;
        }
    }

    /// <summary>A match that ended waits a while for its last numbers.</summary>
    public MatchResult? Due(IReadOnlyCollection<string> mine) =>
        _match is { EndedAt: { } ended } && clock.GetUtcNow() - ended >= LongestWait ? Finish(mine) : null;

    /// <summary>The reading was stopped. A match that had not ended waits for the next one.</summary>
    public MatchResult? Stop(IReadOnlyCollection<string> mine)
    {
        if (_match is { EndedAt: not null })
        {
            return Finish(mine);
        }

        if (_match is not null)
        {
            // It can end while nobody is looking.
            _match.IsLive = false;
        }

        return null;
    }

    /// <summary>The connection or the match ended.</summary>
    public MatchResult? Finish(IReadOnlyCollection<string> mine)
    {
        var match = _match;
        _match = null;
        // A replay of the history was never played now.
        if (match is not { IsHistory: false })
        {
            return null;
        }

        // Without the end, the person left before it. When it ended and it is not known who won, it is not that.
        var isLeft = match.EndedAt is null;
        if (isLeft && (!match.IsLive || match.HasEnded || match.Guid == _ended))
        {
            return null;
        }

        (_left, _ended) = isLeft ? (match, _ended) : (null, match.Guid);
        var players = isLeft ? match.Seen : match.Players;
        // Nobody left a match that did not start.
        MatchResult? Of(string account) => players.TryGetValue(account, out var player) && (!isLeft || player.HasPlayed)
            ? new MatchResult(
                KeyOf(match.Guid, account), match.EndedAt ?? player.At, !isLeft && player.Team == match.Winner, match.Overtime,
                player.Goals, player.Shots, player.Assists, player.Saves, player.Demos, player.Touches, player.Score, match.Playlist,
                match.Feats.Where(feat => feat.Key.Account == account).ToDictionary(feat => feat.Key.Feat, feat => feat.Value), isLeft)
            : null;

        if (mine.FirstOrDefault(players.ContainsKey) is { } own)
        {
            var result = Of(own);
            _left?.KeepOnly(own);
            return result;
        }

        // Known to be someone else: it was watched, not played. Only without any known account is it asked.
        if (mine.Count == 0 && (isLeft ? players.Values.Any(player => player.HasPlayed) : players.Count > 0))
        {
            Unknown = [.. players.Select(player => new MatchPlayer(player.Value.Name, player.Key, player.Value.Goals, player.Value.Saves))];
            _unknownResult = Of;
            Asked?.Invoke();
            return null;
        }

        _left = null;
        return null;
    }

    private MatchResult? Handle(string name, JsonElement data, IReadOnlyCollection<string> mine)
    {
        var number = Text(data, "MatchGuid") is { Length: > 0 and <= 100 } found ? found : null;
        // A replay loaded from the history can have the number of the match that just ended, which counts first.
        if (name == "ReplayCreated")
        {
            var pending = Finish(mine);
            _match = number is null ? null : new Match(number) { IsHistory = true };
            return pending;
        }

        // Training has no number. Leaving can come without it.
        if (number is not { } guid)
        {
            return name == "MatchDestroyed" ? Finish(mine) : null;
        }

        MatchResult? finished = null;
        if (_match is not null && _match.Guid != guid)
        {
            finished = Finish(mine);
        }

        if (_match is null && _left?.Guid == guid)
        {
            // Back in it, or watching its replay, which is known at the next state.
            _match = _left;
            _match.IsLive = false;
        }

        var match = _match ??= new Match(guid);
        switch (name)
        {
            case "UpdateState":
                Update(match, data);
                break;
            case "GoalReplayStart":
                match.IsReplay = true;
                break;
            case "GoalReplayEnd":
                match.IsReplay = false;
                break;
            case "StatfeedEvent" when match is { IsLive: true, IsReplay: false } && Text(data, "EventName") is { } feat && KnownFeats.Contains(feat)
                && data.TryGetProperty("MainTarget", out var target) && target.ValueKind == JsonValueKind.Object
                && Team(target) is { } side
                && match.AccountOf(Number(target, "Shortcut"), side) is { } account:
                var key = (account, feat);
                match.Feats[key] = Math.Min(match.Feats.GetValueOrDefault(key) + 1, 200);
                break;
            case "MatchEnded" or "PodiumStart":
                match.HasEnded = true;
                if (name == "MatchEnded" && match.IsLive && data.TryGetProperty("WinnerTeamNum", out var winner)
                    && winner.TryGetInt32(out var team))
                {
                    match.Winner = team;
                    match.EndedAt ??= clock.GetUtcNow();
                }

                break;
            case "MatchDestroyed":
                return Finish(mine) ?? finished;
        }

        return finished;
    }

    private void Update(Match match, JsonElement data)
    {
        if (data.TryGetProperty("Game", out var game) && game.ValueKind == JsonValueKind.Object)
        {
            match.IsReplay = IsTrue(game, "bReplay");
            match.HasEnded |= IsTrue(game, "bHasWinner");
            match.Overtime |= IsTrue(game, "bOvertime");
            match.Playlist = Math.Clamp(Number(game, "PlaylistId"), 0, 10_000);
        }

        // A replay that was already on when the app began to read was not played now.
        match.IsLive |= !match.IsReplay;
        if (!match.IsLive || !data.TryGetProperty("Players", out var players) || players.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var seen = new Dictionary<string, Player>();
        foreach (var player in players.EnumerateArray().Take(16))
        {
            if (player.ValueKind == JsonValueKind.Object && Account(Text(player, "PrimaryId")) is { } account
                && Team(player) is { } side)
            {
                int Stat(string stat, int most) => Math.Clamp(Number(player, stat), 0, most);
                seen[account] = new Player(
                    Text(player, "Name") is { Length: <= 64 } display ? display : "", Number(player, "Shortcut"), side,
                    Stat("Goals", 100), Stat("Shots", 200), Stat("Assists", 100), Stat("Saves", 200), Stat("Demos", 200),
                    Stat("Touches", 5000), Stat("Score", 20_000), clock.GetUtcNow());
            }
        }

        // After the end, someone who already left keeps the numbers they had.
        if (match.EndedAt is null)
        {
            match.Players.Clear();
        }

        foreach (var (account, player) in seen)
        {
            match.Players[account] = player;
            match.Seen[account] = player;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;

    // Never taken as the team 0 when it is missing.
    private static int? Team(JsonElement player) =>
        player.TryGetProperty("TeamNum", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var team)
            && team is 0 or 1
            ? team
            : null;

    private static bool IsTrue(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private sealed record Player(
        string Name, int Shortcut, int Team, int Goals, int Shots, int Assists, int Saves, int Demos, int Touches, int Score,
        DateTimeOffset At)
    {
        public bool HasPlayed => Touches > 0 || Score > 0;
    }

    private sealed class Match(string guid)
    {
        public string Guid { get; } = guid;

        public Dictionary<string, Player> Players { get; } = [];

        /// <summary>Everyone who was in it, also after they left.</summary>
        public Dictionary<string, Player> Seen { get; } = [];

        /// <summary>A state of the match itself, and not of a replay, came since the reading began.</summary>
        public bool IsLive { get; set; }

        /// <summary>The game says that it is over, even if it is not known who won.</summary>
        public bool HasEnded { get; set; }

        public Dictionary<(string Account, string Feat), int> Feats { get; } = [];

        // The number of a player in the match can change when they leave and come back.
        public string? AccountOf(int shortcut, int team) =>
            Players.FirstOrDefault(player => player.Value.Shortcut == shortcut && player.Value.Team == team).Key;

        /// <summary>Leaves only what is of this account.</summary>
        public void KeepOnly(string? own)
        {
            foreach (var account in Seen.Keys.Union(Players.Keys).Where(account => account != own).ToList())
            {
                Seen.Remove(account);
                Players.Remove(account);
            }

            foreach (var feat in Feats.Keys.Where(feat => feat.Account != own).ToList())
            {
                Feats.Remove(feat);
            }
        }

        public bool IsReplay { get; set; }

        /// <summary>A replay loaded from the history of matches.</summary>
        public bool IsHistory { get; init; }

        public bool Overtime { get; set; }

        public int Playlist { get; set; }

        public int? Winner { get; set; }

        public DateTimeOffset? EndedAt { get; set; }
    }
}
