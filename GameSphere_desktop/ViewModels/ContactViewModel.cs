using System.Globalization;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A message to who runs the site, with the rules of the site.</summary>
public sealed class ContactViewModel : ObservableObject
{
    private const int MinLength = 10;
    private const int MaxLength = 2000;
    private readonly AppSession _session;
    private readonly Texts _texts;
    private FilterOption _subject;
    private FilterOption? _game;
    private FilterOption? _version;
    private IReadOnlyList<ServerSave>? _saves;
    private bool _haveSavesFailed;
    private string _message = string.Empty;
    private bool _includeSave;
    private bool _isSending;
    private Func<string>? _error;
    private Func<string>? _gameError;
    private Func<string>? _messageError;
    private int _opening;

    /// <param name="back">Goes to the library.</param>
    public ContactViewModel(AppSession session, Texts texts, Action back)
    {
        (_session, _texts) = (session, texts);
        Subjects =
        [
            new(nameof(ContactSubject.Save), () => texts[TextKey.ContactSubjectSave]),
            new(nameof(ContactSubject.Bug), () => texts[TextKey.ContactSubjectBug]),
            new(nameof(ContactSubject.Suggestion), () => texts[TextKey.ContactSubjectSuggestion]),
        ];
        _subject = Subjects[0];
        BackCommand = new Command(back);
        SendCommand = new AsyncCommand(() => SendAsync(_includeSave), () => CanSend);
        SendWithoutCommand = new AsyncCommand(() =>
        {
            IncludeSave = false;
            return SendAsync(includeSave: false);
        });
        AnotherCommand = new Command(() =>
        {
            IsSent = false;
            RaiseState();
        });
        RetrySavesCommand = new AsyncCommand(ReadSavesAsync);
        session.Library.Changed += RaiseState;
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var option in Subjects.Concat(Versions))
            {
                option.Refresh();
            }

            RaiseState();
        };
    }

    public Command BackCommand { get; }

    public AsyncCommand SendCommand { get; }

    public AsyncCommand SendWithoutCommand { get; }

    public Command AnotherCommand { get; }

    public AsyncCommand RetrySavesCommand { get; }

    public bool IsSent { get; private set; }

    public bool ShowsForm => !IsSent;

    public bool IsIdle => !_isSending;

    public IReadOnlyList<FilterOption> Subjects { get; }

    public FilterOption Subject
    {
        get => _subject;
        set
        {
            // A list forgets what was selected while it is drawn again.
            if (value is not null && Set(ref _subject, value))
            {
                Forget();
            }
        }
    }

    public bool IsAboutSave => _subject == Subjects[0];

    public IReadOnlyList<FilterOption> Games { get; private set; } = [];

    public FilterOption? Game
    {
        get => _game;
        set
        {
            if (value is not null && Set(ref _game, value))
            {
                _gameError = null;
                Forget();
                _ = ReadSavesAsync();
            }
        }
    }

    public IReadOnlyList<FilterOption> Versions { get; private set; } = [];

    public FilterOption? Version
    {
        get => _version;
        set
        {
            if (value is not null && Set(ref _version, value))
            {
                Forget();
            }
        }
    }

    public bool IsReadingSaves => _game is not null && _saves is null && !_haveSavesFailed;

    public bool ShowsVersions => IsAboutSave && Versions.Count > 0;

    public bool HaveSavesFailed => IsAboutSave && _haveSavesFailed;

    private int? SaveId => IsAboutSave && int.TryParse(_version?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        ? id
        : null;

    public bool ShowsAttach => SaveId is not null;

    public bool IncludeSave
    {
        get => _includeSave;
        set => Set(ref _includeSave, value);
    }

    public string Message
    {
        get => _message;
        set
        {
            if (Set(ref _message, value ?? string.Empty) && _messageError is not null)
            {
                _messageError = null;
                RaiseState();
            }
        }
    }

    public int Limit => MaxLength;

    /// <summary>A message written and not sent.</summary>
    public bool HasUnsavedText => ShowsForm && _message.Trim().Length > 0;

    public string OfflineText => _texts[_session.IsWaking ? TextKey.WakingLong : TextKey.ContactOffline];

    public bool IsOffline => _session.Library.Failure == ApiFailure.Offline;

    public bool IsTooLarge { get; private set; }

    public string? Error => _error?.Invoke();

    public bool HasError => _error is not null;

    public string? GameError => _gameError?.Invoke();

    public bool HasGameError => IsAboutSave && _gameError is not null;

    public string? MessageError => _messageError?.Invoke();

    public bool HasMessageError => _messageError is not null;

    public string SendText => _texts[_isSending ? TextKey.ContactSending : TextKey.ContactSend];

    // Before the versions arrive, the one that the person means would be left out.
    private bool CanSend => !_isSending && !IsOffline && !(IsAboutSave && IsReadingSaves);

    /// <summary>An empty message.</summary>
    public void Open()
    {
        _opening++;
        (_subject, _game, _version, _saves, _haveSavesFailed, Versions) = (Subjects[0], null, null, null, false, []);
        (_message, _includeSave, _isSending, IsSent, IsTooLarge, _error, _gameError, _messageError) =
            (string.Empty, false, false, false, false, null, null, null);
        var byName = StringComparer.Create(_texts.Culture, ignoreCase: true);
        Games =
        [
            .. (_session.Library.Library?.Games ?? []).OrderBy(game => game.Title, byName)
                .Select(game => new FilterOption(game.Id.ToString(CultureInfo.InvariantCulture), () => game.Title)),
        ];
        RaiseState();
    }

    private void RaiseState()
    {
        RaiseAll();
        SendCommand.Refresh();
    }

    // The permission is for one choice, and what was said of an old one says nothing about a new one.
    private void Forget()
    {
        (_includeSave, IsTooLarge, _error) = (false, false, null);
        RaiseState();
    }

    private async Task ReadSavesAsync()
    {
        if (_game is not { } game)
        {
            return;
        }

        var (opening, gameId) = (_opening, int.Parse(game.Value, CultureInfo.InvariantCulture));
        (_saves, _haveSavesFailed, _version, Versions) = (null, false, null, []);
        RaiseState();
        var saves = await _session.Changes.ReadAsync((site, token) => site.SavesAsync(gameId, token));
        if (opening != _opening || _game != game)
        {
            return;
        }

        (_saves, _haveSavesFailed) = (saves, saves is null);
        if (saves is { Count: > 0 })
        {
            Versions =
            [
                .. saves.Select((save, index) => new FilterOption(
                    save.Id.ToString(CultureInfo.InvariantCulture),
                    () => index == 0
                        ? _texts[TextKey.ContactNewest]
                        : $"v{save.Version}, {_texts.Date(TimeZoneInfo.ConvertTime(save.UploadedAt, _session.Clock.LocalTimeZone))}")),
                new FilterOption(string.Empty, () => _texts[TextKey.ContactNoVersion]),
            ];
            _version = Versions[0];
        }

        RaiseState();
    }

    private async Task SendAsync(bool includeSave)
    {
        if (!CanSend)
        {
            return;
        }

        var message = _message.Trim();
        _gameError = IsAboutSave && _game is null ? () => _texts[TextKey.ContactChooseGame] : null;
        _messageError = message.Length is < MinLength or > MaxLength ? () => _texts[TextKey.ContactMessageInvalid] : null;
        (IsTooLarge, _error) = (false, null);
        if (_gameError is not null || _messageError is not null)
        {
            RaiseState();
            return;
        }

        var saveId = SaveId;
        var sent = new ContactMessage(
            Enum.Parse<ContactSubject>(_subject.Value),
            IsAboutSave ? int.Parse(_game!.Value, CultureInfo.InvariantCulture) : null,
            saveId, message, saveId is not null && includeSave);
        var opening = _opening;
        _isSending = true;
        RaiseState();
        var outcome = await _session.Account.RunAsync(async (site, token) =>
        {
            await site.SendContactAsync(sent, token);
            return true;
        });
        if (outcome is null || opening != _opening)
        {
            return;
        }

        _isSending = false;
        if (outcome.Failure is { } failure)
        {
            IsTooLarge = failure.Code == "contact_save_too_large";
            var key = Why(failure);
            _error = () => _texts[key];
        }
        else
        {
            (IsSent, _message, _includeSave) = (true, string.Empty, false);
        }

        RaiseState();
    }

    // Only some refusals are certainly from before the email. After anything else it may have left.
    private static TextKey Why(ApiException failure) => failure.Code switch
    {
        "contact_save_too_large" => TextKey.ContactTooLarge,
        "contact_daily_limit" => TextKey.ContactDailyLimit,
        "contact_busy" => TextKey.ContactBusy,
        "contact_unavailable" => TextKey.ContactUnavailable,
        "contact_unconfirmed" => TextKey.ContactUnconfirmed,
        _ when failure.Kind == ApiFailure.Limited => TextKey.TooManyBody,
        _ when failure.NeverSent || failure.Status is 400 or 401 or 403 or 404 or 413 => TextKey.ContactNotSent,
        _ => TextKey.ContactUnconfirmed,
    };
}
