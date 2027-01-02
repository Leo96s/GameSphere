using System.Collections.ObjectModel;
using System.Globalization;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A colour of the card of a game.</summary>
public sealed record ColourOption(FilterOption Choice, int Number);

/// <summary>A source of the hours of a game, which the person can make the one that counts.</summary>
public sealed class HourChoice(SitePlayTimeSource source, Action<SitePlayTimeSource> choose) : ObservableObject
{
    private bool _isChosen;

    public SitePlayTimeSource Source { get; } = source;

    public string Name { get; private set; } = string.Empty;

    public string Hours { get; private set; } = string.Empty;

    public string Date { get; private set; } = string.Empty;

    public bool Counts { get; private set; }

    public string Spoken => $"{Name}, {Hours}";

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value && !Counts)
            {
                choose(Source);
            }
        }
    }

    internal void Show(HoursRow row, SitePlayTimeSource? chosen)
    {
        (Name, Hours, Date, Counts) = (row.Name, row.Hours, row.Date, row.Counts);
        _isChosen = chosen is { } pending ? pending == Source : row.Counts;
        RaiseAll();
    }
}

/// <summary>
/// What the person changes on the page of a game. What is being typed is kept here, apart from what is read of the site,
/// so that reading again never writes over it.
/// </summary>
public sealed partial class GameEditViewModel : ObservableObject
{
    private const int MaxReview = 4000;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Action<DialogViewModel> _ask;
    private readonly Action _leave;
    private SiteGame? _game;
    private bool _isOffline;
    private bool _isStatusHidden;
    private int? _score;
    private string _review = string.Empty;
    private bool _isReviewTyped;
    private Func<string>? _reviewError;
    private string _hours = string.Empty;
    private string _minutes = string.Empty;
    private bool _isTimeTyped;
    private Func<string>? _hoursError;
    private Func<string>? _pictureError;

    /// <param name="ask">Shows a question over the window.</param>
    /// <param name="leave">Closes the page of the game, which was removed.</param>
    /// <param name="chooseSteamGame">Shows the Steam games, to choose the one of this game.</param>
    internal GameEditViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, Action<DialogViewModel> ask, Action leave,
        Action<int> chooseSteamGame)
    {
        (_session, _texts, _desktop, _announcer, _ask, _leave) = (session, texts, desktop, announcer, ask, leave);
        Statuses = [.. Enum.GetValues<SiteGameStatus>().Select(status => new FilterOption(status.ToString(), () => SiteTexts.Of(texts, status)))];
        Colours =
        [
            .. Enum.GetValues<SiteCardColor>().Select(colour => new ColourOption(
                new FilterOption(colour.ToString(), () => texts[ColourName(colour)], _ => ChooseColour(colour)), SiteTexts.Colour(colour))),
        ];
        Scores =
        [
            .. Enumerable.Range(0, 11).Select(score => new FilterOption(
                score.ToString(CultureInfo.InvariantCulture), () => score.ToString(CultureInfo.InvariantCulture), _ => Score(score))),
        ];
        DeleteReviewCommand = new Command(AskToDeleteReview);
        RemoveCommand = new Command(AskToRemove);
        ChooseSteamGameCommand = new Command(() =>
        {
            if (CanReachSite)
            {
                chooseSteamGame(GameId);
            }
        });
        session.Changes.Changed += RaiseAll;
        session.Changed += () =>
        {
            if (!session.IsLinked)
            {
                Forget();
            }
        };
    }

    public int GameId { get; private set; }

    /// <summary>The status, the colour, the review and the hours are kept in this PC when there is no connection.</summary>
    public bool CanChange => _game is not null;

    /// <summary>Everything else is only done in the site, so nothing of it is changed without a connection.</summary>
    public bool CanReachSite => !_isOffline && _game is not null;

    public IReadOnlyList<FilterOption> Statuses { get; }

    public FilterOption? Status
    {
        get => _game is { } game && !_isStatusHidden ? Statuses[(int)(Current.Status ?? game.Status)] : null;
        set
        {
            // A list forgets what was selected while it is drawn again.
            if (value is null || _game is not { } game || value == Status)
            {
                return;
            }

            var status = Enum.Parse<SiteGameStatus>(value.Value);
            var work = Current;
            if (work.Status is not null)
            {
                // Sent when the one before ends, and kept already.
                work.Status = status;
                _session.KeepChange(PendingChange.Status(GameId, game.Title, status, Now));
            }
            else if (status != game.Status)
            {
                if (IsRefused(GameId))
                {
                    _ = ShowStatusAgainAsync();
                    return;
                }

                work.Status = status;
                _ = SendLatestAsync(
                    PendingChange.Status(GameId, game.Title, status, Now), static found => found.Status = null, TextKey.StatusSaved);
            }
        }
    }

    // A list that was refused goes back to what is saved. After the choice, because while it chooses it does not listen.
    private async Task ShowStatusAgainAsync()
    {
        await Task.Yield();
        // The same value again would not be looked at: nothing first.
        _isStatusHidden = true;
        Raise(nameof(Status));
        _isStatusHidden = false;
        Raise(nameof(Status));
    }

    public IReadOnlyList<ColourOption> Colours { get; }

    public IReadOnlyList<FilterOption> Scores { get; }

    public string Review
    {
        get => _review;
        set
        {
            if (Set(ref _review, value ?? string.Empty))
            {
                _isReviewTyped = true;
            }
        }
    }

    public int ReviewLimit => MaxReview;

    public bool HasReview => _game?.Review is not null;

    public string? ReviewError => _reviewError?.Invoke();

    public bool HasReviewError => _reviewError is not null;

    public AsyncCommand SaveReviewCommand => Current.SaveReview;

    public Command DeleteReviewCommand { get; }

    public string SaveReviewText => _texts[Current.IsSavingReview ? TextKey.SavingNow
        : _reviewError is not null ? TextKey.TryAgain
        : TextKey.SaveReview];

    public ObservableCollection<HourChoice> Sources { get; } = [];

    public bool HasSources => Sources.Count > 0;

    public string Hours
    {
        get => _hours;
        set => Type(ref _hours, value);
    }

    public string Minutes
    {
        get => _minutes;
        set => Type(ref _minutes, value);
    }

    public string? HoursError => _hoursError?.Invoke();

    public bool HasHoursError => _hoursError is not null;

    public AsyncCommand SaveHoursCommand => Current.SaveHours;

    public string SaveHoursText => _texts[Current.IsSavingHours ? TextKey.SavingNow : TextKey.SaveHours];

    public AsyncCommand ChooseHoursFileCommand => Current.HoursFile;

    /// <summary>Only for a game with no cover, or with one of the person.</summary>
    public bool ShowsPicture => _game is { } game && (game.CoverUrl is null || game.HasOwnCover);

    public bool HasNoCover => _game is { CoverUrl: null };

    public AsyncCommand ChoosePictureCommand => Current.Picture;

    public string? PictureError => _pictureError?.Invoke();

    public bool HasPictureError => _pictureError is not null;

    public Command RemoveCommand { get; }

    public Command ChooseSteamGameCommand { get; }

    public string SteamHoursHint => _texts[_game?.PlayTime.Sources.Any(source => source.Source == SitePlayTimeSource.Steam) == true
        ? TextKey.SteamHoursFound
        : TextKey.SteamHoursNotFound];

    /// <summary>Something that the page shows may have changed.</summary>
    internal void Show(
        int gameId, SiteGame? game, GameSnapshot? snapshot, bool isOffline, bool isSavesTab, IReadOnlyList<HoursRow> hours)
    {
        if (gameId != GameId)
        {
            Reset(gameId);
        }

        (_game, _isOffline) = (game, isOffline);
        if (game is not null)
        {
            if (!_isReviewTyped)
            {
                (_review, _score) = (game.Review?.Text ?? string.Empty, game.Review?.Score);
            }

            if (!_isTimeTyped)
            {
                (_hours, _minutes) = Written(game);
            }
        }

        ShowSources(hours);
        foreach (var option in Statuses.Concat(Scores).Concat(Colours.Select(colour => colour.Choice)))
        {
            option.Refresh();
        }

        MarkChoices();
        ShowSaves(snapshot, isSavesTab);
        RaiseAll();
    }

    /// <summary>A review or hours written and not saved, on the page or kept as a draft of another game.</summary>
    internal bool HasUnsavedText
    {
        get
        {
            if (_game is not null && ((_isReviewTyped && IsNewReview(_game, _review, _score))
                || (_isTimeTyped && IsNewTime(_game, _hours, _minutes))))
            {
                return true;
            }

            var listed = _session.Library.Library?.Games ?? [];
            return _works.Any(entry => entry.Key != GameId && listed.FirstOrDefault(game => game.Id == entry.Key) is { } game
                && ((entry.Value.Review is { } review && IsNewReview(game, review.Text, review.Score))
                    || (entry.Value.Time is { } time && IsNewTime(game, time.Hours, time.Minutes))));
        }
    }

    private static bool IsNewReview(SiteGame game, string text, int? score) =>
        text != (game.Review?.Text ?? string.Empty) || score != game.Review?.Score;

    private static bool IsNewTime(SiteGame game, string hours, string minutes) => (hours, minutes) != Written(game);

    // The hours written by hand, as the two boxes show them.
    private static (string Hours, string Minutes) Written(SiteGame game) =>
        game.PlayTime.Sources.FirstOrDefault(found => found.Source == SitePlayTimeSource.Manual)?.Minutes is { } total
            ? ((total / 60).ToString(CultureInfo.InvariantCulture), (total % 60).ToString(CultureInfo.InvariantCulture))
            : (string.Empty, string.Empty);

    /// <summary>The page is gone, with what was being typed.</summary>
    internal void Close() => Reset(0);

    private void Reset(int gameId)
    {
        KeepDrafts();
        GameId = gameId;
        _game = null;
        (_review, _score, _isReviewTyped, _reviewError) = (string.Empty, null, false, null);
        (_hours, _minutes, _isTimeTyped, _hoursError, _pictureError) = (string.Empty, string.Empty, false, null, null);
        Sources.Clear();
        ResetSaves();
        if (!_works.TryGetValue(gameId, out var work))
        {
            return;
        }

        if (work.Review is { } review)
        {
            (_score, _review, _isReviewTyped, _reviewError) = (review.Score, review.Text, true, review.Error);
        }

        if (work.Time is { } time)
        {
            (_hours, _minutes, _isTimeTyped, _hoursError) = (time.Hours, time.Minutes, true, time.Error);
        }
    }

    // What was not saved yet stays as it is on the page that is left.
    private void KeepDrafts()
    {
        if (!_works.TryGetValue(GameId, out var work))
        {
            return;
        }

        if (work.Review is not null)
        {
            work.Review = new(_score, _review, _reviewError);
        }

        if (work.Time is not null)
        {
            work.Time = new(_hours, _minutes, _hoursError);
        }
    }

    // The account left: nothing of it stays.
    private void Forget()
    {
        _works.Clear();
        (_review, _score, _isReviewTyped, _reviewError) = (string.Empty, null, false, null);
        (_hours, _minutes, _isTimeTyped, _hoursError, _pictureError) = (string.Empty, string.Empty, false, null, null);
        ResetSaves();
        RaiseAll();
    }

    private bool IsBusy(int gameId) => _session.Changes.IsBusy(gameId)
        || _works.TryGetValue(gameId, out var work) && (work.Status is not null || work.Colour is not null || work.Sending is not null);

    // Said, so that a button that does nothing says why.
    private bool IsRefused(int gameId)
    {
        var isBusy = IsBusy(gameId);
        if (isBusy)
        {
            _announcer.Say(_texts[TextKey.ChangeBusy]);
        }

        return isBusy;
    }

    // With the title of the game when another page is open.
    private void Tell(int gameId, string title, string text) => _announcer.Say(gameId == GameId ? text : $"{title}: {text}");

    private void ShowSources(IReadOnlyList<HoursRow> rows)
    {
        Sources.SyncTo([.. rows.Select(row => Sources.FirstOrDefault(found => found.Source == row.Source)
            ?? new HourChoice(row.Source, source => _ = SelectHoursAsync(source)))
            .Select((choice, index) =>
            {
                choice.Show(rows[index], Current.Source);
                return choice;
            })]);
    }

    private void MarkChoices()
    {
        var colour = Current.Colour ?? _game?.CardColor;
        foreach (var option in Colours)
        {
            option.Choice.IsChosen = option.Choice.Value == colour?.ToString();
        }

        foreach (var option in Scores)
        {
            option.IsChosen = option.Value == _score?.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void Score(int score)
    {
        if (_score != score)
        {
            (_score, _isReviewTyped) = (score, true);
        }
    }

    private void Type(ref string field, string? value)
    {
        if (Set(ref field, value ?? string.Empty))
        {
            _isTimeTyped = true;
        }
    }

    private DateTimeOffset Now => _session.Clock.GetUtcNow();

    // Saves at once. What is chosen while one is sent is sent after it: the last choice wins.
    private async Task SendLatestAsync(PendingChange change, Action<GameWork> forget, TextKey done)
    {
        var (gameId, title, field, work) = (change.GameId, change.Title, change.Field, Current);
        _session.KeepChange(change);
        ChangeOutcome<SiteGame?>? outcome;
        do
        {
            outcome = await _session.SendChangeAsync(gameId, field);
            if (outcome is { Failure: null, Answer: { } answer })
            {
                Accept(answer);
            }
        }
        // Without an answer, what waits goes later by itself.
        while (outcome is { Failure: null or { Kind: ApiFailure.Rejected } } && _session.HasChange(gameId, field));
        forget(work);
        Settle(gameId, title, outcome, done);
    }

    private void ChooseColour(SiteCardColor colour)
    {
        if (_game is { } game)
        {
            var work = Current;
            if (work.Colour is not null)
            {
                work.Colour = colour;
                _session.KeepChange(PendingChange.Colour(GameId, game.Title, colour, Now));
            }
            else if (colour != game.CardColor && !IsRefused(GameId))
            {
                work.Colour = colour;
                _ = SendLatestAsync(
                    PendingChange.Colour(GameId, game.Title, colour, Now), static found => found.Colour = null, TextKey.ColourSaved);
            }
        }

        MarkChoices();
    }

    private async Task SelectHoursAsync(SitePlayTimeSource source)
    {
        if (!CanChange || IsRefused(GameId))
        {
            RestoreSources();
            return;
        }

        var (gameId, title, work) = (GameId, _game!.Title, Current);
        work.Source = source;
        _session.KeepChange(PendingChange.Source(gameId, title, source, Now));
        var outcome = await _session.SendChangeAsync(gameId, ChangeField.HoursSource);
        work.Source = null;
        if (outcome is { Failure: null, Answer: { } answer })
        {
            Accept(answer);
        }

        Settle(gameId, title, outcome, TextKey.HoursChosen);
        RestoreSources();
    }

    private void RestoreSources()
    {
        foreach (var choice in Sources)
        {
            choice.Show(new HoursRow(choice.Name, choice.Hours, choice.Counts, choice.Date, choice.Source), Current.Source);
        }
    }

    // No answer, a failure of the server or too many requests: it stays in this PC and goes by itself.
    private static bool IsKept(ApiException failure) => failure.Kind is ApiFailure.Offline or ApiFailure.Server or ApiFailure.Limited;

    // A change that saves at once: what was refused goes back to what was shown, and why is said.
    private void Settle(int gameId, string title, ChangeOutcome<SiteGame?>? outcome, TextKey done)
    {
        if (outcome is { Failure: null })
        {
            Tell(gameId, title, _texts[done]);
        }
        else if (outcome is { Failure: { } kept } && IsKept(kept))
        {
            Tell(gameId, title, _texts[_session.IsWritten ? TextKey.ChangeKept : TextKey.ChangeNotKept]);
        }
        else if (outcome is { Failure: { } failure })
        {
            Tell(gameId, title, Why(failure)());
        }

        MarkChoices();
        RaiseAll();
    }

    private void Accept(SiteGame answer)
    {
        _session.Library.Apply(answer);
        _session.Library.Invalidate();
    }

    /// <param name="isChange">The request can have changed something, so a lost answer promises nothing.</param>
    private Func<string> Why(ApiException failure, bool isChange = true)
    {
        var isUnconfirmed = isChange && failure.Code is null && failure.Kind is ApiFailure.Offline or ApiFailure.Server;
        if (failure.Code is GameDetailViewModel.GameNotFound or LostChange.Outdated || isUnconfirmed)
        {
            // The reading that follows shows what the site has.
            _session.Library.Invalidate();
        }

        TextKey key = isUnconfirmed ? TextKey.ChangeUnconfirmed : failure.Code switch
        {
            GameDetailViewModel.GameNotFound => TextKey.GameGone,
            "cover_too_large" => TextKey.PictureTooLarge,
            "cover_empty" or "save_empty" => TextKey.FileEmpty,
            "cover_type" => TextKey.PictureType,
            "storage_full" => TextKey.SpaceFull,
            "save_other_game" or "save_too_large" or "save_type" => GameDetailViewModel.Why(failure.Code),
            "save_not_found" => TextKey.SaveGone,
            "hours_file_too_large" => TextKey.HoursFileTooLarge,
            "hours_file_type" => TextKey.HoursFileType,
            "hours_file_invalid" => TextKey.HoursFileInvalid,
            "hours_game_not_found" => TextKey.HoursFileNoGame,
            LostChange.Outdated => TextKey.ChangeOutdated,
            _ => failure.Kind switch
            {
                ApiFailure.Offline => TextKey.ChangeOffline,
                ApiFailure.Limited => TextKey.TooManyBody,
                _ => TextKey.ChangeFailed,
            },
        };
        return () => _texts[key];
    }

    private async Task SaveReviewAsync()
    {
        if (!CanChange || IsRefused(GameId))
        {
            return;
        }

        if (_score is not { } score)
        {
            _reviewError = () => _texts[TextKey.ScoreMissing];
            RaiseAll();
            return;
        }

        var (gameId, title, text, work) = (GameId, _game!.Title, _review, Current);
        var sent = new ReviewDraft(score, text, null);
        (_reviewError, work.Review, work.IsSavingReview) = (null, sent, true);
        _session.KeepChange(PendingChange.Review(gameId, title, score, text, Now));
        var outcome = await _session.SendChangeAsync(gameId, ChangeField.Review);
        work.IsSavingReview = false;
        if (outcome is { Failure: null } || outcome is { Failure: { } unsent } && IsKept(unsent) && _session.IsWritten)
        {
            work.Review = null;
            // What was typed meanwhile stays.
            if (gameId == GameId && _review == text && _score == score)
            {
                _isReviewTyped = false;
            }

            if (outcome.Answer is { } answer)
            {
                Accept(answer);
            }

            Tell(gameId, title, _texts[outcome.Failure is null ? TextKey.ReviewSaved : TextKey.ChangeKept]);
        }
        else if (outcome is { Failure: { } failure })
        {
            // The error is read where it is written.
            var error = IsKept(failure) ? () => _texts[TextKey.ChangeNotKept] : Why(failure);
            work.Review = (work.Review ?? sent) with { Error = error };
            if (gameId == GameId)
            {
                // The page was opened again meanwhile.
                if (!_isReviewTyped)
                {
                    (_score, _review, _isReviewTyped) = (score, text, true);
                }

                _reviewError = error;
            }
            else
            {
                Tell(gameId, title, error());
            }
        }

        RaiseAll();
    }

    private void AskToDeleteReview()
    {
        if (!CanChange)
        {
            return;
        }

        var (gameId, title) = (GameId, _game!.Title);
        _ask(new DialogViewModel(
            () => _texts[TextKey.ReviewDeleteTitle], () => _texts[TextKey.ReviewDeleteBody], () => _texts[TextKey.ReviewDelete],
            () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            IsDangerous = true,
            IsDelete = true,
            BusyText = () => _texts[TextKey.RemovingNow],
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                if (IsBusy(gameId))
                {
                    return () => _texts[TextKey.ChangeBusy];
                }

                _session.KeepChange(PendingChange.Review(gameId, title, null, null, Now));
                var outcome = await _session.SendChangeAsync(gameId, ChangeField.Review);
                if (outcome is { Failure: { } failure } && !IsKept(failure))
                {
                    return Why(failure);
                }

                if (outcome is { Failure: not null } && !_session.IsWritten)
                {
                    return () => _texts[TextKey.ChangeNotKept];
                }

                if (outcome is not null)
                {
                    if (gameId == GameId)
                    {
                        _isReviewTyped = false;
                    }

                    if (_works.TryGetValue(gameId, out var work))
                    {
                        work.Review = null;
                    }

                    if (outcome.Answer is { } answer)
                    {
                        Accept(answer);
                    }

                    Tell(gameId, title, _texts[outcome.Failure is null ? TextKey.ReviewDeleted : TextKey.ChangeKept]);
                }

                return null;
            },
        });
    }

    private async Task SaveHoursAsync()
    {
        if (!CanChange || IsRefused(GameId))
        {
            return;
        }

        if (Total() is not { } total)
        {
            _hoursError = () => _texts[TextKey.HoursInvalid];
            RaiseAll();
            return;
        }

        var (gameId, title, work) = (GameId, _game!.Title, Current);
        var sent = new TimeDraft(_hours, _minutes, null);
        (_hoursError, work.Time, work.IsSavingHours) = (null, sent, true);
        _session.KeepChange(PendingChange.Hours(gameId, title, total, Now));
        var outcome = await _session.SendChangeAsync(gameId, ChangeField.Hours);
        work.IsSavingHours = false;
        if (outcome is { Failure: null } || outcome is { Failure: { } unsent } && IsKept(unsent) && _session.IsWritten)
        {
            work.Time = null;
            if (gameId == GameId && Total() == total)
            {
                _isTimeTyped = false;
            }

            if (outcome.Answer is { } answer)
            {
                Accept(answer);
            }

            Tell(gameId, title, _texts[outcome.Failure is null ? TextKey.HoursSaved : TextKey.ChangeKept]);
        }
        else if (outcome is { Failure: { } failure })
        {
            var error = IsKept(failure) ? () => _texts[TextKey.ChangeNotKept] : Why(failure);
            work.Time = (work.Time ?? sent) with { Error = error };
            if (gameId == GameId)
            {
                // The page was opened again meanwhile.
                if (!_isTimeTyped)
                {
                    (_hours, _minutes, _isTimeTyped) = (sent.Hours, sent.Minutes, true);
                }

                _hoursError = error;
            }
            else
            {
                Tell(gameId, title, error());
            }
        }

        RaiseAll();
    }

    // The minutes of what was typed, or null when it is not possible. One of the two can be left empty.
    private int? Total()
    {
        const int MaxHours = 100_000;
        var (hours, minutes) = (_hours.Trim(), _minutes.Trim());
        if (hours.Length == 0 && minutes.Length == 0)
        {
            return null;
        }

        int h = 0, m = 0;
        return (hours.Length == 0 || int.TryParse(hours, NumberStyles.None, CultureInfo.InvariantCulture, out h))
            && (minutes.Length == 0 || int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out m))
            && h <= MaxHours && m <= 59 && (h * 60) + m <= MaxHours * 60
                ? (h * 60) + m
                : null;
    }

    private async Task ImportHoursAsync()
    {
        const int MaxBytes = 256 * 1024;
        var gameId = GameId;
        if (!CanReachSite || IsRefused(gameId))
        {
            return;
        }

        var title = _game!.Title;
        if (await _desktop.PickFileAsync(_texts[TextKey.ChooseHoursFile]) is not { } path || gameId != GameId)
        {
            return;
        }

        var name = Path.GetFileName(path);
        if (!(name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            _announcer.Say(_texts[TextKey.HoursFileType]);
            return;
        }

        var (content, isTooLarge) = await ReadAsync(path, MaxBytes);
        if (content is null)
        {
            Tell(gameId, title, _texts[isTooLarge ? TextKey.HoursFileTooLarge : TextKey.FileUnreadable]);
            return;
        }

        if (IsRefused(gameId))
        {
            return;
        }

        var before = FileRecord();
        var outcome = await _session.Changes.RunAsync(gameId, (site, token) => site.ImportHoursAsync(gameId, name, content, token));
        if (outcome is { Failure: { } failure })
        {
            if (!IsUncertain(failure))
            {
                Tell(gameId, title, Why(failure, isChange: false)());
                return;
            }

            // It can have arrived: only a reading that started now can tell.
            await _session.Library.RefreshAsync();
            if (_session.Library.Failure is not null || _session.Library.Library is null)
            {
                Tell(gameId, title, _texts[TextKey.HoursFileUnknown]);
            }
            else if (FileRecord() is { } after && after != before)
            {
                Tell(gameId, title, _texts.With(TextKey.HoursRead, SiteTexts.Hours(_texts, after.Minutes)));
            }
            else
            {
                Tell(gameId, title, Why(failure, isChange: false)());
            }
        }
        else if (outcome is { Answer: { } answer })
        {
            _session.DropHoursChanges(gameId);
            Accept(answer);
            var read = answer.PlayTime.Sources.FirstOrDefault(found => found.Source == SitePlayTimeSource.File)?.Minutes;
            Tell(gameId, title, _texts.With(TextKey.HoursRead, SiteTexts.Hours(_texts, read ?? answer.PlayTime.Minutes)));
        }

        SitePlayTimeRecord? FileRecord() => _session.Library.Library?.Games.FirstOrDefault(game => game.Id == gameId)?
            .PlayTime.Sources.FirstOrDefault(found => found.Source == SitePlayTimeSource.File);
    }

    // For what is sent only once: when the connection was never made, it did not arrive.
    private static bool IsUncertain(ApiException failure) =>
        !failure.NeverSent && failure.Kind is ApiFailure.Offline or ApiFailure.Server;

    // Null when it is larger than that, or could not be read.
    private static Task<(byte[]? Content, bool IsTooLarge)> ReadAsync(string path, int most) => Task.Run<(byte[]?, bool)>(() =>
    {
        try
        {
            using var file = File.OpenRead(path);
            var content = new byte[most + 1];
            var length = file.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
            return length > most ? (null, true) : (content[..length], false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, false);
        }
    });

    private async Task ChoosePictureAsync()
    {
        const int MaxBytes = 5 * 1024 * 1024;
        var gameId = GameId;
        if (!CanReachSite || IsRefused(gameId))
        {
            return;
        }

        var title = _game!.Title;
        if (await _desktop.PickFileAsync(_texts[TextKey.ChoosePicture]) is not { } path || gameId != GameId)
        {
            return;
        }

        var (content, isTooLarge) = await ReadAsync(path, MaxBytes);
        TextKey? wrong = content is null ? isTooLarge ? TextKey.PictureTooLarge : TextKey.FileUnreadable
            : content.Length == 0 ? TextKey.FileEmpty
            : !IsPicture(content) ? TextKey.PictureType
            : null;
        if (wrong is { } key)
        {
            ShowPictureError(gameId, title, () => _texts[key]);
            return;
        }

        if (gameId == GameId)
        {
            _pictureError = null;
            RaiseAll();
        }

        if (IsRefused(gameId))
        {
            return;
        }

        var name = Path.GetFileName(path);
        var outcome = await _session.Changes.RunAsync(gameId, (site, token) => site.SetCoverAsync(gameId, name, content!, token));
        if (outcome is { Answer: { } answer, Failure: null })
        {
            Accept(answer);
            Tell(gameId, title, _texts[TextKey.PictureSaved]);
        }
        else if (outcome is { Failure: { } failure })
        {
            ShowPictureError(gameId, title, Why(failure));
        }

        RaiseAll();
    }

    private void ShowPictureError(int gameId, string title, Func<string> why)
    {
        if (gameId == GameId)
        {
            _pictureError = why;
            RaiseAll();
        }
        else
        {
            Tell(gameId, title, why());
        }
    }

    // PNG, JPEG or WebP, by the start of the file.
    private static bool IsPicture(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])
        || content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8));

    private void AskToRemove()
    {
        if (!CanReachSite || _game is not { } game)
        {
            return;
        }

        var (gameId, title) = (game.Id, game.Title);
        // What is known of the removal: the site has it done, or nothing can tell.
        var (isRemoved, isUnconfirmed) = (false, false);
        _ask(new DialogViewModel(
            () => _texts.With(TextKey.RemoveGameTitle, title), () => _texts[TextKey.RemoveGameBody], () => _texts[TextKey.RemoveGame],
            () => _texts[TextKey.Cancel], () => Task.CompletedTask)
        {
            FactTexts = [() => _texts[TextKey.RemoveGameKept]],
            IsDangerous = true,
            IsDelete = true,
            BusyText = () => _texts[TextKey.RemovingNow],
            RetryText = () => _texts[TextKey.TryAgain],
            Attempt = async () =>
            {
                if (IsBusy(gameId))
                {
                    return () => _texts[TextKey.ChangeBusy];
                }

                isUnconfirmed = false;
                var outcome = await _session.Changes.RunAsync(gameId, async (site, token) =>
                {
                    try
                    {
                        await site.RemoveGameAsync(gameId, token);
                    }
                    catch (ApiException failure) when (failure.Kind is ApiFailure.Offline or ApiFailure.Server)
                    {
                        // It can have been done: the game tells.
                        try
                        {
                            await site.SavesAsync(gameId, token);
                        }
                        catch (ApiException check) when (check.Code == GameDetailViewModel.GameNotFound)
                        {
                            isRemoved = true;
                            return true;
                        }
                        catch (ApiException)
                        {
                            isUnconfirmed = true;
                            throw;
                        }

                        // It is still there.
                        throw;
                    }

                    isRemoved = true;
                    return true;
                });
                if (outcome is { Failure: { } why })
                {
                    if (why.Kind is ApiFailure.Offline or ApiFailure.Server)
                    {
                        _session.Library.Invalidate();
                    }

                    TextKey key = isUnconfirmed ? TextKey.RemoveUnconfirmed : why.Kind switch
                    {
                        ApiFailure.Limited => TextKey.TooManyBody,
                        ApiFailure.Offline => TextKey.RemoveOffline,
                        _ => TextKey.RemoveFailed,
                    };
                    return () => _texts[key];
                }

                if (outcome is null && isRemoved)
                {
                    // The link ended after the answer: this PC is marked all the same, and nothing is said.
                    isRemoved = false;
                    await _session.ForgetGameAsync(gameId);
                }

                return null;
            },
            // With the question gone, so that the page that follows can take the keyboard.
            Then = async () =>
            {
                if (isRemoved)
                {
                    if (gameId == GameId)
                    {
                        _leave();
                    }

                    _works.Remove(gameId);
                    await _session.ForgetGameAsync(gameId);
                    _announcer.Say(_texts.With(TextKey.GameRemoved, title));
                }
            },
        });
    }

    private static TextKey ColourName(SiteCardColor colour) => colour switch
    {
        SiteCardColor.Sea => TextKey.ColourSea,
        SiteCardColor.Green => TextKey.ColourGreen,
        SiteCardColor.Red => TextKey.ColourRed,
        SiteCardColor.Slate => TextKey.ColourSlate,
        SiteCardColor.Orange => TextKey.ColourOrange,
        _ => TextKey.ColourPink,
    };
}
