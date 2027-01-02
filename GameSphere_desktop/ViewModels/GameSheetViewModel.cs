using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public enum GameTab
{
    Achievements,
    Saves,
    Hours,
    Details,
}

/// <summary>The page of a game, with what the site shows. What is changed there is in <see cref="Edit"/>.</summary>
public sealed class GameSheetViewModel : ObservableObject
{
    private const int FirstOfGroup = 12;
    private const int LatestShown = 5;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Action _changeSave;
    private readonly Action _showPc;
    private readonly Command _showAllDone;
    private readonly Command _showAllToDo;
    private readonly Dictionary<string, CoverViewModel> _icons = [];
    private GameViewModel? _pc;
    private SiteGame? _listed;
    private GameTab _tab;
    private FilterOption _filter;
    private bool _showsAllDone;
    private bool _showsAllToDo;
    private string? _coverUrl;
    private int _reads;
    private IReadOnlyList<AchievementLine> _lines = [];
    private (SiteGameAchievements?, string, bool, bool, Language) _made;

    public GameSheetViewModel(
        AppSession session, Texts texts, Announcer announcer, Action changeSave, Action showPc, IDesktop desktop,
        Action<DialogViewModel> ask, Action leave, Action<int> chooseSteamGame)
    {
        (_session, _texts, _changeSave, _showPc) = (session, texts, changeSave, showPc);
        Filters =
        [
            new("All", () => Filtered(TextKey.FilterAll, null), Choose),
            new("InProgress", () => Filtered(TextKey.FilterInProgress, AchievementState.InProgress), Choose),
            new("Done", () => Filtered(TextKey.FilterDone, AchievementState.Done), Choose),
            new("Locked", () => Filtered(TextKey.FilterLocked, AchievementState.Locked), Choose),
        ];
        _filter = Filters[0];
        _filter.IsChosen = true;
        RetryCommand = new AsyncCommand(RetryAsync);
        Edit = new GameEditViewModel(session, texts, desktop, announcer, ask, leave, chooseSteamGame);
        SendSaveCommand = new Command(() => Tab = GameTab.Saves);
        NoteCommand = new Command(ActOnNote);
        _showAllDone = new Command(() =>
        {
            _showsAllDone = true;
            Show();
        });
        _showAllToDo = new Command(() =>
        {
            _showsAllToDo = true;
            Show();
        });
        SeeDoneCommand = new Command(() => Filter = Filters.Single(option => option.Value == "Done"));
    }

    public AsyncCommand RetryCommand { get; }

    /// <summary>Opens the tab where a save is sent.</summary>
    public Command SendSaveCommand { get; }

    public GameEditViewModel Edit { get; }

    public Command NoteCommand { get; }

    public int GameId { get; private set; }

    public IReadOnlyList<FilterOption> Filters { get; }

    public FilterOption Filter
    {
        get => _filter;
        set
        {
            if (value is not null && Set(ref _filter, value))
            {
                (_showsAllDone, _showsAllToDo) = (false, false);
                Mark();
                Show();
            }
        }
    }

    public GameTab Tab
    {
        get => _tab;
        set
        {
            if (Set(ref _tab, value))
            {
                ShowEdit();
                RaiseAll();
            }
        }
    }

    public bool IsAchievementsTab
    {
        get => Tab == GameTab.Achievements;
        set => Pick(value, GameTab.Achievements);
    }

    public bool IsSavesTab
    {
        get => Tab == GameTab.Saves;
        set => Pick(value, GameTab.Saves);
    }

    public bool IsHoursTab
    {
        get => Tab == GameTab.Hours;
        set => Pick(value, GameTab.Hours);
    }

    public bool IsDetailsTab
    {
        get => Tab == GameTab.Details;
        set => Pick(value, GameTab.Details);
    }

    private GameSnapshot? Snapshot => _session.Library.Game is { } read && read.Game.Id == GameId ? read : null;

    private SiteGame? Game => Snapshot?.Game ?? _listed;

    /// <summary>The game of this page, read, when it is Rocket League.</summary>
    internal SiteGame? RocketLeagueGame => Snapshot?.Game is { RocketLeague: not null } game ? game : null;

    private bool HasFailed => Snapshot is null && _session.Library.GameFailure is not null;

    public bool IsReading => Snapshot is null && !HasFailed;

    /// <summary>Without a copy of this game, one that is not in this PC has nothing to show.</summary>
    public bool HasHero => Game is not null && (!HasFailed || _pc is not null);

    public bool IsBlocked => !HasHero && !IsReading;

    public string BlockTitle => _texts[_session.IsWaking ? TextKey.Waking : _session.Library.GameFailure == ApiFailure.Offline ? TextKey.OfflineShort : TextKey.GameFailedTitle];

    public string BlockBody => _session.IsWaking ? _texts[TextKey.WakingBody] : _session.Library.GameFailure == ApiFailure.Offline
        ? _texts.With(TextKey.NotOpenedBody, Game?.Title ?? string.Empty)
        : _texts[TextKey.GameFailedBody];

    public string Title => Game?.Title ?? string.Empty;

    public int ColourNumber => Game is { } game ? SiteTexts.Colour(game.CardColor) : 0;

    public CoverViewModel Cover { get; private set; } = new(bring: null);

    public string Meta => Game is { } game
        ? string.Join(", ", new[] { SiteTexts.Of(_texts, game.Status) }
            .Concat(game.Genres.Select(genre => SiteTexts.Genre(_texts, genre).ToLower(_texts.Culture))))
        : string.Empty;

    public string Hours => SiteTexts.Hours(_texts, Game?.PlayTime.Minutes);

    // While the page is read, what the library already has.
    private SiteCardProgress? Listed => _listed?.Progress;

    private (int Completed, int Total)? Count => Snapshot?.Achievements is { } found ? (found.Completed, found.Total)
        : Listed is { } listed ? (listed.Completed, listed.Total)
        : null;

    public string Achievements => Count is { } count
        ? count.Total > 0 ? $"{Number(count.Completed)}/{Number(count.Total)}" : _texts[TextKey.NotReadYet]
        : "-";

    public string Xp => Snapshot?.Achievements is { } found
        ? Number(found.Items.Where(item => item.State == AchievementState.Done).Sum(item => (long)item.Xp))
        : "-";

    public string LastSave => Snapshot is { } read
        ? read.Saves.Count == 0 ? _texts[TextKey.NoneYet] : Age(read.Saves.Max(save => save.UploadedAt))
        : Listed is not { } listed ? "-"
        : listed.LastSaveAt is { } time ? Age(time)
        : _texts[TextKey.NoneYet];

    private string Age(DateTimeOffset time) => _texts.Age(Local(time), _session.Clock.GetLocalNow());

    public bool HasBlocks => Count is { Total: > 0 };

    public double Ratio => Count is { Total: > 0 } count ? (double)count.Completed / count.Total : 0;

    public bool HasGear => _pc is not null;

    public bool IsNotHere => _pc is null && _session.Settings.HasSearched;

    /// <summary>The app cannot say yet if the game is on this PC.</summary>
    public bool IsNotSearched => _pc is null && !_session.Settings.HasSearched;

    public string GearName => _texts.With(TextKey.GearName, Title);

    private NoteKind Note
    {
        get
        {
            if (Snapshot is not null && (_session.Library.GameFailure is not null || IsOffline))
            {
                return NoteKind.Old;
            }

            return _pc?.Activity switch
            {
                GameActivity.ToChoose => NoteKind.Choose,
                GameActivity.Refused => NoteKind.Refused,
                _ => NoteKind.None,
            };
        }
    }

    private bool IsOffline =>
        _session.Library.Failure == ApiFailure.Offline || _session.Library.GameFailure == ApiFailure.Offline;

    public bool HasNote => Note != NoteKind.None;

    public string NoteText => Note switch
    {
        NoteKind.Old => _session.IsWaking
            ? _texts.With(TextKey.WakingCopyFrom, _texts.MomentInline(Local(Snapshot!.ReadAt), _session.Clock.GetLocalNow()))
        : IsOffline
            ? _texts.With(TextKey.CopyFrom, _texts.MomentInline(Local(Snapshot!.ReadAt), _session.Clock.GetLocalNow()))
                + " " + _texts[TextKey.OfflineNoChanges]
            : _texts[TextKey.GameStale],
        NoteKind.Choose => _texts[_pc?.Game?.Store == GameStore.Minecraft ? TextKey.GameAskPlayer : TextKey.GameAsk],
        NoteKind.Refused => _texts[TextKey.GameRefused],
        _ => string.Empty,
    };

    public string NoteAction => Note switch
    {
        NoteKind.Old => _texts[TextKey.TryAgain],
        NoteKind.Choose => _texts[TextKey.Choose],
        NoteKind.Refused => _texts[TextKey.SeeWhy],
        _ => string.Empty,
    };

    // Achievements and saves.

    /// <summary>The shape of the achievements while they are read.</summary>
    public bool ShowsSkeleton => IsReading && Tab == GameTab.Achievements;

    public bool ShowsAchievementsFailed => HasFailed && Tab == GameTab.Achievements;

    public bool ShowsWait => IsReading && Tab == GameTab.Saves;

    public bool ShowsProgressFailed => HasFailed && Tab == GameTab.Saves;

    public bool ShowsAchievements => Tab == GameTab.Achievements && Snapshot?.Achievements.Total > 0;

    public bool HasNoAchievements => Tab == GameTab.Achievements && Snapshot?.Achievements.Total == 0;

    public IReadOnlyList<AchievementLine> Lines => _lines;

    public string Summary => Snapshot?.Achievements is { Total: > 0 } found
        ? _texts.With(
            TextKey.AchSummary, Number(found.Completed), Number(found.Total),
            Percent(found.Completed, found.Total).ToString("0", _texts.Culture))
        : string.Empty;

    /// <summary>As the site says it: whole only with all of them.</summary>
    private static double Percent(int won, int all) =>
        won < all ? Math.Min(99, Math.Round(100.0 * won / all, MidpointRounding.AwayFromZero)) : 100;

    /// <summary>The last ones that were won, the newest first.</summary>
    public IReadOnlyList<AchievementRow> Latest { get; private set; } = [];

    public bool HasLatest => Latest.Count > 0;

    /// <summary>How many more were won than those of <see cref="Latest"/>, or null when they are all there.</summary>
    public string? More { get; private set; }

    public bool HasMore => More is not null;

    public string MoreName { get; private set; } = string.Empty;

    public Command SeeDoneCommand { get; }

    public string? Source => Snapshot?.Saves.Select(save => save.Reader).FirstOrDefault(reader => reader is not null) is { } reader
        ? _texts.With(TextKey.ProgressSource, MetricNames.Reader(reader, _texts.Language))
        : null;

    public bool HasSource => Source is not null;

    public bool ShowsSaves => Tab == GameTab.Saves && Snapshot?.Saves.Count > 0;

    public bool ShowsSend => Tab == GameTab.Saves && HasHero;

    public bool HasNoVersions => Tab == GameTab.Saves && Snapshot?.Saves.Count == 0;

    public IReadOnlyList<SaveRow> Saves => Snapshot is not { } read
        ? []
        : [.. read.Saves.Select((save, index) => new SaveRow(
            "v" + save.Version.ToString(_texts.Culture), _texts.Date(Local(save.UploadedAt)), save.FileName, _texts.Size(save.SizeBytes),
            save.Reader is null ? _texts[TextKey.ReaderMissing] : MetricNames.Reader(save.Reader, _texts.Language), index == 0))];

    // Hours.

    public IReadOnlyList<HoursRow> Sources => Game is not { } game
        ? []
        : [.. game.PlayTime.Sources.Select(found => new HoursRow(
            _texts[found.Source switch
            {
                SitePlayTimeSource.Manual => TextKey.SourceManual,
                SitePlayTimeSource.File => TextKey.SourceFile,
                SitePlayTimeSource.Steam => TextKey.SourceSteam,
                SitePlayTimeSource.Pc => TextKey.SourcePc,
                SitePlayTimeSource.Epic => TextKey.SourceEpic,
                _ => TextKey.SourceOther,
            }],
            SiteTexts.Hours(_texts, found.Minutes), found.Source == game.PlayTime.SelectedSource, Below(found), found.Source))];

    private static SitePlayTimeRecord? EpicRecord(SiteGameHours hours) =>
        hours.Sources.FirstOrDefault(record => record.Source == SitePlayTimeSource.Epic);

    // Where the number comes from, when that is known, and otherwise when it was noted.
    private string Below(SitePlayTimeRecord record)
    {
        if (record.Source == SitePlayTimeSource.Epic && _session.Stores.PartsOf(GameId) is { } parts)
        {
            return parts.Heroic > 0
                ? _texts.With(TextKey.HoursFromBoth, _texts.Duration(parts.Account), _texts.Duration(parts.Heroic))
                : _texts.With(TextKey.HoursFromAccount, _texts.Duration(parts.Account));
        }

        return _texts.Date(Local(record.RecordedAt));
    }

    public string HoursHint => _texts[Game is { } game && EpicRecord(game.PlayTime) is not null
        ? TextKey.HoursFromStore
        : TextKey.HoursNeverAdded];

    public bool HasCaughtUp => _session.Stores.CaughtUp.ContainsKey(GameId);

    public string CaughtUpText => _session.Stores.CaughtUp.TryGetValue(GameId, out var minutes)
        ? _texts.With(TextKey.HoursCaughtUp, _texts.Duration(minutes))
        : string.Empty;

    public bool HasHours => Game?.PlayTime.Sources.Count > 0;

    public bool HasNoHours => !HasHours;

    // Details.

    private SiteGameLength? Length => Game?.Length;

    public bool HasNoLength => Length is null;

    public bool IsEndless => Length?.IsEndless == true;

    public bool HasStory => Length?.StoryMinutes is not null;

    public bool HasNormal => Length?.NormalMinutes is not null;

    public bool HasComplete => Length?.CompleteMinutes is not null;

    public bool HasTimes => HasStory || HasNormal || HasComplete;

    public string Story => SiteTexts.Hours(_texts, Length?.StoryMinutes);

    public string Normal => SiteTexts.Hours(_texts, Length?.NormalMinutes);

    public string Complete => SiteTexts.Hours(_texts, Length?.CompleteMinutes);

    public IReadOnlyList<AddOnRow> AddOns => [.. (Length?.AddOns ?? []).Select(found => new AddOnRow(found.Name, SiteTexts.Hours(_texts, found.Minutes)))];

    public bool HasAddOns => Length?.AddOns.Count > 0;

    public string About => string.IsNullOrWhiteSpace(Game?.Description) ? _texts[TextKey.NoDescription] : Game.Description;

    public string Released => Game?.ReleaseDate is { } date
        ? _texts.Date(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero))
        : _texts[TextKey.NoData];

    public string GenresText => Game is { Genres.Count: > 0 } game
        ? string.Join(", ", game.Genres.Select(genre => SiteTexts.Genre(_texts, genre)))
        : _texts[TextKey.NoData];

    public bool HasReview => Game?.Review is not null;

    public string Score => Game?.Review is { } review ? _texts.With(TextKey.ScoreOfTen, review.Score) : string.Empty;

    public string ReviewText => Game?.Review?.Text ?? string.Empty;

    public void Open(int gameId, GameViewModel? pc, SiteGame? listed)
    {
        if (gameId != GameId)
        {
            (GameId, _tab, _filter, _showsAllDone, _showsAllToDo) = (gameId, GameTab.Achievements, Filters[0], false, false);
            Mark();
            _icons.Clear();
        }

        Update(pc, listed);
    }

    /// <summary>Something that the page shows may have changed.</summary>
    public void Update(GameViewModel? pc, SiteGame? listed)
    {
        (_pc, _listed) = (pc, listed);
        Show();
    }

    public void Close()
    {
        (GameId, _pc, _listed) = (0, null, null);
        Edit.Close();
    }

    private void ShowEdit() => Edit.Show(GameId, Game, Snapshot, IsOffline, Tab == GameTab.Saves, Sources);

    private void Choose(FilterOption option) => Filter = option;

    private void Mark()
    {
        foreach (var option in Filters)
        {
            option.IsChosen = option == _filter;
        }
    }

    private void Show()
    {
        if (Game is { } game && game.CoverUrl != _coverUrl)
        {
            _coverUrl = game.CoverUrl;
            Cover = new CoverViewModel(_coverUrl is null ? null : () => _session.Library.CoverAsync(game));
        }
        else if (Game is null)
        {
            (_coverUrl, Cover) = (null, new CoverViewModel(bring: null));
        }

        MakeLines();
        if (_reads != _session.Library.Reads)
        {
            _reads = _session.Library.Reads;
            Cover.Retry();
            foreach (var icon in _icons.Values)
            {
                icon.Retry();
            }
        }

        foreach (var filter in Filters)
        {
            filter.Refresh();
        }

        ShowEdit();
        RaiseAll();
    }

    // Made again only when what they say changed, so that the focus and the scroll stay.
    private void MakeLines()
    {
        var found = Snapshot?.Achievements;
        var made = (found, _filter.Value, _showsAllDone, _showsAllToDo, _texts.Language);
        if (made == _made)
        {
            return;
        }

        _made = made;
        var lines = new List<AchievementLine>();
        (Latest, More, MoreName) = ([], null, string.Empty);
        if (found is not null)
        {
            var filter = _filter.Value;
            var done = found.Items.Where(item => item.State == AchievementState.Done)
                .OrderByDescending(item => item.EarnedAt).ThenByDescending(item => item.Difficulty).ThenByDescending(item => item.Tier)
                .ToList();
            var secret = found.Items.Count(IsSecret);
            // The closest first. Among those as close, the lowest goals, and of Steam the most common.
            var toDo = found.Items
                .Where(item => item.State != AchievementState.Done && !IsSecret(item)
                    && (filter == "All" || item.State.ToString() == filter))
                .OrderByDescending(item => item.Target > 0 ? (double)item.Progress / item.Target : 0)
                .ThenBy(item => item.Position > 0 ? item.Position : item.Tier)
                .ThenByDescending(item => item.Steam?.Percent ?? 0)
                .ThenBy(item => item.Target)
                .ToList();

            if (found.IsOutsideSteamAccount && found.Items.Any(item => item.Steam is not null))
            {
                lines.Add(new AchievementSentence(_texts[TextKey.OutsideSteamAccount]));
            }

            var before = lines.Count;
            if (filter is "All" or "Done")
            {
                Group(lines, TextKey.AchEarnedGroup, done, _showsAllDone, _showAllDone);
            }

            if (filter != "Done")
            {
                Group(lines, TextKey.AchTodoGroup, toDo, _showsAllToDo, _showAllToDo);
            }

            if (filter is "All" or "Locked" && secret > 0)
            {
                lines.Add(new AchievementHidden(
                    _texts.Count(secret, TextKey.AchHiddenOne, TextKey.AchHiddenMany), _texts[TextKey.AchHiddenBody]));
            }

            if (lines.Count == before)
            {
                lines.Add(new AchievementSentence(_texts[TextKey.NoneInState]));
            }

            Latest = [.. done.Take(LatestShown).Select(Row)];
            if (done.Count > LatestShown)
            {
                More = "+" + Number(done.Count - LatestShown);
                MoreName = _texts.With(TextKey.AchMore, Number(done.Count - LatestShown));
            }
        }

        _lines = lines;
    }

    // A secret one of Steam says nothing of itself until it is won.
    private static bool IsSecret(SiteAchievement item) => item is { State: not AchievementState.Done, Steam.Name: null };

    private void Group(List<AchievementLine> lines, TextKey title, List<SiteAchievement> items, bool showsAll, Command showAll)
    {
        if (items.Count == 0)
        {
            return;
        }

        lines.Add(new AchievementHeading(_texts[title], Number(items.Count)));
        lines.AddRange(items.Take(showsAll ? items.Count : FirstOfGroup).Select(Row));
        if (!showsAll && items.Count > FirstOfGroup)
        {
            lines.Add(new AchievementShowAll(showAll, _texts.With(TextKey.AchShowAll, Number(items.Count)), items[FirstOfGroup].Id));
        }
    }

    private AchievementRow Row(SiteAchievement item) =>
        AchievementRow.Of(_texts, _session.Clock.LocalTimeZone, item, Icon(item.Steam?.IconUrl));

    private CoverViewModel Icon(string? url)
    {
        if (url is null)
        {
            return new CoverViewModel(bring: null);
        }

        return _icons.TryGetValue(url, out var icon) ? icon : _icons[url] = new CoverViewModel(() => _session.GetIconAsync(url));
    }

    private string Filtered(TextKey key, AchievementState? state) =>
        _texts.With(key, Number(Snapshot?.Achievements.Items.Count(item => state is null || item.State == state) ?? 0));

    private string Number(long value) => value.ToString("N0", _texts.Culture);

    private DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone);

    private void Pick(bool isChosen, GameTab tab)
    {
        // A radio button also says when it is no longer the chosen one.
        if (isChosen)
        {
            Tab = tab;
        }
    }

    private async Task RetryAsync()
    {
        if (GameId <= 0)
        {
            return;
        }

        // The list too, or the page would go on saying that there is no connection.
        if (_session.Library.Failure is not null)
        {
            await _session.Library.RefreshAsync();
        }

        await _session.Library.OpenAsync(GameId);
    }

    private void ActOnNote()
    {
        switch (Note)
        {
            case NoteKind.Old:
                RetryCommand.Execute(null);
                break;
            case NoteKind.Choose:
                _changeSave();
                break;
            case NoteKind.Refused:
                _showPc();
                break;
        }
    }

    private enum NoteKind
    {
        None,
        Old,
        Choose,
        Refused,
    }
}
