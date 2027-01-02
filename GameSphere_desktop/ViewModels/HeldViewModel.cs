using System.Collections.ObjectModel;
using System.ComponentModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.ViewModels;

/// <summary>What of one game waits from an earlier link, and what happened to it.</summary>
public sealed class HeldRow : ObservableObject
{
    public required PendingGame Item { get; init; }

    public required string Title { get; init; }

    public required int ColourNumber { get; init; }

    /// <summary>The sessions and saves that wait, to know what became of each one.</summary>
    public required IReadOnlyList<QueuedItem> Queued { get; init; }

    public string Detail { get; private set; } = string.Empty;

    public string End { get; private set; } = string.Empty;

    public void Show(string detail, string end)
    {
        (Detail, End) = (detail, end);
        RaiseAll();
    }
}

public enum HeldStep
{
    Asking,
    Sending,
    /// <summary>The site refused a save.</summary>
    Partial,
    /// <summary>It goes later. The title and the body say why.</summary>
    Offline,
    /// <summary>Some games are still to be added to the library.</summary>
    Waiting,
    Sent,
    Deleted,
}

/// <summary>Asks whether what an earlier link left is for the account of now.</summary>
public sealed class HeldViewModel : ObservableObject
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(300);
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    // What stopped the last sending.
    private ApiFailure? _failure;

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="done">Leaves the screen.</param>
    /// <param name="confirm">Shows the games to confirm.</param>
    public HeldViewModel(
        AppSession session, Texts texts, Announcer announcer, Action<DialogViewModel> ask, Action done, Action confirm)
    {
        (_session, _texts, _announcer) = (session, texts, announcer);
        foreach (var item in session.Background.Pending.Where(item => item.IsHeld))
        {
            var title = item.Title ?? session.Games.FirstOrDefault(game => game.Id == item.Game)?.Title ?? string.Empty;
            Rows.Add(new HeldRow
            {
                Item = item,
                Title = title,
                ColourNumber = GameViewModel.NumberOf(title),
                Queued = [.. session.Background.Items.Where(found => found.IsHeld && found.Game == item.Game && found.SiteGame == item.SiteGame)],
            });
        }

        BackCommand = new Command(done);
        SendCommand = new AsyncCommand(SendAsync);
        RetryCommand = new AsyncCommand(RetryAsync);
        ImportCommand = new AsyncCommand(async () =>
        {
            var asks = NeedsConfirmation;
            done();
            if (asks)
            {
                confirm();
            }
            else
            {
                await session.SearchAsync();
            }
        });
        OpenSiteCommand = new AsyncCommand(async () =>
        {
            if (!await session.OpenSiteAsync())
            {
                announcer.Say(texts.With(TextKey.BrowserFailed, $"{session.Settings.Address}/library"));
            }
        });
        DeleteCommand = new Command(() => ask(new DialogViewModel(
            () => texts[TextKey.DeleteHeldTitle], () => texts[TextKey.DeleteHeldBody], () => texts[TextKey.Delete],
            () => texts[TextKey.Cancel], Delete) { IsDangerous = true, IsDelete = true }));
        texts.PropertyChanged += Translate;
        Update();
    }

    public ObservableCollection<HeldRow> Rows { get; } = [];

    public HeldStep Step { get; private set; }

    public Command BackCommand { get; }

    public AsyncCommand SendCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand OpenSiteCommand { get; }

    public Command DeleteCommand { get; }

    /// <summary>Adds the games that are not in the library yet, in the way the app already has.</summary>
    public AsyncCommand ImportCommand { get; }

    public string ImportText => _texts[NeedsConfirmation ? TextKey.Confirm : TextKey.FindGames];

    private bool NeedsConfirmation => Rows.Any(row => IsQueued(row) && Find(row)?.Status == LocalGameStatus.ToConfirm);

    public bool IsAsking => Step == HeldStep.Asking;

    public bool IsSending => Step == HeldStep.Sending;

    public bool IsPartial => Step == HeldStep.Partial;

    public bool IsOffline => Step == HeldStep.Offline;

    public bool IsWaiting => Step == HeldStep.Waiting;

    public bool HasRefused => RefusedText.Length > 0;

    public bool IsSettled => Step is HeldStep.Sent or HeldStep.Deleted;

    public bool ShowsRows => !IsSettled;

    public bool ShowsFoot => !IsSending;

    public string Title => _texts[Step switch
    {
        HeldStep.Sending => TextKey.HeldSendingTitle,
        HeldStep.Partial => PartialTitle,
        HeldStep.Offline => _failure == ApiFailure.Offline ? TextKey.HeldOfflineTitle : TextKey.HeldLaterTitle,
        HeldStep.Waiting => TextKey.HeldWaitingTitle,
        HeldStep.Sent or HeldStep.Deleted => TextKey.HeldDoneTitle,
        _ => TextKey.HeldTitle,
    }];

    public string Body => Step switch
    {
        HeldStep.Asking => _texts[TextKey.HeldBody],
        HeldStep.Sending => _texts.With(TextKey.HeldProgress, Math.Min(Rows.Count(IsGone) + 1, Rows.Count), Rows.Count),
        HeldStep.Offline => _texts[_failure switch
        {
            ApiFailure.Offline => TextKey.HeldOfflineBody,
            ApiFailure.Limited => TextKey.HeldLimitedBody,
            ApiFailure.Server => TextKey.HeldServerBody,
            _ => TextKey.HeldLaterBody,
        }],
        HeldStep.Waiting => _texts[TextKey.HeldWaitingBody],
        HeldStep.Sent => _texts[TextKey.HeldSent],
        HeldStep.Deleted => _texts[TextKey.HeldDeleted],
        _ => string.Empty,
    };

    public bool HasBody => Body.Length > 0;

    // It only says "almost everything" when most of it arrived.
    private TextKey PartialTitle
    {
        get
        {
            var items = Rows.SelectMany(row => row.Queued).ToList();
            var arrived = items.Count(item => _session.Background.HasArrived(item.Id));
            return arrived == 0 ? TextKey.NothingSentTitle
                : arrived * 2 > items.Count ? TextKey.HeldPartialTitle
                : TextKey.HeldSomeTitle;
        }
    }

    public string RefusedText { get; private set; } = string.Empty;

    public bool IsStorageFull { get; private set; }

    public void Forget() => _texts.PropertyChanged -= Translate;

    private void Translate(object? sender, PropertyChangedEventArgs change) => Update();

    private LocalGame? Find(HeldRow row) => _session.Games.FirstOrDefault(game => game.Id == row.Item.Game);

    private bool IsQueued(HeldRow row)
    {
        var queued = _session.Background.Items;
        return row.Queued.Any(item => queued.Any(found => found.Id == item.Id));
    }

    private bool IsGone(HeldRow row) => !IsQueued(row);

    private bool HasArrived(HeldRow row) => row.Queued.All(item => _session.Background.HasArrived(item.Id));

    /// <summary>Why something of the row left the queue without arriving, when the site refused it.</summary>
    private string? Refusal(HeldRow row)
    {
        if (Find(row) is not { } game)
        {
            return null;
        }

        var queued = _session.Background.Items.Select(found => found.Id).ToHashSet();
        var lost = row.Queued.Where(item => !queued.Contains(item.Id) && !_session.Background.HasArrived(item.Id)).ToList();
        return lost.Count == 0 ? null
            : game.SessionRefusal == GameDetailViewModel.GameNotFound || game.SaveRefusal == GameDetailViewModel.GameNotFound
                ? GameDetailViewModel.GameNotFound
            : lost.Any(item => item.IsSave) && game.SaveRefusal is { } save ? save
            : lost.Any(item => !item.IsSave) ? game.SessionRefusal
            : null;
    }

    private string End(HeldRow row, HeldRow? sending)
    {
        if (Step is HeldStep.Asking or HeldStep.Offline or HeldStep.Sent or HeldStep.Deleted)
        {
            return string.Empty;
        }

        if (IsQueued(row))
        {
            return Step == HeldStep.Sending ? _texts[row == sending ? TextKey.Sending : TextKey.PlaceNext]
                : Step == HeldStep.Waiting ? _texts[TextKey.StateQueued]
                : string.Empty;
        }

        return HasArrived(row) ? _texts[TextKey.Sent]
            : Refusal(row) switch
            {
                GameDetailViewModel.SessionInvalid => _texts[TextKey.StateHoursRefused],
                GameDetailViewModel.GameNotFound or null => _texts[TextKey.NothingSentTitle],
                _ => _texts[TextKey.StateRefused],
            };
    }

    private void Update()
    {
        var sending = Step == HeldStep.Sending ? Rows.FirstOrDefault(IsQueued) : null;
        foreach (var row in Rows)
        {
            row.Show(Detail(row.Item), End(row, sending));
        }

        RefusedText = string.Empty;
        IsStorageFull = false;
        if (Step is HeldStep.Partial or HeldStep.Waiting && Rows.FirstOrDefault(row => Refusal(row) is not null) is { } refused)
        {
            var code = Refusal(refused);
            IsStorageFull = code == "storage_full";
            RefusedText = IsStorageFull ? _texts.With(TextKey.HeldRefusedFull, refused.Title)
                : code == GameDetailViewModel.SessionInvalid
                    ? $"{refused.Title}. {_texts[TextKey.HoursRefusedTitle]}. {_texts[TextKey.WhyHoursRefused]}"
                : code == GameDetailViewModel.GameNotFound ? $"{refused.Title}. {_texts[TextKey.WhyGameRemoved]}"
                : $"{_texts.With(TextKey.HeldRefused, refused.Title)} {_texts[GameDetailViewModel.Why(code)]}";
        }

        RaiseAll();
    }

    private string Detail(PendingGame item)
    {
        var since = _texts.Date(TimeZoneInfo.ConvertTime(item.Since, _session.Clock.LocalTimeZone));
        if (item.Changes > 0)
        {
            return $"{since}, {_texts.Count(item.Changes, TextKey.ChangesOne, TextKey.ChangesMany)}";
        }

        var saves = _texts.Count(item.Saves, TextKey.SavesOne, TextKey.SavesMany);
        var what = item.Saves == 0 ? _texts.Duration(item.Minutes)
            : item.Minutes == 0 ? saves
            : _texts.With(TextKey.TimeAndSaves, _texts.Duration(item.Minutes), saves);
        if (item.Matches > 0)
        {
            var matches = _texts.Count(item.Matches, TextKey.MatchesOne, TextKey.MatchesMany);
            what = item.Saves == 0 && item.Minutes == 0 ? matches : _texts.With(TextKey.TimeAndSaves, what, matches);
        }

        return $"{since}, {what}";
    }

    private Task SendAsync() => FollowAsync(_session.Background.SendHeldAsync);

    private Task RetryAsync() => FollowAsync(_session.Background.SendAsync);

    private async Task FollowAsync(Func<Task<ApiFailure?>> send)
    {
        Step = HeldStep.Sending;
        Update();
        var sending = send();
        while (!sending.IsCompleted)
        {
            await Task.WhenAny(sending, Task.Delay(LookEvery, _session.Clock));
            Update();
        }

        _failure = await sending;
        Step = StepAfter(_failure);
        Update();
    }

    // It only says that it went when all of it arrived.
    private HeldStep StepAfter(ApiFailure? failure)
    {
        var items = _session.Background.Items;
        // A refused key holds everything again, for the next link.
        if (failure == ApiFailure.Unauthorized
            || Rows.Any(row => row.Queued.Any(item => items.Any(found => found.Id == item.Id && found.IsHeld))))
        {
            return HeldStep.Asking;
        }

        if (failure is ApiFailure.Offline or ApiFailure.Limited or ApiFailure.Server)
        {
            return HeldStep.Offline;
        }

        var queued = Rows.Where(IsQueued).ToList();
        return queued.Any(row => Find(row) is { GameId: null }) ? HeldStep.Waiting
            : queued.Count > 0 ? HeldStep.Offline
            : Rows.All(HasArrived) ? HeldStep.Sent
            : HeldStep.Partial;
    }

    private Task Delete()
    {
        _session.Background.DeleteHeld();
        Step = HeldStep.Deleted;
        Update();
        _announcer.Say(_texts[TextKey.HeldDeleted]);
        return Task.CompletedTask;
    }
}
