using System.Collections.ObjectModel;
using System.ComponentModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A group that the list of medals can be limited to.</summary>
public sealed class MedalGroupOption(string id) : ObservableObject
{
    private string _name = string.Empty;

    public string Id { get; } = id;

    public string Name
    {
        get => _name;
        internal set => Set(ref _name, value);
    }

    public override string ToString() => Name;
}

public enum MedalShow
{
    All,
    Earned,
    Missing,
}

/// <summary>One of the choices of what to show, with how many it shows.</summary>
public sealed class MedalShowOption(MedalShow show, Action<MedalShow> choose) : ObservableObject
{
    private bool _isChosen = show == MedalShow.All;
    private string _text = string.Empty;

    public MedalShow Show { get; } = show;

    public string Text
    {
        get => _text;
        internal set => Set(ref _text, value);
    }

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value) && value)
            {
                choose(Show);
            }
        }
    }
}

/// <summary>The medals of one group.</summary>
public sealed class MedalGroupRows(string id) : ObservableObject
{
    private string _name = string.Empty;
    private string? _hint;

    public string Id { get; } = id;

    public string Name
    {
        get => _name;
        internal set => Set(ref _name, value);
    }

    /// <summary>Null when there is nothing to explain.</summary>
    public string? Hint
    {
        get => _hint;
        internal set => Set(ref _hint, value);
    }

    public ObservableCollection<MedalRow> Medals { get; } = [];
}

/// <summary>The general achievements and the medals of the account, also without a connection.</summary>
public sealed class AchievementsViewModel : ObservableObject
{
    private const string Everything = "all";
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Dictionary<string, MedalRow> _medals = [];
    private readonly Dictionary<string, MedalRow> _general = [];
    private readonly Dictionary<string, MedalGroupRows> _groups = [];
    private readonly Dictionary<string, MedalGroupOption> _options = [];
    private MedalGroupOption _selected;
    private MedalShow _show;
    private readonly Dictionary<string, CoverViewModel> _icons = [];
    private (IReadOnlyList<SiteRecentAchievement>?, Language) _made;
    private int _reads;

    /// <param name="back">Goes to the library.</param>
    public AchievementsViewModel(AppSession session, Texts texts, Action back)
    {
        (_session, _texts) = (session, texts);
        BackCommand = new Command(back);
        RetryCommand = new AsyncCommand(session.Library.RefreshAsync);
        States = [.. Enum.GetValues<MedalShow>().Select(show => new MedalShowOption(show, Choose))];
        _selected = Option(Everything);
        session.Library.Changed += Refresh;
        texts.PropertyChanged += Translate;
        Refresh();
    }

    public Command BackCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public bool HasData => _session.Library.Library is not null;

    public bool IsLoading => !HasData && (_session.Library.IsReading || _session.Library.Failure is null);

    public bool IsFailed => !HasData && !IsLoading;

    /// <summary>How old what is shown is, when it is not from now.</summary>
    public string NoteText { get; private set; } = string.Empty;

    public bool HasNote => NoteText.Length > 0;

    public string Summary { get; private set; } = string.Empty;

    public bool HasSummary => Summary.Length > 0;

    public bool IsNothingEarned { get; private set; }

    public ObservableCollection<MedalRow> Closest { get; } = [];

    public bool HasClosest => Closest.Count > 0;

    /// <summary>What explains the groups of the closest ones.</summary>
    public IReadOnlyList<string> ClosestHints { get; private set; } = [];

    public ObservableCollection<MedalRow> General { get; } = [];

    /// <summary>The last achievements earned in any game.</summary>
    public IReadOnlyList<AchievementRow> Recent { get; private set; } = [];

    public bool IsNoRecent => _session.Library.Library?.Recent is { Count: 0 };

    public bool IsRecentMissing => _session.Library.Library is { Recent: null };

    public bool IsGeneralMissing { get; private set; }

    public ObservableCollection<MedalGroupOption> GroupOptions { get; } = [];

    public MedalGroupOption SelectedGroup
    {
        get => _selected;
        set
        {
            // The list forgets the selection while its items change.
            if (value is not null && Set(ref _selected, value))
            {
                Refresh();
            }
        }
    }

    public IReadOnlyList<MedalShowOption> States { get; }

    public ObservableCollection<MedalGroupRows> Groups { get; } = [];

    public bool IsNoneInFilter => HasData && Groups.Count == 0;

    public void Forget()
    {
        _session.Library.Changed -= Refresh;
        _texts.PropertyChanged -= Translate;
    }

    private void Translate(object? sender, PropertyChangedEventArgs change) => Refresh();

    private void Choose(MedalShow show)
    {
        _show = show;
        foreach (var option in States)
        {
            option.IsChosen = option.Show == show;
        }

        Refresh();
    }

    private MedalGroupOption Option(string id)
    {
        if (!_options.TryGetValue(id, out var option))
        {
            _options[id] = option = new MedalGroupOption(id);
        }

        option.Name = id == Everything ? _texts[TextKey.MedalShowAll] : Medals.GroupName(_texts, id);
        return option;
    }

    private static MedalRow Row(Dictionary<string, MedalRow> rows, string id) =>
        rows.TryGetValue(id, out var row) ? row : rows[id] = new MedalRow(id);

    private void Refresh()
    {
        var library = _session.Library.Library;
        var medals = library?.Medals.DistinctBy(medal => medal.Id).ToList() ?? [];
        var general = library?.General.DistinctBy(found => found.Id).ToList() ?? [];

        NoteText = library is null || _session.Library.Failure is not { } failure ? string.Empty
            : _texts.With(
                _session.IsWaking ? TextKey.WakingMedalFrom
                    : failure == ApiFailure.Offline ? TextKey.MedalOffline : TextKey.MedalStale,
                _texts.MomentInline(TimeZoneInfo.ConvertTime(library.ReadAt, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow()));
        var earned = medals.Count(medal => medal.Tier > 0);
        Summary = earned > 0 ? _texts.With(TextKey.MedalEarned, earned, medals.Count) : string.Empty;
        IsNothingEarned = library is not null && earned == 0;
        IsGeneralMissing = library is not null && general.Count == 0;

        foreach (var medal in medals)
        {
            Row(_medals, medal.Id).Show(_texts, medal);
        }

        foreach (var found in general)
        {
            Row(_general, found.Id).Show(_texts, found);
        }

        ShowRecent(library?.Recent);
        var closest = Medals.Closest(medals);
        Closest.SyncTo([.. closest.Select(medal => _medals[medal.Id])]);
        ClosestHints =
        [
            .. new[] { "dedication", "acclaimed" }.Where(id => closest.Any(medal => medal.Group == id))
                .Select(id => $"{Medals.GroupName(_texts, id)}: {Hint(id)}"),
        ];
        General.SyncTo([.. general.Select(found => _general[found.Id])]);

        var present = Medals.AllGroups.Where(id => medals.Any(medal => Medals.GroupOf(medal) == id)).ToList();
        GroupOptions.SyncTo([Option(Everything), .. present.Select(Option)]);
        if (library is not null && !GroupOptions.Contains(_selected))
        {
            _selected = Option(Everything);
        }

        var inGroup = medals.Where(medal => _selected.Id == Everything || Medals.GroupOf(medal) == _selected.Id).ToList();
        foreach (var option in States)
        {
            var key = option.Show switch
            {
                MedalShow.Earned => TextKey.MedalShowEarned,
                MedalShow.Missing => TextKey.MedalShowMissing,
                _ => TextKey.MedalShowAll,
            };
            option.Text = $"{_texts[key]} {inGroup.Count(medal => Matches(medal, option.Show))}";
        }

        var groups = new List<MedalGroupRows>();
        foreach (var id in present)
        {
            var shown = inGroup.Where(medal => Medals.GroupOf(medal) == id && Matches(medal, _show)).ToList();
            if (shown.Count == 0)
            {
                continue;
            }

            if (!_groups.TryGetValue(id, out var group))
            {
                _groups[id] = group = new MedalGroupRows(id);
            }

            (group.Name, group.Hint) = (Medals.GroupName(_texts, id), Hint(id));
            group.Medals.SyncTo([.. shown.Select(medal => _medals[medal.Id])]);
            groups.Add(group);
        }

        Groups.SyncTo(groups);
        RaiseAll();
    }

    // Made again only when what they say changed, so that the focus stays.
    private void ShowRecent(IReadOnlyList<SiteRecentAchievement>? recent)
    {
        if (_made != (recent, _texts.Language))
        {
            _made = (recent, _texts.Language);
            Recent =
            [
                .. (recent ?? []).Select(found => AchievementRow.Of(
                    _texts, _session.Clock.LocalTimeZone, found.Achievement, Icon(found.Achievement.Steam?.IconUrl)) with
                {
                    GameTitle = found.GameTitle,
                }),
            ];
        }

        // An image that did not come is asked again after another reading.
        if (_reads != _session.Library.Reads)
        {
            _reads = _session.Library.Reads;
            foreach (var icon in _icons.Values)
            {
                icon.Retry();
            }
        }
    }

    private CoverViewModel Icon(string? url) => url is null ? new CoverViewModel(bring: null)
        : _icons.TryGetValue(url, out var icon) ? icon
        : _icons[url] = new CoverViewModel(() => _session.GetIconAsync(url));

    private static bool Matches(SiteMedal medal, MedalShow show) => show switch
    {
        MedalShow.Earned => medal.Tier > 0,
        MedalShow.Missing => medal.Tier == 0,
        _ => true,
    };

    private string? Hint(string group) => group switch
    {
        "dedication" => _texts[TextKey.MedalDedicationHint],
        "acclaimed" => _texts[TextKey.MedalAcclaimedHint],
        _ => null,
    };
}
