using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

public enum LinkStep
{
    Start,
    Asking,
    /// <summary>The code is on the screen.</summary>
    Waiting,
    Linked,
    NoLongerValid,
    Expired,
    /// <summary>The account has all the PCs it can have.</summary>
    AccountFull,
    KeyNotSaved,
    KeyUnreadable,
    Offline,
    TooManyRequests,
    ServerFailed,
    Rejected,
}

/// <summary>Links this PC to an account. The first screen of the app.</summary>
public sealed class LinkViewModel : ObservableObject
{
    public const int MaxNameLength = 60;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly IErrorLog _log;
    private readonly Action _openApp;
    private LinkStep _step;
    private string _pcName;
    private string? _pcNameError;
    private PairingCode? _code;
    private bool _wasLost;
    private bool _isEditingAddress;
    private string _addressDraft = string.Empty;
    private string? _addressError;
    private CancellationTokenSource? _pairing;
    // While the screen says that the server wakes: what it says if it does not, and whether to ask again if it does.
    private (LinkStep Otherwise, bool AsksAgain)? _waking;

    public LinkViewModel(
        AppSession session, Texts texts, IDesktop desktop, Announcer announcer, IErrorLog log, string pcName, Action findGames, Action openApp)
    {
        (_session, _texts, _desktop, _announcer, _log) = (session, texts, desktop, announcer, log);
        _openApp = openApp;
        Language = new LanguageViewModel(session, texts);
        _pcName = pcName.Length > MaxNameLength ? pcName[..MaxNameLength] : pcName;
        LinkCommand = new AsyncCommand(LinkAsync);
        CancelCommand = new Command(Cancel);
        BackCommand = new Command(() => Step = LinkStep.Start);
        OpenPageCommand = new AsyncCommand(OpenPageAsync);
        CopyCodeCommand = new AsyncCommand(CopyCodeAsync);
        OpenSiteCommand = new AsyncCommand(async () => await _session.OpenSiteAsync());
        ReadKeyCommand = new AsyncCommand(ReadKeyAsync);
        EditAddressCommand = new Command(EditAddress);
        SaveAddressCommand = new AsyncCommand(SaveAddressAsync);
        CancelAddressCommand = new Command(() => IsEditingAddress = false);
        FindGamesCommand = new Command(findGames);
        NotNowCommand = new Command(openApp);
        session.Changed += RaiseAll;
        session.WakeEnded += EndWaking;
        texts.PropertyChanged += (_, _) => RaiseAll();
    }

    public LanguageViewModel Language { get; }

    /// <summary>The version of the app, whose note also shows here.</summary>
    public UpdateViewModel? Updates { get; set; }

    public AsyncCommand LinkCommand { get; }

    public Command CancelCommand { get; }

    public Command BackCommand { get; }

    public AsyncCommand OpenPageCommand { get; }

    public AsyncCommand CopyCodeCommand { get; }

    public AsyncCommand OpenSiteCommand { get; }

    public AsyncCommand ReadKeyCommand { get; }

    public Command EditAddressCommand { get; }

    public AsyncCommand SaveAddressCommand { get; }

    public Command CancelAddressCommand { get; }

    public Command FindGamesCommand { get; }

    public Command NotNowCommand { get; }

    public LinkStep Step
    {
        get => _step;
        private set
        {
            _step = value;
            _waking = null;
            RaiseAll();
        }
    }

    public string PcName
    {
        get => _pcName;
        set
        {
            if (Set(ref _pcName, value))
            {
                PcNameError = null;
            }
        }
    }

    public string? PcNameError
    {
        get => _pcNameError;
        private set => Set(ref _pcNameError, value);
    }

    /// <summary>What the person compares with the site.</summary>
    public string? Code => _code?.Code;

    public string Address => _session.Settings.Address.ToString();

    public bool IsEditingAddress
    {
        get => _isEditingAddress;
        private set => Set(ref _isEditingAddress, value);
    }

    public string AddressDraft
    {
        get => _addressDraft;
        set
        {
            if (Set(ref _addressDraft, value))
            {
                AddressError = null;
            }
        }
    }

    public string? AddressError
    {
        get => _addressError;
        private set => Set(ref _addressError, value);
    }

    /// <summary>The PC was linked, and the site no longer accepts it.</summary>
    public bool IsLost => Step == LinkStep.Start && _wasLost;

    public bool IsStart => Step == LinkStep.Start;

    public bool IsAsking => Step == LinkStep.Asking;

    public bool IsWaiting => Step == LinkStep.Waiting;

    public bool IsLinked => Step == LinkStep.Linked;

    public bool IsOffline => Step == LinkStep.Offline;

    public bool IsAccountFull => Step == LinkStep.AccountFull;

    public bool IsKeyUnreadable => Step == LinkStep.KeyUnreadable;

    public bool IsExpired => Step == LinkStep.Expired;

    /// <summary>The site said no.</summary>
    public bool IsRefused => Step is LinkStep.NoLongerValid or LinkStep.AccountFull;

    public bool IsKeyProblem => Step is LinkStep.KeyNotSaved or LinkStep.KeyUnreadable;

    /// <summary>The code could not be asked for.</summary>
    public bool IsFailure => Step is LinkStep.Offline or LinkStep.TooManyRequests or LinkStep.ServerFailed or LinkStep.Rejected;

    /// <summary>The name and the address can be changed.</summary>
    public bool CanGoBack => NeedsAnotherCode || IsFailure || Step == LinkStep.KeyNotSaved;

    /// <summary>Only another code helps.</summary>
    public bool NeedsAnotherCode => Step is LinkStep.NoLongerValid or LinkStep.Expired or LinkStep.AccountFull;

    /// <summary>The same can be tried again.</summary>
    public bool CanTryAgain => Step is LinkStep.Offline or LinkStep.TooManyRequests or LinkStep.ServerFailed or LinkStep.KeyNotSaved;

    public string Title => _texts[Words().Title];

    public string Body => Step == LinkStep.Waiting && _session.BrowserFailed
        ? _texts.With(TextKey.WaitBodyNoBrowser, $"{Address}/profile/pc")
        : _texts[Words().Body];

    /// <summary>Goes back to the beginning.</summary>
    public void Restart(LinkStep step, bool wasLost)
    {
        _pairing?.Cancel();
        _code = null;
        _wasLost = wasLost;
        IsEditingAddress = false;
        Step = step;
    }

    private (TextKey Title, TextKey Body) Words() => Step switch
    {
        LinkStep.Asking => (TextKey.AskingTitle, TextKey.AskingBody),
        LinkStep.Waiting => (TextKey.WaitTitle, TextKey.WaitBody),
        LinkStep.Linked => (TextKey.LinkedTitle, TextKey.LinkedBody),
        LinkStep.NoLongerValid => (TextKey.NoLongerValidTitle, TextKey.NoLongerValidBody),
        LinkStep.Expired => (TextKey.ExpiredTitle, TextKey.ExpiredBody),
        LinkStep.AccountFull => (TextKey.LimitTitle, TextKey.LimitBody),
        LinkStep.KeyNotSaved => (TextKey.KeyNotSavedTitle, TextKey.KeyNotSavedBody),
        LinkStep.KeyUnreadable => (TextKey.KeyUnreadableTitle, TextKey.KeyUnreadableBody),
        LinkStep.Offline when _session.IsWaking => (TextKey.Waking, TextKey.WakingBody),
        LinkStep.Offline => (TextKey.OfflineTitle, TextKey.OfflineBody),
        LinkStep.TooManyRequests => (TextKey.TooManyTitle, TextKey.TooManyBody),
        LinkStep.ServerFailed => (TextKey.ServerTitle, TextKey.ServerBody),
        LinkStep.Rejected => (TextKey.RejectedTitle, TextKey.RejectedBody),
        _ => (TextKey.LinkTitle, TextKey.LinkBody),
    };

    private Task LinkAsync() => LinkAsync(isAgain: false);

    private async Task LinkAsync(bool isAgain)
    {
        PcName = PcName.Trim();
        if (PcName.Length == 0)
        {
            PcNameError = _texts[TextKey.PcNameMissing];
            return;
        }

        IsEditingAddress = false;
        using var stop = new CancellationTokenSource();
        _pairing = stop;
        Step = LinkStep.Asking;
        try
        {
            var outcome = await _session.PairAsync(PcName, code => Show(code, stop), stop.Token);
            Step = outcome switch
            {
                PairingOutcome.Linked => LinkStep.Linked,
                PairingOutcome.Expired => LinkStep.Expired,
                PairingOutcome.Limited => LinkStep.AccountFull,
                PairingOutcome.KeyNotSaved => LinkStep.KeyNotSaved,
                _ => LinkStep.NoLongerValid,
            };
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Who cancelled already chose the next screen.
        }
        catch (ApiException exception)
        {
            _log.Write("Link.Code", exception);
            var failed = exception.Kind switch
            {
                ApiFailure.Offline => LinkStep.Offline,
                ApiFailure.Limited => LinkStep.TooManyRequests,
                ApiFailure.Rejected => LinkStep.Rejected,
                _ => LinkStep.ServerFailed,
            };
            if (_session.IsWaking && GameSphereApi.FoundNoServer(exception))
            {
                Step = LinkStep.Offline;
                _waking = (failed, !isAgain);
            }
            else
            {
                Step = failed;
            }
        }
        finally
        {
            _code = null;
            _pairing = null;
        }
    }

    private void EndWaking(bool answered)
    {
        if (_waking is not { } waking)
        {
            return;
        }

        _waking = null;
        if (answered && waking.AsksAgain)
        {
            // The person had already pressed the button.
            _ = LinkAsync(isAgain: true);
        }
        else
        {
            Step = waking.Otherwise;
        }
    }

    private void Show(PairingCode code, CancellationTokenSource pairing)
    {
        if (_pairing == pairing && !pairing.IsCancellationRequested)
        {
            _code = code;
            Step = LinkStep.Waiting;
        }
    }

    private void Cancel()
    {
        _pairing?.Cancel();
        Step = LinkStep.Start;
    }

    private async Task OpenPageAsync()
    {
        if (_code is not { } code)
        {
            return;
        }

        try
        {
            await _desktop.OpenAsync(code.Page);
        }
        catch (IOException exception)
        {
            _log.Write("Link.Browser", exception);
            _announcer.Say(_texts.With(TextKey.BrowserFailed, $"{Address}/profile/pc"));
        }
    }

    private async Task CopyCodeAsync()
    {
        if (Code is { } code)
        {
            await _desktop.CopyAsync(code);
            _announcer.Say(_texts[TextKey.CodeCopied]);
        }
    }

    private async Task ReadKeyAsync() => Follow(await _session.StartAsync());

    private void EditAddress()
    {
        AddressDraft = Address;
        AddressError = null;
        IsEditingAddress = true;
    }

    private async Task SaveAddressAsync()
    {
        if (!ServerAddress.TryParse(AddressDraft, out var address))
        {
            AddressError = _texts[TextKey.AddressWrong];
            return;
        }

        var state = address.Equals(_session.Settings.Address) ? LinkState.NotLinked : await _session.ChangeAddressAsync(address);
        IsEditingAddress = false;
        if (!address.Equals(_session.Settings.Address))
        {
            // A cancelled link ended linked, and the address stayed.
            Step = LinkStep.Linked;
            return;
        }

        // The screen of a failure stays, so that trying again is one step away.
        if (state != LinkState.NotLinked)
        {
            Follow(state);
        }
    }

    private void Follow(LinkState state)
    {
        switch (state)
        {
            case LinkState.Linked:
                _openApp();
                break;
            case LinkState.KeyUnreadable:
                Step = LinkStep.KeyUnreadable;
                break;
            default:
                Step = LinkStep.Start;
                break;
        }
    }
}
