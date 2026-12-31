using GameSphere_desktop.Localization;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public sealed record RocketNumber(string Title, string From);

public sealed class RocketField(string label) : ObservableObject
{
    private string _text = string.Empty;

    public string Label { get; private set; } = label;

    public string Text
    {
        get => _text;
        set => Set(ref _text, value ?? string.Empty);
    }

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    internal void Show(string label, string? error)
    {
        (Label, Error) = (label, error);
        RaiseAll();
    }
}

public sealed class RocketPlayer(Action picked) : ObservableObject
{
    private bool _isPicked;

    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Stats { get; init; }

    /// <summary>What a screen reader says.</summary>
    public string Description => $"{Name}, {Stats}";

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Set(ref _isPicked, value) && value)
            {
                picked();
            }
        }
    }
}

/// <summary>
/// The connection to Rocket League in the page of the game on this PC, the question of who the person is, and the
/// numbers and typed totals in the page of the game.
/// </summary>
public sealed class RocketLeagueViewModel : ObservableObject
{
    private static readonly TextKey[] Typed =
        [TextKey.RlWins, TextKey.RlGoals, TextKey.RlSaves, TextKey.RlAssists, TextKey.RlShots, TextKey.RlMvps];
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private readonly Action<DialogViewModel> _ask;
    private readonly Func<SiteGame?> _page;
    private readonly Func<int?> _onPc;
    private DialogViewModel? _dialog;
    private (int Game, SiteRocketLeague Numbers)? _filled;
    private bool _isBusy;
    private bool _isStoring;

    /// <param name="page">The game of the page that shows its achievements, when it is Rocket League.</param>
    /// <param name="onPc">The game of the page of this PC.</param>
    internal RocketLeagueViewModel(
        AppSession session, Texts texts, Announcer announcer, Action<DialogViewModel> ask, Func<SiteGame?> page, Func<int?> onPc)
    {
        (_session, _texts, _announcer, _ask, _page, _onPc) = (session, texts, announcer, ask, page, onPc);
        Fields = [.. Typed.Select(key => new RocketField(texts[key]))];
        TurnOnCommand = new Command(AskToTurnOn);
        TurnOffCommand = new AsyncCommand(TurnOffAsync);
        ForgetCommand = new AsyncCommand(async () =>
        {
            await Link.ForgetPlayerAsync();
            if (!Link.CanForget)
            {
                announcer.Say(texts[TextKey.RlForgotten]);
            }
        });
        SaveCommand = new AsyncCommand(SaveAsync, () => !_isBusy);
        MeCommand = new AsyncCommand(AnswerAsync, () => Players.Any(player => player.IsPicked) && !_isStoring);
        NotHereCommand = new AsyncCommand(() => Link.ChooseAsync(null));
        session.RocketLeagueChanged += Refresh;
        texts.PropertyChanged += (_, _) => Refresh();
    }

    private RocketLeagueLink Link => _session.RocketLeague;

    public Command TurnOnCommand { get; }

    public AsyncCommand TurnOffCommand { get; }

    public AsyncCommand ForgetCommand { get; }

    public AsyncCommand SaveCommand { get; }

    public AsyncCommand MeCommand { get; }

    public AsyncCommand NotHereCommand { get; }

    private SiteGame? Listed => _session.Library.Library?.Games
        .FirstOrDefault(game => game.Id == _onPc() && game.CatalogId == AppSession.RocketLeagueCatalogId);

    public bool ShowsBlock => Listed is not null;

    private bool IsUnsent => _session.Background.Pending.Any(item => item.Matches > 0 && !item.IsHeld)
        && _session.Background.Failure is not null;

    public string Status => _texts[Link.State switch
    {
        RocketLeagueState.Broken => TextKey.RlBroken,
        RocketLeagueState.Off => TextKey.RlOff,
        _ => Link.IsForNextTime ? TextKey.RlNextTime
            : IsUnsent ? TextKey.RlUnsent : Link.IsRunning && Link.HasLine ? TextKey.RlCounting : TextKey.RlWaiting,
    }];

    public bool IsCounting => Link.State == RocketLeagueState.On && !IsUnsent && Link.IsRunning && Link.HasLine && !Link.IsForNextTime;

    public bool IsWarning => Link.State == RocketLeagueState.Broken || (Link.State == RocketLeagueState.On && IsUnsent && !Link.IsForNextTime);

    public bool CanTurnOn => Link.State == RocketLeagueState.Off;

    public bool CanTurnOff => Link.State != RocketLeagueState.Off || Link.HasChanges;

    public bool CanForget => Link.CanForget;

    /// <summary>Only known once the page of the game was read.</summary>
    private SiteRocketLeague? Read => _session.Library.Game is { } read && read.Game.Id == _onPc() ? read.Game.RocketLeague : null;

    public bool HasLastMatch => Link.State != RocketLeagueState.Off && Read?.LastMatch is not null;

    public string LastMatch => Read?.LastMatch is { } match
        ? _texts.With(
            TextKey.RlLastLine, _texts.Moment(Local(match.EndedAt), _session.Clock.GetLocalNow()),
            _texts[match.Left ? TextKey.RlLeft : match.Overtime
                ? match.Won ? TextKey.RlOvertimeWin : TextKey.RlOvertimeLoss
                : match.Won ? TextKey.RlWin : TextKey.RlLoss],
            match.Goals, match.Saves, match.Assists)
        : string.Empty;

    public string Counted => Read is { Since: { } since } read
        ? _texts.With(TextKey.RlCounted, read.Matches, _texts.Date(Local(since)))
        : string.Empty;

    public bool ShowsNumbers => _page() is not null;

    public IReadOnlyList<RocketNumber> Numbers { get; private set; } = [];

    public IReadOnlyList<string> Only { get; private set; } = [];

    public bool HasOnly => _page()?.RocketLeague?.Matches > 0;

    public IReadOnlyList<RocketField> Fields { get; }

    public bool IsIdle => !_isBusy && !_isStoring;

    public string SaveText => _texts[_isBusy ? TextKey.RlSaving : TextKey.RlSave];

    public bool SaveFailed { get; private set; }

    public bool IsAsking => Players.Count > 0;

    public IReadOnlyList<RocketPlayer> Players { get; private set; } = [];

    public string WhoTitle => _texts[TextKey.RlWhoTitle];

    public bool WhoFailed { get; private set; }

    public string MeText => _texts[_isStoring ? TextKey.RlWhoStoring : WhoFailed ? TextKey.TryAgain : TextKey.RlWhoMe];

    public string WhoStatus => _texts[WhoFailed ? TextKey.RlWhoError
        : Players.Any(player => player.IsPicked) ? TextKey.RlWhoWill : TextKey.RlWhoChoose];

    public void Refresh()
    {
        var candidates = Link.Candidates;
        if (!candidates.Select(player => player.Id).SequenceEqual(Players.Select(player => player.Id)))
        {
            WhoFailed = false;
            Players =
            [
                .. candidates.Select(player => new RocketPlayer(() => RaiseWho())
                {
                    Id = player.Id, Name = player.Name, Stats = _texts.With(TextKey.RlWhoStats, player.Goals, player.Saves),
                }),
            ];
            Raise(nameof(Players));
            Raise(nameof(IsAsking));
        }

        ShowNumbers();
        _dialog?.RefreshTexts();
        RaiseAll();
        MeCommand.Refresh();
    }

    private void ShowNumbers()
    {
        if (_page() is not { RocketLeague: { } numbers } game)
        {
            // What was written stays for when the page comes back.
            (Numbers, Only) = ([], []);
            return;
        }

        var totals = numbers.Totals;
        SiteRocketTotal[] typed = [totals.Wins, totals.Goals, totals.Saves, totals.Assists, totals.Shots, totals.Mvps];
        Numbers =
        [
            .. typed.Zip(Typed, (total, key) => new RocketNumber(
                $"{_texts[key]}: {total.Total.ToString("N0", _texts.Culture)}",
                total.Written is { } written
                    ? _texts.With(TextKey.RlTyped, written.ToString("N0", _texts.Culture), total.Total - written)
                    : _texts[total.Total > 0 ? TextKey.RlFromMatches : TextKey.RlNoMatches])),
        ];
        Only =
        [
            $"{_texts[TextKey.RlHatTricks]}: {totals.HatTricks.Total}",
            $"{_texts[TextKey.RlOvertimeWins]}: {totals.OvertimeWins.Total}",
            $"{_texts[TextKey.RlEpicSaves]}: {totals.EpicSaves.Total}",
            $"{_texts[TextKey.RlDemos]}: {totals.Demos.Total}",
        ];
        // What the person is writing stays, until the site has other numbers.
        var isNew = _filled is not { } filled || filled.Game != game.Id
            || !Values(filled.Numbers).SequenceEqual(Values(numbers));
        for (var index = 0; index < Fields.Count; index++)
        {
            if (isNew)
            {
                Fields[index].Text = typed[index].Written?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            }

            Fields[index].Show(_texts[Typed[index]], Fields[index].Error is null ? null : _texts[TextKey.RlInvalid]);
        }

        _filled = (game.Id, numbers);

        static IEnumerable<int?> Values(SiteRocketLeague numbers) =>
        [
            numbers.Totals.Wins.Written, numbers.Totals.Goals.Written, numbers.Totals.Saves.Written,
            numbers.Totals.Assists.Written, numbers.Totals.Shots.Written, numbers.Totals.Mvps.Written,
        ];
    }

    private async Task SaveAsync()
    {
        if (_page() is not { } game)
        {
            return;
        }

        var values = new int?[Fields.Count];
        var isValid = true;
        for (var index = 0; index < Fields.Count; index++)
        {
            var text = Fields[index].Text.Trim();
            var isNumber = int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
                && value <= 1_000_000;
            values[index] = isNumber ? value : null;
            isValid &= isNumber || text.Length == 0;
            Fields[index].Show(Fields[index].Label, isNumber || text.Length == 0 ? null : _texts[TextKey.RlInvalid]);
        }

        if (!isValid)
        {
            _announcer.Say(_texts[TextKey.RlInvalid]);
            return;
        }

        (_isBusy, SaveFailed) = (true, false);
        RaiseAll();
        var totals = new CareerTotals(values[0], values[1], values[5], values[2], values[4], values[3]);
        var outcome = await _session.Changes.RunAsync(game.Id, (edit, token) => edit.WriteCareerAsync(game.Id, totals, token));
        _isBusy = false;
        SaveFailed = outcome?.Answer is null;
        if (!SaveFailed)
        {
            _announcer.Say(_texts[TextKey.RlSaved]);
            _session.Library.Invalidate();
        }

        RaiseAll();
    }

    private void AskToTurnOn()
    {
        _dialog = new DialogViewModel(
            () => _texts[TextKey.RlAskTitle], () => string.Empty, () => _texts[TextKey.RlTurnOn], () => _texts[TextKey.Cancel],
            () => Task.CompletedTask)
        {
            LeadText = () => Link.IsRunning ? _texts[TextKey.RlCloseFirst] : null!,
            FactTexts = [() => _texts[TextKey.RlFactFile], () => _texts[TextKey.RlFactOnline], () => _texts[TextKey.RlFactPrivacy]],
            IsBlocked = () => Link.IsRunning,
            BusyText = () => _texts[TextKey.RlTurningOn],
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                RocketLeagueAnswer answer;
                try
                {
                    answer = await Link.EnableAsync();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The last save failed, after the files changed: they go back.
                    await Link.DisableAsync();
                    answer = RocketLeagueAnswer.Failed;
                }

                return answer switch
                {
                    RocketLeagueAnswer.Done => null,
                    RocketLeagueAnswer.GameRunning => () => _texts[TextKey.RlCloseFirst],
                    RocketLeagueAnswer.NotFound => () => _texts[TextKey.RlNotFound],
                    _ => () => _texts[TextKey.RlFailed],
                };
            },
            Then = () =>
            {
                _dialog = null;
                _announcer.Say(_texts[TextKey.RlOnSaid]);
                return Task.CompletedTask;
            },
        };
        _ask(_dialog);
        // Also while paused, when nothing else looks.
        _ = Link.CheckRunningAsync();
    }

    private async Task TurnOffAsync()
    {
        var answer = await Link.DisableAsync();
        _announcer.Say(_texts[answer == RocketLeagueAnswer.Done ? TextKey.RlOffSaid : TextKey.RlOffFailed]);
    }

    private async Task AnswerAsync()
    {
        if (Players.FirstOrDefault(player => player.IsPicked) is not { } picked)
        {
            return;
        }

        (_isStoring, WhoFailed) = (true, false);
        RaiseWho();
        try
        {
            await Link.ChooseAsync(picked.Id);
            _announcer.Say(_texts[TextKey.RlWhoSaid]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WhoFailed = true;
        }

        _isStoring = false;
        Refresh();
    }

    private void RaiseWho()
    {
        RaiseAll();
        MeCommand.Refresh();
    }

    private DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone);
}
