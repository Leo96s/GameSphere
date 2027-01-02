using System.Net;
using System.Net.Sockets;
using System.Text;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>Messages in the form of the page of the game, with invented people.</summary>
public sealed class RocketLeagueReaderIndependentTests
{
    private const string Me = "Steam|1";
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MatchTracker _tracker;

    public RocketLeagueReaderIndependentTests() => _tracker = new MatchTracker(_clock);

    private static string State(int goals = 1, string guid = "G1", string extra = "", string name = "João Não 🚀") =>
        """{"Event":"UpdateState","Data":{"MatchGuid":"GUID","Players":[{"Name":"NAME","PrimaryId":"Steam|1|0","Shortcut":1,"TeamNum":0,"Goals":GOALS,"Score":100EXTRA}],"Game":{"PlaylistId":11,"bOvertime":false,"bReplay":false}}}"""
            .Replace("GUID", guid).Replace("NAME", name).Replace("GOALS", goals.ToString()).Replace("EXTRA", extra);

    private static string Ended(string guid = "G1") =>
        """{"Event":"MatchEnded","Data":{"MatchGuid":"GUID","WinnerTeamNum":0}}""".Replace("GUID", guid);

    private static string Named(string name, string guid = "G1") =>
        """{"Event":"NAME","Data":{"MatchGuid":"GUID"}}""".Replace("NAME", name).Replace("GUID", guid);

    private static string Feat(string name, int shortcut = 1) =>
        """{"Event":"StatfeedEvent","Data":{"MatchGuid":"G1","EventName":"NAME","MainTarget":{"Name":"x","Shortcut":CUT,"TeamNum":0}}}"""
            .Replace("NAME", name).Replace("CUT", shortcut.ToString());

    private MatchResult? Read(params string[] messages)
    {
        MatchResult? result = null;
        foreach (var message in messages)
        {
            result = _tracker.Read(Encoding.UTF8.GetBytes(message), [Me]) ?? result;
        }

        return result;
    }

    private static List<string> Cut(StatsStream stream, byte[] bytes, int size = 1)
    {
        var found = new List<string>();
        for (var at = 0; at < bytes.Length; at += size)
        {
            found.AddRange(stream.Add(bytes.AsSpan(at, Math.Min(size, bytes.Length - at))).Select(Encoding.UTF8.GetString));
        }

        return found;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(100_000)]
    public void Glued_objects_cut_anywhere_also_inside_a_letter_are_read_whole(int size)
    {
        string[] sent = [State(), Ended(), Named("MatchDestroyed")];

        Assert.Equal(sent, Cut(new StatsStream(), Encoding.UTF8.GetBytes(string.Concat(sent)), size));
    }

    [Theory]
    [InlineData("\0\0\r\n###")]
    [InlineData("}}}]\"")]
    public void Garbage_between_objects_does_not_stop_the_next_ones(string garbage)
    {
        var found = Cut(new StatsStream(), Encoding.UTF8.GetBytes(State() + garbage + Ended()), 5);

        Assert.Equal([State(), Ended()], found);
    }

    [Theory]
    // A brace among the garbage, and an object that was cut before its end.
    [InlineData("##{##")]
    [InlineData("""{"Event":"UpdateState","Data":{"MatchGuid":"G1",""")]
    public void An_opening_brace_among_the_garbage_does_not_stop_the_next_ones(string garbage)
    {
        var found = Cut(new StatsStream(), Encoding.UTF8.GetBytes(garbage + State() + Ended() + Named("MatchDestroyed")), 64);

        Assert.Contains(Ended(), found);
    }

    [Fact]
    public void A_message_above_a_megabyte_is_left_out_and_the_next_one_is_read()
    {
        var large = "{\"Event\":\"UpdateState\",\"Data\":\"" + new string('a', StatsStream.MaxMessage + 10) + "\"}";

        Assert.Equal([Ended()], Cut(new StatsStream(), Encoding.UTF8.GetBytes(large + Ended()), 4096));
    }

    [Fact]
    public void Wrong_types_missing_fields_and_bad_text_do_not_stop_the_reading()
    {
        var notUtf8 = Encoding.UTF8.GetBytes(State()).ToArray();
        notUtf8[Array.IndexOf(notUtf8, (byte)0xC3)] = 0xFF;
        Assert.Null(_tracker.Read(notUtf8, [Me]));
        Assert.Null(_tracker.Read("{\"Event\":\"Update\xff\"}"u8.ToArray(), [Me]));
        Assert.Null(Read(
            "[]", "5", "{}", "{\"Event\":\"UpdateState\"}", "{\"Event\":\"UpdateState\",\"Data\":7}",
            "{\"Event\":\"UpdateState\",\"Data\":\"not json\"}", "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":5}}",
            "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":\"G1\",\"Players\":{},\"Game\":[]}}",
            "{\"Event\":\"UpdateState\",\"Data\":{\"MatchGuid\":\"G1\",\"Players\":[null,4,{\"PrimaryId\":9}],\"Game\":{\"PlaylistId\":\"x\"}}}",
            "{\"Event\":\"MatchEnded\",\"Data\":{\"MatchGuid\":\"G1\",\"WinnerTeamNum\":\"0\"}}",
            "{\"Event\":\"StatfeedEvent\",\"Data\":{\"MatchGuid\":\"G1\",\"EventName\":\"Save\",\"MainTarget\":\"me\"}}"));

        var match = Read(State(2, extra: ",\"Shots\":\"many\",\"Saves\":1.5,\"Assists\":99999999999"), Ended(), Named("MatchDestroyed"));

        Assert.Equal((2, 0, 0, 0), (match!.Goals, match.Shots, match.Saves, match.Assists));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"TeamNum\":\"1\",")]
    public void A_match_where_the_team_of_the_person_is_not_known_does_not_count(string team)
    {
        // The person is in the other team than the winner, and the message does not say it in a form that can be read.
        var state = """{"Event":"UpdateState","Data":{"MatchGuid":"G1","Players":[{"Name":"a","PrimaryId":"Steam|1|0",TEAM"Shortcut":1,"Goals":1}]}}"""
            .Replace("TEAM", team);

        Assert.Null(Read(state, Ended(), Named("MatchDestroyed")));
    }

    [Fact]
    public void Data_as_text_is_taken_like_data_as_an_object()
    {
        static string AsText(string message)
        {
            using var document = System.Text.Json.JsonDocument.Parse(message);
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                Event = document.RootElement.GetProperty("Event").GetString(),
                Data = document.RootElement.GetProperty("Data").GetRawText(),
            }, TestJson.Plain);
        }

        var match = Read(AsText(State(3)), AsText(Feat("Save")), AsText(Ended()), AsText(Named("MatchDestroyed")));

        Assert.Equal(3, match!.Goals);
        Assert.Equal(1, match.Feats["Save"]);
    }

    [Fact]
    public void Goals_seen_again_in_the_replay_are_never_counted_from_events()
    {
        var goal = """{"Event":"GoalScored","Data":{"MatchGuid":"G1","Scorer":{"Name":"x","Shortcut":1,"TeamNum":0},"GoalSpeed":0}}""";

        var match = Read(
            State(1), Feat("Goal"), goal, Named("GoalReplayStart"), goal, goal, Feat("Goal"), Feat("EpicSave"),
            Named("GoalReplayEnd"), Feat("Save"), Feat("Invented"), Feat("Save", shortcut: 2), Ended(), Named("MatchDestroyed"));

        Assert.Equal(1, match!.Goals);
        Assert.Equal(new Dictionary<string, int> { ["Goal"] = 1, ["Save"] = 1 }, match.Feats);
    }

    [Fact]
    public void The_app_opened_in_the_middle_takes_the_totals_of_the_last_state()
    {
        var match = Read(State(4), State(5), Ended(), State(6), Named("MatchDestroyed"));

        Assert.Equal(6, match!.Goals);
    }

    [Fact]
    public void Watching_and_training_give_nothing_and_ask_nothing()
    {
        var asked = 0;
        _tracker.Asked += () => asked++;

        // Watching: the account is known and is not in the match.
        Assert.Null(_tracker.Read(Encoding.UTF8.GetBytes(State()), ["Epic|other"]));
        Assert.Null(_tracker.Read(Encoding.UTF8.GetBytes(Ended()), ["Epic|other"]));
        Assert.Null(_tracker.Read(Encoding.UTF8.GetBytes(Named("MatchDestroyed")), ["Epic|other"]));
        // Training has no number.
        Assert.Null(Read(State(guid: ""), Ended(guid: ""), Named("MatchDestroyed", "")));

        Assert.Equal(0, asked);
        Assert.Empty(_tracker.Unknown);
    }

    [Theory]
    [InlineData("MatchDestroyed", "G1")]
    // Without the number, as it can be already gone.
    [InlineData("MatchDestroyed", "")]
    // The message of leaving did not come, and the next match began.
    [InlineData("CountdownBegin", "G2")]
    public void Leaving_before_the_end_counts_as_not_won_with_what_was_done(string last, string guid)
    {
        var seen = _clock.GetUtcNow();
        Read(State(1), Feat("Save"), State(2));
        _clock.Advance(TimeSpan.FromMinutes(1));

        var match = Read(Named(last, guid));

        Assert.Equal((true, false, 2, 100, seen), (match!.Left, match.Won, match.Goals, match.Score, match.EndedAt));
        Assert.Equal(1, match.Feats["Save"]);
        Assert.Equal(MatchTracker.KeyOf("G1", Me), match.Key);
    }

    [Fact]
    public void Leaving_counts_when_the_last_state_no_longer_has_the_person()
    {
        var empty = """{"Event":"UpdateState","Data":{"MatchGuid":"G1","Players":[],"Game":{"bReplay":false}}}""";

        Assert.Equal(2, Read(State(2), empty, Named("MatchDestroyed"))!.Goals);
    }

    [Fact]
    public void Going_back_and_finishing_gives_the_end_with_the_same_key_and_all_the_feats()
    {
        var left = Read(State(1), Feat("Save"), Named("MatchDestroyed"));

        var end = Read(State(3), Feat("Save"), Ended(), Named("MatchDestroyed"));

        Assert.Equal((left!.Key, false, true, 3, 2), (end!.Key, end.Left, end.Won, end.Goals, end.Feats["Save"]));
    }

    [Fact]
    public void A_match_that_ended_is_never_also_left()
    {
        Assert.False(Read(State(1), Ended(), Named("MatchDestroyed"))!.Left);
        // What the game still sends of it.
        Assert.Null(Read(State(1), Named("MatchDestroyed")));
    }

    [Fact]
    public void Leaving_does_not_count_without_having_played_or_when_someone_already_won()
    {
        // Cancelled before the start.
        Assert.Null(Read(State(0).Replace("\"Score\":100", "\"Score\":0"), Named("MatchDestroyed")));
        // The app was opened after the end, so the winner is not known.
        Assert.Null(Read(State(1, "G2").Replace("\"bReplay\"", "\"bHasWinner\":true,\"bReplay\""), Named("MatchDestroyed", "G2")));
        // A replay, also one that the app did not see being opened.
        Assert.Null(Read(State(1, "G3").Replace("\"bReplay\":false", "\"bReplay\":true"), Named("MatchDestroyed", "G3")));
        Assert.Null(Read(Named("ReplayCreated", "G4"), State(1, "G4"), Named("MatchDestroyed", "G4")));
    }

    [Fact]
    public void A_pause_in_the_middle_is_not_leaving()
    {
        Read(State(1));

        Assert.Null(_tracker.Stop([Me]));

        Assert.False(Read(State(2), Ended(), Named("MatchDestroyed"))!.Left);
    }

    [Fact]
    public void A_match_that_went_on_during_a_pause_is_not_taken_as_left()
    {
        Read(State(1));
        _tracker.Stop([Me]);

        // It can have been won in the meantime.
        Assert.Null(Read(Named("CountdownBegin", "G2")));
    }

    [Fact]
    public void Watching_the_replay_of_a_match_that_was_left_does_not_change_it()
    {
        Assert.True(Read(State(1), Named("MatchDestroyed"))!.Left);
        var replay = State(2).Replace("\"bReplay\":false", "\"bReplay\":true");

        Assert.Null(Read(replay, Feat("Save"), Ended(), Named("MatchDestroyed")));
    }

    [Theory]
    [InlineData("MatchEnded")]
    [InlineData("PodiumStart")]
    public void A_match_with_an_end_that_cannot_be_read_is_not_left(string end)
    {
        Assert.Null(Read(State(1), Named(end), Named("MatchDestroyed")));
    }

    [Fact]
    public void The_feats_follow_the_account_and_not_the_place_in_the_match()
    {
        static string Both(int mine, int theirs) =>
            """{"Event":"UpdateState","Data":{"MatchGuid":"G1","Players":[{"Name":"a","PrimaryId":"Steam|1|0","Shortcut":MINE,"TeamNum":0,"Score":9},{"Name":"b","PrimaryId":"Steam|2|0","Shortcut":THEIRS,"TeamNum":0,"Score":9}],"Game":{"bReplay":false}}}"""
                .Replace("MINE", mine.ToString()).Replace("THEIRS", theirs.ToString());

        var match = Read(Both(1, 3), Feat("EpicSave"), Feat("HatTrick", 3), Both(3, 1), Ended(), Named("MatchDestroyed"));

        Assert.Equal(new Dictionary<string, int> { ["EpicSave"] = 1 }, match!.Feats);
    }

    [Fact]
    public void The_date_of_leaving_is_when_the_person_was_last_there()
    {
        var seen = _clock.GetUtcNow();
        Read(State(1));
        _clock.Advance(TimeSpan.FromMinutes(6));

        var match = Read(State(5).Replace("Steam|1|0", "Steam|2|0"), Named("MatchDestroyed"));

        Assert.Equal((seen, 1), (match!.EndedAt, match.Goals));
    }

    [Fact]
    public void Who_left_without_being_known_is_asked()
    {
        Assert.Null(_tracker.Read(Encoding.UTF8.GetBytes(State(2)), []));
        Assert.Null(_tracker.Read(Encoding.UTF8.GetBytes(Named("MatchDestroyed")), []));

        Assert.Single(_tracker.Unknown);
        Assert.True(_tracker.Choose(Me)!.Left);
    }

    [Fact]
    public void The_end_waits_ten_seconds_for_the_last_state()
    {
        Assert.Null(Read(State(1), Ended()));
        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Null(_tracker.Due([Me]));
        Assert.Null(Read(State(2)));
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(2, _tracker.Due([Me])!.Goals);
        Assert.Null(_tracker.Due([Me]));
        Assert.Null(Read(State(3), Named("MatchDestroyed")));
    }

    [Fact]
    public void A_second_player_of_the_same_screen_is_not_the_person_and_the_key_hides_the_number()
    {
        Assert.Equal("Epic|abc", MatchTracker.Account("Epic|abc|0"));
        Assert.Null(MatchTracker.Account("Steam|1|1"));
        Assert.Null(MatchTracker.Account("Unknown"));
        var match = Read(State(), Ended(), Named("MatchDestroyed"));

        Assert.Equal(MatchTracker.KeyOf("G1", Me), match!.Key);
        Assert.NotEqual(MatchTracker.KeyOf("G1", "Steam|2"), match.Key);
        Assert.NotEqual(MatchTracker.KeyOf("G2", Me), match.Key);
    }

    [Fact]
    public async Task A_connection_that_closes_after_the_end_still_gives_the_match()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var matches = new TaskCompletionSource<MatchResult>();
        var reading = StatsReader.RunAsync(
            ((IPEndPoint)game.LocalEndpoint).Port, _tracker, () => [Me], (match, _) => matches.TrySetResult(match), _clock, stop.Token);
        using (var client = await game.AcceptTcpClientAsync(stop.Token))
        {
            await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(State(2) + Ended()), stop.Token);
        }

        Assert.Equal(2, (await matches.Task.WaitAsync(stop.Token)).Goals);
        await stop.CancelAsync();
        await reading;
    }
}
