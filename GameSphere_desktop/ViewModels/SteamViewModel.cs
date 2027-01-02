using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>The Steam account: how it is, and what can be done with it here. It is linked and unlinked on the site.</summary>
public sealed class SteamViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private SiteSteam? _steam;
    private ApiFailure? _failure;
    private bool _isUpdating;
    private int _opening;

    /// <param name="back">Goes to the preferences.</param>
    /// <param name="import">Shows the games of the account.</param>
    public SteamViewModel(AppSession session, Texts texts, Announcer announcer, Action back, Action import)
    {
        (_session, _texts) = (session, texts);
        BackCommand = new Command(back);
        ImportCommand = new Command(import);
        RetryCommand = new AsyncCommand(async () =>
        {
            await session.Library.RefreshAsync();
            await OpenAsync();
        });
        SiteCommand = new AsyncCommand(async () =>
        {
            if (!await session.OpenProfileAsync())
            {
                announcer.Say(texts.With(TextKey.BrowserFailed, $"{session.Settings.Address}/profile"));
            }
        });
        UpdateCommand = new AsyncCommand(async () =>
        {
            _isUpdating = true;
            RaiseAll();
            var reading = await session.Stores.ReadSteamNowAsync();
            var opening = _opening;
            // The site says if the account is still linked, and how many games wait.
            var outcome = await session.Account.RunAsync((site, token) => site.SteamAsync(token));
            _isUpdating = false;
            if (opening == _opening && outcome?.Answer is { } steam)
            {
                _steam = steam;
            }

            if (outcome is not null && reading == SteamReading.Read)
            {
                announcer.Say(texts[TextKey.HoursUpdated]);
            }

            RaiseAll();
        });
        session.Library.Changed += RaiseAll;
        session.Stores.Changed += RaiseAll;
        texts.PropertyChanged += (_, _) => RaiseAll();
    }

    public Command BackCommand { get; }

    public Command ImportCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand SiteCommand { get; }

    public AsyncCommand UpdateCommand { get; }

    private bool IsOffline => _session.Library.Failure == ApiFailure.Offline;

    public bool IsLoading => _steam is null && _failure is null;

    public bool HasFailed => _failure is not null;

    public string FailedBody => _texts[_session.IsWaking ? TextKey.WakingLong : _failure == ApiFailure.Offline ? TextKey.SteamStatusOffline : TextKey.SteamNoStatus];

    public bool IsNotAvailable => _steam is { IsAvailable: false };

    public bool IsNotLinked => _steam is { IsAvailable: true, IsLinked: false };

    public bool IsLinked => _steam is { IsAvailable: true, IsLinked: true };

    private SteamReading Reading => _session.Stores.State.Steam;

    public bool IsWarn => !_isUpdating
        && (IsOffline || Reading is SteamReading.Private or SteamReading.Unavailable or SteamReading.Offline);

    public string Status
    {
        get
        {
            if (_isUpdating)
            {
                return _texts[TextKey.StoreReading];
            }

            var read = _session.Stores.State.SteamReadAt is { } here && !(_steam?.SyncedAt > here) ? here : _steam?.SyncedAt;
            return IsOffline || Reading == SteamReading.Offline
                    ? Since(read, _session.IsWaking ? TextKey.WakingStoreFrom : TextKey.StoreOffline,
                        _session.IsWaking ? TextKey.WakingLong : TextKey.StoreOfflineNever)
                : _session.Stores.IsSteamLimited ? _texts[TextKey.TooManyBody]
                : Reading == SteamReading.Private ? _texts[TextKey.SteamPrivate]
                : Reading == SteamReading.Unavailable ? Since(read, TextKey.SteamUnavailable, TextKey.SteamUnavailableNever)
                : Since(read, TextKey.SteamReadAt, TextKey.StoreNotRead);
        }
    }

    public string UpdateText => _texts[_isUpdating ? TextKey.UpdatingHours : TextKey.UpdateNow];

    public bool CanUpdate => !_isUpdating && !IsOffline;

    public bool ShowsGames => IsLinked && Reading != SteamReading.Private;

    public bool CanImport => CanUpdate;

    public string Games
    {
        get
        {
            var withHours = _session.Library.Library?.Games.Count(game =>
                game.PlayTime.Sources.Any(source => source.Source == SitePlayTimeSource.Steam)) ?? 0;
            var said = _texts.Count(withHours, TextKey.SteamHoursGamesOne, TextKey.SteamHoursGamesMany);
            return _steam is { PendingGames: > 0 and var pending }
                ? said + " " + _texts.Count(pending, TextKey.SteamPendingOne, TextKey.SteamPendingMany)
                : said;
        }
    }

    /// <summary>Asks the site how the account is.</summary>
    public async Task OpenAsync()
    {
        var opening = ++_opening;
        (_steam, _failure, _isUpdating) = (null, null, false);
        RaiseAll();
        var outcome = await _session.Account.RunAsync((site, token) => site.SteamAsync(token));
        if (outcome is null || opening != _opening)
        {
            return;
        }

        (_steam, _failure) = (outcome.Answer, outcome.Failure?.Kind);
        RaiseAll();
    }

    /// <summary>Reads the status again, keeping what is shown: the account can have been linked on the site.</summary>
    public async Task ReadQuietlyAsync()
    {
        var opening = _opening;
        var outcome = await _session.Account.RunAsync((site, token) => site.SteamAsync(token));
        if (outcome?.Answer is { } steam && opening == _opening && steam != _steam)
        {
            (_steam, _failure) = (steam, null);
            RaiseAll();
        }
    }

    private string Since(DateTimeOffset? read, TextKey since, TextKey never) => read is { } time
        ? _texts.With(since, _texts.MomentInline(TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow()))
        : _texts[never];
}
