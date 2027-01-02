using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A PC linked to the account.</summary>
public sealed record PcRow(string Name, string Detail, bool IsThis);

/// <summary>Every PC linked to the account. This one can be unlinked here, and the others only on the site.</summary>
public sealed class PcsViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private IReadOnlyList<SitePc>? _pcs;
    private int _current;
    private ApiFailure? _failure;
    private int _opening;

    /// <param name="back">Goes to the preferences.</param>
    /// <param name="unlink">Asks whether to unlink this PC.</param>
    public PcsViewModel(AppSession session, Texts texts, Announcer announcer, Action back, Action unlink)
    {
        (_session, _texts) = (session, texts);
        BackCommand = new Command(back);
        UnlinkCommand = new Command(unlink);
        RetryCommand = new AsyncCommand(OpenAsync);
        SiteCommand = new AsyncCommand(async () =>
        {
            if (!await session.OpenProfileAsync())
            {
                announcer.Say(texts.With(TextKey.BrowserFailed, $"{session.Settings.Address}/profile"));
            }
        });
        texts.PropertyChanged += (_, _) => Show();
    }

    public Command BackCommand { get; }

    public Command UnlinkCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand SiteCommand { get; }

    public IReadOnlyList<PcRow> Rows { get; private set; } = [];

    public bool IsLoading => _pcs is null && _failure is null;

    public bool HasFailed => _failure is not null;

    public string FailedBody => _texts[_session.IsWaking ? TextKey.WakingLong : _failure == ApiFailure.Offline ? TextKey.PcsOffline : TextKey.PcsFailed];

    public bool ShowsList => _pcs is not null;

    public bool IsOnlyThis => ShowsList && Rows.All(row => row.IsThis);

    public bool HasOthers => ShowsList && !IsOnlyThis;

    public async Task OpenAsync()
    {
        var opening = ++_opening;
        (_pcs, _failure) = (null, null);
        Show();
        var outcome = await _session.Account.RunAsync(async (site, token) =>
            (Current: (await site.CheckAsync(token)).Id, Pcs: await site.PcsAsync(token)));
        if (outcome is null || opening != _opening)
        {
            return;
        }

        if (outcome.Failure is { } failure)
        {
            _failure = failure.Kind;
        }
        else
        {
            (_current, _pcs) = outcome.Answer;
        }

        Show();
    }

    private void Show()
    {
        Rows =
        [
            .. (_pcs ?? []).OrderByDescending(pc => pc.Id == _current).ThenByDescending(pc => pc.LastUsedAt).Select(pc =>
            {
                var isThis = pc.Id == _current;
                var platform = pc.Platform switch { "linux" => "Linux", "windows" => "Windows", _ => pc.Platform };
                var used = isThis
                    ? _texts[TextKey.PcInUse]
                    : _texts.With(TextKey.PcLastUsed, _texts.Age(
                        TimeZoneInfo.ConvertTime(pc.LastUsedAt, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow()));
                var name = pc.Name.Length == 0 ? _texts[TextKey.PcUnnamed] : pc.Name;
                return new PcRow(isThis ? _texts.With(TextKey.PcThis, name) : name, $"{platform}. {used}", isThis);
            }),
        ];
        RaiseAll();
    }
}
