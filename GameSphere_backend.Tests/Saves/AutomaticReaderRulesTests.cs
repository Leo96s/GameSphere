#nullable enable

using System;
using System.Buffers;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

/// <summary>The precisions of the plan that came after the review.</summary>
public sealed class AutomaticReaderRulesTests
{
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    [Theory]
    [InlineData("totalkills", "mobs")]
    [InlineData("KILLCOUNT", "mobs")]
    [InlineData("TOTALKILLS", "mobs")]
    [InlineData("total_killcount", null)]
    [InlineData("deathcount", "deaths")]
    [InlineData("TOTALDEATHS", "deaths")]
    [InlineData("jumpcount", "jumps")]
    [InlineData("TotalJUMPS", "jumps")]
    public void Joined_names_of_the_old_reader_are_still_read(string name, string? key)
    {
        // "total_killcount" is "totalkillcount", which the old reader did not accept either.
        AssertReading($$"""{"{{name}}":5}""", key is null ? "" : $"{key}=5");
    }

    [Theory]
    [InlineData("""{"jumps":120,"controls":{"jump":32}}""", "jumps=120")]
    [InlineData("""{"controls":{"jump":32}}""", "")]
    [InlineData("""{"keyBindings":{"jumps":32}}""", "")]
    [InlineData("""{"jump":32}""", "")]
    [InlineData("""{"dodge":32,"trade":1,"death":2}""", "")]
    [InlineData("""{"totalJump":32}""", "jumps=32")]
    [InlineData("""{"jumpNumber":32}""", "jumps=32")]
    [InlineData("""{"bossKill":3}""", "auto:kills:boss=3")]
    public void Controls_and_singular_words_alone_are_not_counters(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("timesKilled", "")]
    [InlineData("timesDefeated", "")]
    [InlineData("playerKilled", "")]
    [InlineData("timesBossSlain", "")]
    [InlineData("enemyDefeats", "")]
    [InlineData("bossDefeats", "")]
    [InlineData("playersKilled", "auto:kills:player=5")]
    [InlineData("defeats", "auto:losses=5")]
    public void Who_died_is_never_guessed(string name, string expected)
    {
        AssertReading($$"""{"{{name}}":5}""", expected);
    }

    [Theory]
    [InlineData("af")]
    [InlineData("\u00AF")]
    [InlineData("k")]
    public void Short_wrong_key_of_the_xor_does_not_beat_the_right_one(string key)
    {
        AssertReading(Xor(Utf8("kills=12\ndeaths=3\n"), key), "deaths=3, mobs=12");
    }

    [Theory]
    [InlineData("""<stat name="kills" value="3" count="10"/>""", "mobs=3")]
    [InlineData("""<stat name="kills" amount="10" count="4"/>""", "mobs=4")]
    [InlineData("""<a><stat name="kills"><amount>9</amount><value>3</value></stat></a>""", "mobs=3")]
    [InlineData("""[{"name":"kills","value":3,"count":10}]""", "mobs=3")]
    [InlineData("""[{"name":"kills","count":10,"value":3}]""", "mobs=3")]
    [InlineData("""[{"name":"kills","amount":10,"count":4}]""", "mobs=4")]
    public void Value_of_a_pair_is_the_same_in_json_and_xml(string content, string expected)
    {
        AssertReading(content, expected);
    }

    [Theory]
    [InlineData("""{"friends":[{"name":"Leonor","kills":7777}]}""")]
    [InlineData("""{"party":{"kills":5},"teamStats":{"deaths":5},"guild":{"jumps":5}}""")]
    [InlineData("""{"leaderboards":[{"name":"kills","value":9}],"highScores":[{"kills":9}],"scoreBoard":{"deaths":2}}""")]
    [InlineData("""{"teammates":{"kills":{"boss":5}},"opponent":{"deaths":1},"rivals":{"jumps":1}}""")]
    [InlineData("""<save><Friend name="Leonor" kills="7777"/></save>""")]
    [InlineData("""<Leaderboard><Entry kills="9"/></Leaderboard>""")]
    [InlineData("""<save><ally><kills>9</kills></ally></save>""")]
    [InlineData("[friend]\nkills=7777\n")]
    [InlineData("[clan.1]\ndeaths=7\n[squad]\njumps=3\n[ranking]\nkills=1\n")]
    public void Counters_of_other_people_give_nothing(string content)
    {
        AssertReading(content, "");
    }

    [Theory]
    [InlineData("""{"friends":3}""")]
    [InlineData("""{"friendsMade":3}""")]
    [InlineData("""<save><friends>3</friends></save>""")]
    [InlineData("[stats]\nfriends=3\n")]
    public void Friends_as_the_counter_itself_still_count(string content)
    {
        AssertReading(content, "auto:friends=3");
    }

    [Theory]
    [InlineData("""{"EnemiesKilled":5}""", "mobs=5")]
    [InlineData("""{"kills":{"enemy":5}}""", "mobs=5")]
    [InlineData("""{"kills":5,"enemiesKilled":5}""", "mobs=5")]
    [InlineData("""{"kills":9,"enemiesKilled":5}""", "mobs=9")]
    [InlineData("""{"enemiesKilled":5,"kills":9}""", "mobs=9")]
    [InlineData("""{"enemiesKilled":5,"enemyKills":6,"totalKills":9}""", "mobs=9")]
    [InlineData("""{"enemiesKilled":5,"enemyKills":6}""", "")]
    [InlineData("""{"kills":4,"totalKills":5,"enemiesKilled":4}""", "")]
    [InlineData("""{"enemiesKilled":4,"kills":4,"totalKills":5}""", "")]
    [InlineData("""{"enemyHeadshots":2,"headshots":7}""", "auto:headshots:enemy=2, auto:headshots=7")]
    public void Kills_of_enemies_are_the_kills_and_the_total_comes_first(string content, string expected)
    {
        AssertReading(content, string.Join(", ", expected.Split(", ").Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void Kills_of_enemies_have_no_measure_of_their_own()
    {
        Assert.DoesNotContain("auto:kills:enemy", MetricLadders.All.Keys);
        Assert.DoesNotContain("auto:kills:enemy", CounterVocabulary.Keys);
        Assert.Contains("auto:headshots:enemy", MetricLadders.All.Keys);
    }

    [Fact]
    public void Layers_count_together_for_the_size_limit()
    {
        // 20 MB out of the gzip and 15 MB out of the Base64 inside it.
        var text = Utf8("kills=1\n;" + new string('a', 15 * 1024 * 1024));

        Assert.Null(Reader.Read(Gzip(Base64(text))));
    }

    [Fact]
    public void Candidates_of_the_xor_are_not_copied_for_each_one()
    {
        var content = Xor(Utf8("{\"kills\":1,\"x\":\"" + new string('a', 4 * 1024 * 1024)), "Zr9!qLm2");
        var before = GC.GetAllocatedBytesForCurrentThread();

        Assert.Null(Reader.Read(content));

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 40L * 1024 * 1024);
    }

    [Fact]
    public async Task At_most_two_readings_run_at_the_same_time()
    {
        var reader = new AutomaticReader(TimeSpan.FromMinutes(1));
        using var content = new Blocking(Utf8("kills=1\n"));
        var token = TestContext.Current.CancellationToken;
        var readings = Enumerable.Range(0, 4)
            .Select(_ => Task.Factory.StartNew(() => reader.Read(content.Whole), token, TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToList();

        await Task.Delay(500, token);
        var inside = content.Inside;
        content.Open();

        Assert.All(await Task.WhenAll(readings), Assert.NotNull);
        Assert.Equal(2, inside);
    }

    private static void AssertReading(string content, string expected) => AssertReading(Utf8(content), expected);

    private static void AssertReading(byte[] content, string expected) =>
        Assert.Equal(expected, string.Join(", ", (Reader.Read(content)?.Metrics.Select(metric => $"{metric.Key}={metric.Value}") ?? [])
            .Order(StringComparer.Ordinal)));

    /// <summary>Content that stops whoever starts to read it, until it is opened.</summary>
    private sealed class Blocking(byte[] content) : MemoryManager<byte>
    {
        private readonly ManualResetEventSlim _open = new();
        private int _inside;

        public int Inside => Volatile.Read(ref _inside);

        // Not the Memory property, which asks for the span before anyone reads.
        public Memory<byte> Whole => CreateMemory(content.Length);

        public void Open() => _open.Set();

        public override Span<byte> GetSpan()
        {
            if (!_open.IsSet)
            {
                Interlocked.Increment(ref _inside);
                _open.Wait();
            }

            return content;
        }

        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        public override void Unpin()
        {
        }

        protected override void Dispose(bool disposing) => _open.Dispose();
    }
}
