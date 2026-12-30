using GameSphere_desktop.Localization;
using GameSphere_desktop.Startup;

namespace GameSphere_desktop.ViewModels;

/// <summary>Opening with the system: what the system says, and the question that is asked once.</summary>
public sealed class StartupViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private AutostartState _state;
    private TextKey? _error;

    public StartupViewModel(AppSession session, Texts texts, Announcer announcer)
    {
        (_session, _texts, _announcer) = (session, texts, announcer);
        RetryCommand = new Command(() => Set(isOn: true));
        texts.PropertyChanged += (_, _) => RaiseAll();
        Refresh();
    }

    public Command RetryCommand { get; }

    public AutostartState State => _state;

    public bool IsBlocked => _state is AutostartState.NotInstalled or AutostartState.OtherDataFolder;

    public bool IsAvailable => !IsBlocked;

    public string BlockedText => !IsBlocked ? string.Empty
        : _texts[_state == AutostartState.NotInstalled ? TextKey.StartNotInstalled : TextKey.StartOtherData];

    public bool IsOn
    {
        get => _state == AutostartState.On;
        set
        {
            // A radio button also says when it is no longer the chosen one.
            if (value && !IsOn)
            {
                Set(isOn: true);
            }
        }
    }

    public bool IsOff
    {
        get => _state != AutostartState.On;
        set
        {
            if (value && !IsOff)
            {
                Set(isOn: false);
            }
        }
    }

    public bool IsTurnedOffOutside => _state == AutostartState.TurnedOffOutside;

    public string? Error => _error is { } error ? _texts[error] : null;

    public bool HasError => _error is not null;

    public bool CanRetry => _error == TextKey.StartRefused;

    /// <summary>Not yet asked, and it can be turned on. One turned off outside was already decided.</summary>
    public bool ShouldAsk => !_session.Settings.AutostartAsked && _state == AutostartState.Off;

    /// <summary>Reads the system again.</summary>
    public void Refresh()
    {
        try
        {
            _state = _session.Autostart.Read();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _session.Log.Write("Startup.Read", exception);
            _state = AutostartState.Off;
        }

        RaiseAll();
    }

    /// <summary>At each opening, because the package may have moved.</summary>
    public void Repair()
    {
        try
        {
            _session.Autostart.Repair();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _session.Log.Write("Startup.Repair", exception);
        }

        Refresh();
    }

    /// <summary>"Not now", or Escape, is an answer.</summary>
    public DialogViewModel Question() => new(
        () => _texts[TextKey.StartAskTitle], () => _texts[TextKey.StartAskBody], () => _texts[TextKey.StartAskYes],
        () => _texts[TextKey.NotNow], () => Task.CompletedTask)
    {
        Attempt = () =>
        {
            if (!Change(isOn: true))
            {
                return Task.FromResult<Func<string>?>(() => _texts[TextKey.StartAskFailed]);
            }

            _ = _session.SetAutostartAskedAsync();
            _announcer.Say(_texts[TextKey.StartOnSaid]);
            return Task.FromResult<Func<string>?>(null);
        },
        BusyText = () => _texts[TextKey.StartAskBusy],
        RetryText = () => _texts[TextKey.TryAgain],
        Cancelled = () =>
        {
            _ = _session.SetAutostartAskedAsync();
            _announcer.Say(_texts[TextKey.StartAskDeclined]);
        },
    };

    private void Set(bool isOn)
    {
        _error = null;
        if (Change(isOn))
        {
            _announcer.Say(_texts[isOn ? TextKey.StartOnSaid : TextKey.StartOffSaid]);
        }
        else
        {
            _error = isOn ? TextKey.StartRefused : TextKey.StartStopRefused;
        }

        // Who chose here does not need to be asked.
        if (!_session.Settings.AutostartAsked)
        {
            _ = _session.SetAutostartAskedAsync();
        }

        RaiseAll();
    }

    /// <returns>False when the system refused.</returns>
    private bool Change(bool isOn)
    {
        var isDone = true;
        try
        {
            if (isOn)
            {
                _session.Autostart.TurnOn();
            }
            else
            {
                _session.Autostart.TurnOff();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _session.Log.Write("Startup.Change", exception);
            isDone = false;
        }

        Refresh();
        return isDone;
    }
}
