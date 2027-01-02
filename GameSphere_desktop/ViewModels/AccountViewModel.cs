using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>The account at the top: initials, level and its menu.</summary>
public sealed class AccountViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;

    /// <param name="unlink">Asks whether to unlink this PC.</param>
    /// <param name="contact">Shows the page to write to the site.</param>
    public AccountViewModel(AppSession session, Texts texts, Announcer announcer, Action unlink, Action contact)
    {
        (_session, _texts) = (session, texts);
        ProfileCommand = new AsyncCommand(async () =>
        {
            if (!await session.OpenProfileAsync())
            {
                announcer.Say(texts.With(TextKey.BrowserFailed, $"{session.Settings.Address}/profile"));
            }
        });
        UnlinkCommand = new Command(unlink);
        ContactCommand = new Command(contact);
        session.Library.Changed += RaiseAll;
        texts.PropertyChanged += (_, _) => RaiseAll();
    }

    public AsyncCommand ProfileCommand { get; }

    public Command UnlinkCommand { get; }

    public Command ContactCommand { get; }

    private SiteAccount? Person => _session.Library.Library?.Account;

    private SiteProgress? Progress => _session.Library.Library?.Progress;

    public bool HasData => Progress is not null;

    public string Name => Person is { } person ? $"{person.FirstName} {person.LastName}".Trim() : _texts[TextKey.Account];

    public string Initials => Person is { } person ? Initial(person.FirstName) + Initial(person.LastName) : string.Empty;

    public string Level => Progress is { } progress ? _texts.With(TextKey.LevelNumber, progress.Level) : _texts[TextKey.Account];

    public double Ratio => Progress is { XpForNextLevel: > 0 } progress
        ? Math.Min(1, (double)progress.XpInLevel / progress.XpForNextLevel)
        : 0;

    public string Xp => Progress is { } progress
        ? _texts.With(TextKey.XpOfNext, Number(progress.XpInLevel), Number(progress.XpForNextLevel))
        : string.Empty;

    public string Label => Progress is { } progress
        ? _texts.With(TextKey.AccountOf, Name, progress.Level, Number(progress.XpInLevel), Number(progress.XpForNextLevel))
        : _texts[TextKey.Account];

    public bool IsOld => _session.Library is { Library: not null, Failure: { } failure }
        && (failure == ApiFailure.Offline || _session.IsWaking);

    public string OldText => IsOld
        ? _texts.With(_session.IsWaking ? TextKey.WakingLevelFrom : TextKey.LevelFrom, _texts.Moment(
            TimeZoneInfo.ConvertTime(_session.Library.Library!.ReadAt, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow()))
        : string.Empty;

    private static string Initial(string? name) =>
        string.IsNullOrEmpty(name) ? string.Empty : System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant();

    private string Number(long value) => value.ToString("N0", _texts.Culture);
}
