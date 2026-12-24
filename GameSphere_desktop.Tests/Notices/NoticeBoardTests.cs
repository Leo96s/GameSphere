using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Notices;

/// <summary>Criterion 115: when a notice is shown, and what it says.</summary>
public sealed class NoticeBoardTests
{
    private static readonly LocalGame Dave = Game("Dave the Diver", 2940);
    private static readonly LocalGame Celeste = Game("Celeste", null) with
    {
        SaveQuestion = [new SaveCandidate("/saves/a.sav", 1, default, true), new SaveCandidate("/saves/b.sav", 1, default, true)],
    };

    [Fact]
    public void One_notice_for_a_session_with_achievements()
    {
        using var desk = new Desk();

        desk.Board.Tell(Summary(Dave, 100, 100) with { GameMinutes = 2940 });
        desk.Settle();

        var notice = Assert.Single(desk.Shown);
        Assert.Equal(("2 conquistas em Dave the Diver", "Já tens 49 h neste jogo.", "+200 XP"), (notice.Title, notice.Body, notice.XpText));
        Assert.Equal((NoticeKind.Earned, Dave.Id), (notice.Kind, notice.Game));
    }

    [Fact]
    public void Without_the_hours_of_the_site_the_notice_says_none()
    {
        using var desk = new Desk();

        desk.Board.Tell(Summary(Dave, 100));
        desk.Settle();

        Assert.Equal("", Assert.Single(desk.Shown).Body);
    }

    [Fact]
    public void One_achievement_is_in_the_singular_and_a_game_with_no_hours_says_none()
    {
        using var desk = new Desk();

        desk.Board.Tell(Summary(Celeste, 50));
        desk.Settle();

        var notice = Assert.Single(desk.Shown);
        Assert.Equal(("1 conquista em Celeste", ""), (notice.Title, notice.Body));
    }

    [Fact]
    public void A_session_with_no_achievements_has_no_notice()
    {
        using var desk = new Desk();

        desk.Board.Tell(Summary(Dave));
        desk.Settle();

        Assert.Empty(desk.Shown);
    }

    [Fact]
    public void Several_games_of_the_queue_are_one_notice()
    {
        using var desk = new Desk();

        desk.Board.Tell(Summary(Dave, 100, 100, 50));
        desk.Board.Tell(Summary(Celeste, 50));
        desk.Settle();

        var notice = Assert.Single(desk.Shown);
        Assert.Equal(("4 conquistas em 2 jogos", "Já seguiu o que estava em fila.", "+300 XP"), (notice.Title, notice.Body, notice.XpText));
        Assert.Null(notice.Game);
    }

    [Fact]
    public void It_waits_until_no_game_is_open()
    {
        using var desk = new Desk { IsGameOpen = true };
        desk.Board.Tell(Summary(Dave, 100));
        desk.Settle();
        Assert.Empty(desk.Shown);

        desk.IsGameOpen = false;
        desk.Board.Look();
        desk.Settle();

        Assert.Single(desk.Shown);
    }

    [Fact]
    public void It_waits_while_paused_or_busy_because_a_game_can_be_open()
    {
        using var desk = new Desk { MustWait = true };
        desk.Board.Tell(Summary(Dave, 100));
        desk.Settle();
        Assert.Empty(desk.Shown);

        desk.MustWait = false;
        desk.Board.Look();
        desk.Settle();

        Assert.Single(desk.Shown);
    }

    [Fact]
    public void A_game_that_opens_takes_the_notice_away()
    {
        using var desk = new Desk { StaysOpen = true };
        desk.Board.Tell(Summary(Dave, 100));
        desk.Settle();
        Assert.False(Assert.Single(desk.Tokens).IsCancellationRequested);

        desk.IsGameOpen = true;
        desk.Board.Look();

        Assert.True(desk.Tokens[0].IsCancellationRequested);
    }

    [Fact]
    public void The_question_about_a_save_comes_first_and_the_other_waits_for_it_to_go()
    {
        using var desk = new Desk { StaysOpen = true };

        desk.Board.Tell(Summary(Dave, 100));
        desk.Board.Ask(Celeste.Id);
        desk.Settle();

        var question = Assert.Single(desk.Shown);
        Assert.Equal(
            (NoticeKind.Question, "Qual é o save de Celeste?", "Mudaram 2 ficheiros e nada foi enviado. Responde quando quiseres."),
            (question.Kind, question.Title, question.Body));
        desk.Close();
        Assert.Equal(NoticeKind.Earned, desk.Shown[^1].Kind);
        Assert.Equal(2, desk.Shown.Count);
    }

    [Fact]
    public void A_question_answered_meanwhile_is_not_asked()
    {
        using var desk = new Desk();

        desk.Board.Ask(Dave.Id);
        desk.Settle();

        Assert.Empty(desk.Shown);
    }

    [Fact]
    public void Turned_off_nothing_is_shown_and_nothing_is_kept()
    {
        using var desk = new Desk { IsEnabled = false };
        desk.Board.Tell(Summary(Dave, 100));
        desk.Board.Ask(Celeste.Id);
        desk.Settle();

        desk.IsEnabled = true;
        desk.Board.Look();
        desk.Settle();

        Assert.Empty(desk.Shown);
    }

    [Fact]
    public void A_notifier_that_fails_is_only_noted()
    {
        using var desk = new Desk { Fails = true };

        desk.Board.Tell(Summary(Dave, 100));
        desk.Settle();

        Assert.Contains("Notices.Show", desk.Log.Entries.Select(entry => entry.Where));
    }

    [Fact]
    public void A_title_cannot_bring_control_characters()
    {
        var odd = Game("Bad\n\u0007 title", null);
        using var desk = new Desk { Games = [odd] };

        desk.Board.Tell(Summary(odd, 1));
        desk.Settle();

        Assert.Equal("1 conquista em Bad title", Assert.Single(desk.Shown).Title);
    }

    [Theory]
    [InlineData(true, "&lt;a href=x&gt;a &amp; b&lt;/a&gt;")]
    [InlineData(false, "<a href=x>a & b</a>")]
    public void The_body_is_escaped_when_the_service_reads_markup(bool hasMarkup, string expected)
    {
        string[] capabilities = hasMarkup ? ["actions", "body", "body-markup"] : ["body"];

        Assert.Equal(expected, LinuxNotifier.Escape("<a href=x>a & b</a>", capabilities));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unix:path=/nowhere/at/all")]
    public async Task Without_a_notification_service_nothing_fails(string? address)
    {
        var log = new MemoryLog();

        await new LinuxNotifier(address, log).ShowAsync(
            new Notice(NoticeKind.Earned, "Title", "Body", "+1 XP", null, -1), TestContext.Current.CancellationToken);

        if (address is not null)
        {
            Assert.Contains("Notices.Linux", log.Entries.Select(entry => entry.Where));
        }
    }

    private static LocalGame Game(string title, int? minutes) =>
        new(Guid.NewGuid(), title, GameStore.Steam, "/games/" + title, null, minutes, false, LocalGameStatus.InLibrary);

    private static SessionSummary Summary(LocalGame game, params int[] xp) =>
        new(game.Id, 60, [.. xp.Select((value, index) => new UnlockedAchievement(index, value))]);

    private sealed class Desk : INotifier, IDisposable
    {
        private readonly List<TaskCompletionSource> _open = [];

        public Desk() => Board = new NoticeBoard(
            new Texts(Language.Portuguese), Clock, this, () => new NoticeMoment(IsEnabled, IsGameOpen, MustWait, Games), Log,
            action => action());

        public NoticeBoard Board { get; }

        public GameSphere_desktop.Tests.Sync.ManualClock Clock { get; } = new() { SkipsWaits = false };

        public MemoryLog Log { get; } = new();

        public IReadOnlyList<LocalGame> Games { get; init; } = [Dave, Celeste];

        public bool IsEnabled { get; set; } = true;

        public bool IsGameOpen { get; set; }

        public bool MustWait { get; set; }

        /// <summary>A notice only ends with <see cref="Close"/>.</summary>
        public bool StaysOpen { get; init; }

        public bool Fails { get; init; }

        public List<Notice> Shown { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public Task ShowAsync(Notice notice, CancellationToken close)
        {
            Shown.Add(notice);
            Tokens.Add(close);
            if (Fails)
            {
                return Task.FromException(new IOException("No service."));
            }

            if (!StaysOpen)
            {
                return Task.CompletedTask;
            }

            var source = new TaskCompletionSource();
            _open.Add(source);
            return source.Task;
        }

        public void Settle() => Clock.Advance(TimeSpan.FromSeconds(3));

        public void Close()
        {
            var source = _open[0];
            _open.RemoveAt(0);
            source.SetResult();
        }

        public void Dispose() => Board.Dispose();
    }
}
