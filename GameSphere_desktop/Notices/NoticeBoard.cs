using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Notices;

/// <param name="IsEnabled">The person wants notices.</param>
/// <param name="MustWait">The app is paused or still working, so it cannot tell that no game is open.</param>
public sealed record NoticeMoment(bool IsEnabled, bool IsGameOpen, bool MustWait, IReadOnlyList<LocalGame> Games);

/// <summary>Decides when a notice is shown and what it says. Only used from the thread of the window.</summary>
public sealed class NoticeBoard(
    Texts texts, TimeProvider clock, INotifier notifier, Func<NoticeMoment> moment, IErrorLog log, Action<Action> onUi) : IDisposable
{
    // So that what the queue sends together becomes one, and the first look at the programs comes before.
    private static readonly TimeSpan Gather = TimeSpan.FromSeconds(2);

    private readonly List<SessionSummary> _earned = [];
    private readonly List<Guid> _asked = [];
    private ITimer? _timer;
    private CancellationTokenSource? _showing;

    /// <summary>A board that follows what the app does.</summary>
    public static NoticeBoard Follow(
        AppSession session, Texts texts, TimeProvider clock, INotifier notifier, IErrorLog log, Action<Action> onUi)
    {
        var background = session.Background;
        var board = new NoticeBoard(
            texts, clock, notifier,
            () => new NoticeMoment(
                !session.Settings.NoticesOff, background.Playing.Count > 0, background.IsPaused || background.IsBusy, session.Games),
            log, onUi);
        background.SessionSent += board.Tell;
        background.QuestionAsked += board.Ask;
        background.PlayerAsked += board.Ask;
        background.Changed += board.Look;
        session.Changed += () =>
        {
            if (!session.IsLinked || session.Settings.NoticesOff)
            {
                board.Clear();
            }
        };
        return board;
    }

    public void Tell(SessionSummary summary)
    {
        if (summary.Achievements.Count > 0 && moment().IsEnabled)
        {
            _earned.Add(summary);
            Wait();
        }
    }

    public void Ask(Guid game)
    {
        if (moment().IsEnabled)
        {
            _asked.Add(game);
            Wait();
        }
    }

    /// <summary>Something changed: a game that opens takes the notice away, and what waited may go now.</summary>
    public void Look()
    {
        if (moment().IsGameOpen)
        {
            _showing?.Cancel();
        }

        if (_timer is null && (_earned.Count > 0 || _asked.Count > 0))
        {
            Wait();
        }
    }

    /// <summary>Takes away what is shown and forgets what waits.</summary>
    public void Clear()
    {
        _earned.Clear();
        _asked.Clear();
        _showing?.Cancel();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
        Clear();
    }

    private void Wait()
    {
        _timer?.Dispose();
        _timer = clock.CreateTimer(_ => onUi(Show), null, Gather, Timeout.InfiniteTimeSpan);
    }

    private async void Show()
    {
        _timer?.Dispose();
        _timer = null;
        // One at a time.
        while (_showing is null)
        {
            var now = moment();
            if (!now.IsEnabled)
            {
                Clear();
                return;
            }

            if (now.IsGameOpen || now.MustWait || Next(now.Games) is not { } notice)
            {
                return;
            }

            using var showing = new CancellationTokenSource();
            _showing = showing;
            try
            {
                await notifier.ShowAsync(notice, showing.Token);
            }
            catch (OperationCanceledException) when (showing.IsCancellationRequested)
            {
                // A game opened.
            }
            catch (Exception exception)
            {
                log.Write("Notices.Show", exception);
            }
            finally
            {
                _showing = null;
            }
        }
    }

    /// <summary>The question about a save goes before what was won.</summary>
    private Notice? Next(IReadOnlyList<LocalGame> games)
    {
        while (_asked.Count > 0)
        {
            var id = _asked[0];
            _asked.RemoveAt(0);
            if (games.FirstOrDefault(game => game.Id == id) is { SaveQuestion: { } files } game)
            {
                var title = Clean(game.Title);
                return new Notice(
                    NoticeKind.Question, texts.With(TextKey.QuestionTitle, title),
                    texts.Count(files.Count, TextKey.AskNoticeOne, TextKey.AskNoticeMany), null, id, GameViewModel.NumberOf(game.Title));
            }

            if (games.FirstOrDefault(game => game.Id == id) is { PlayerQuestions: [var world, ..] } minecraft)
            {
                return new Notice(
                    NoticeKind.Question, texts.With(TextKey.PlayerTitle, Clean(world.Name)), texts[TextKey.PlayerNotice], null, id,
                    GameViewModel.NumberOf(minecraft.Title));
            }
        }

        var earned = _earned.Where(summary => games.Any(game => game.Id == summary.Game)).ToList();
        _earned.Clear();
        if (earned.Count == 0)
        {
            return null;
        }

        var won = earned.SelectMany(summary => summary.Achievements).ToList();
        var achievements = won.Count;
        var xp = texts.With(TextKey.XpGained, earned.Sum(summary => summary.Xp));
        var ids = earned.Select(summary => summary.Game).Distinct().ToList();
        if (ids.Count > 1)
        {
            var count = texts.Count(achievements, TextKey.AchievementsOne, TextKey.AchievementsMany);
            return Named(
                new Notice(
                    NoticeKind.Earned, texts.With(TextKey.EarnedInGames, count, ids.Count), texts[TextKey.QueueSent], xp, null, -1),
                won);
        }

        var single = games.First(game => game.Id == ids[0]);
        var played = earned.LastOrDefault(summary => summary.GameMinutes is not null)?.GameMinutes;
        return Named(
            new Notice(
                NoticeKind.Earned,
                texts.With(achievements == 1 ? TextKey.EarnedInOne : TextKey.EarnedInMany, achievements, Clean(single.Title)),
                played is { } minutes ? texts.With(TextKey.HoursInGame, texts.Hours(minutes)) : string.Empty,
                xp, single.Id, GameViewModel.NumberOf(single.Title)),
            won);
    }

    /// <summary>
    /// Names the hardest of what was won, and says the rest around it. A server of before does not say which they are,
    /// and then the notice only counts them.
    /// </summary>
    private Notice Named(Notice counted, List<UnlockedAchievement> won)
    {
        var top = won.Where(found => found is { Metric.Length: > 0, Difficulty: not null })
            .OrderByDescending(found => found.Difficulty).ThenByDescending(found => found.Position).ThenByDescending(found => found.Target)
            .FirstOrDefault();
        if (top is not { Metric: { } metric, Difficulty: { } difficulty })
        {
            return counted;
        }

        var portuguese = texts.Language == Language.Portuguese;
        string? Said(SiteText? text) => (portuguese ? text?.Pt : text?.En) is { } said && Clean(said) is { Length: > 0 } shown
            ? shown
            : null;

        var (name, task) = AchievementLooks.Of(texts, metric, top.Target, top.Position, top.Positions);
        if (top.Steam is { } steam && Said(steam.Name) is { } official)
        {
            (name, task) = (official, Said(steam.Description) ?? string.Empty);
        }

        return counted with
        {
            Title = name,
            Body = task,
            More = won.Count > 1 ? texts.With(TextKey.AchNoticeMore, won.Count - 1) : null,
            Context = counted.Body.Length > 0 ? $"{counted.Title}. {counted.Body}" : counted.Title,
            Icon = new NoticeIcon(AchievementLooks.SymbolOf(metric), difficulty, top.Steam?.IconUrl),
        };
    }

    private static string Clean(string title) => string.Concat(title.Where(letter => !char.IsControl(letter))).Trim();
}
