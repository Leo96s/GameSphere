using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>
/// What the game page says of the selected game: its save and its last session. There is a single one, so that a change in
/// the background does not make the buttons again and lose the focus.
/// </summary>
public sealed class GameDetailViewModel : ObservableObject
{
    internal const string GameNotFound = "game_not_found";
    internal const string SessionInvalid = "session_invalid";
    private readonly AppSession _session;
    private readonly Texts _texts;
    private GameViewModel? _card;
    private CopyTarget? _copies;

    /// <param name="changeSave">Asks which file is the save of the selected game.</param>
    /// <param name="openSite">Opens the library of the site.</param>
    /// <param name="seeCopies">Shows the copies of the big save of the selected game.</param>
    public GameDetailViewModel(
        AppSession session, Texts texts, Action changeSave, Func<int?, Task> openSite, Action<CopyTarget> seeCopies)
    {
        (_session, _texts) = (session, texts);
        SeeCopiesCommand = new Command(() =>
        {
            if (_copies is { } target)
            {
                seeCopies(target);
            }
        });
        ChangeSaveCommand = new Command(changeSave);
        RefusedCommand = new AsyncCommand(async () =>
        {
            if (IsSiteRefusal)
            {
                await openSite(null);
            }
            else
            {
                changeSave();
            }
        });
    }

    public Command ChangeSaveCommand { get; }

    public Command SeeCopiesCommand { get; }

    /// <summary>Said when the chosen save is over what the site takes.</summary>
    public string? BigNote { get; private set; }

    /// <summary>The save is or was too big for the site, so there is a part for its copies.</summary>
    public bool ShowsCopies { get; private set; }

    public bool HasCopies { get; private set; }

    public string CopiesTitle { get; private set; } = string.Empty;

    public CopyLine CopiesStatus { get; private set; } = new(string.Empty);

    public AsyncCommand RefusedCommand { get; }

    public string Line { get; private set; } = string.Empty;

    public bool HasRefusal { get; private set; }

    public string RefusedTitle { get; private set; } = string.Empty;

    public string RefusedText { get; private set; } = string.Empty;

    public string? RefusedAction { get; private set; }

    private bool IsSiteRefusal { get; set; }

    public bool ShowsSave { get; private set; }

    public bool IsChecking { get; private set; }

    /// <summary>A sentence instead of the chosen file.</summary>
    public string? SaveText { get; private set; }

    /// <summary>The primary button that answers the question.</summary>
    public bool CanAnswer { get; private set; }

    /// <summary>The button that chooses when nobody knows the file.</summary>
    public bool CanChoose { get; private set; }

    public bool HasNoSaves { get; private set; }

    public bool HasFile { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string FileFolder { get; private set; } = string.Empty;

    /// <summary>Not while the game is open.</summary>
    public bool CanChange { get; private set; }

    public string? Hint { get; private set; }

    public string? Sent { get; private set; }

    public bool ShowsLastSession { get; private set; }

    public string LastSession { get; private set; } = string.Empty;

    public string? Earned { get; private set; }

    public string Xp { get; private set; } = string.Empty;

    public static bool IsRefused(LocalGame game) => game.SaveRefusal is not null || game.SessionRefusal is not null;

    public void Show(GameViewModel? card)
    {
        _card = card;
        if (card?.Game is { } game)
        {
            Read(game, card.Activity);
        }

        RaiseAll();
    }

    private void Read(LocalGame game, GameActivity activity)
    {
        var isPlaying = activity == GameActivity.Playing;
        var playing = _session.Background.Playing.FirstOrDefault(found => found.Game == game.Id);
        Line = playing is not null ? _texts.With(TextKey.PlayingLine, _texts.Duration(playing.Minutes))
            : activity == GameActivity.Queued ? _texts[TextKey.QueuedLine]
            : _card!.State;
        ReadRefusal(game, activity);

        // A game that is not in the library yet only has this once the app has followed it.
        var isKnown = game.Status == LocalGameStatus.InLibrary || game.LastSession is not null || game.SaveChoice is not null
            || activity != GameActivity.None;
        ShowsSave = isKnown;
        IsChecking = activity == GameActivity.Checking;
        var asks = !IsChecking && game.SaveQuestion is not null;
        var choice = IsChecking || asks ? null : game.SaveChoice;
        HasNoSaves = choice?.Kind == SaveChoiceKind.None;
        HasFile = choice is { Kind: SaveChoiceKind.File, Path: not null };
        CanAnswer = asks && !isPlaying;
        CanChoose = !IsChecking && !asks && choice is null && !isPlaying;
        SaveText = asks ? _texts[TextKey.AskBody]
            : IsChecking || choice is not null ? null
            : _texts[isPlaying ? TextKey.UnknownSavePlaying : TextKey.UnknownSave];
        CanChange = !isPlaying;
        FileName = HasFile ? System.IO.Path.GetFileName(choice!.Path!) : string.Empty;
        FileFolder = HasFile ? System.IO.Path.GetDirectoryName(choice!.Path!) ?? string.Empty : string.Empty;
        Hint = !HasFile ? null
            : isPlaying ? _texts[TextKey.HintPlaying]
            : _session.Background.Pending.Any(item => item.Game == game.Id && !item.IsHeld && item.Saves > 0) ? _texts[TextKey.HintQueued]
            // A save too big for the site is not refused: it is copied, and that is said apart.
            : game.SaveProblem is not (SaveFlaw.None or SaveFlaw.TooLarge) ? _texts[Why(game.SaveProblem)]
            : game.LastSession?.IsSaveUnchanged == true ? _texts[TextKey.HintUnchanged]
            : null;
        ReadCopies(game, choice?.Path);
        Sent = HasFile && game.SaveSentAt is { } sent ? _texts.With(TextKey.LastSent, Moment(sent)) : null;

        ShowsLastSession = isKnown;
        var last = game.LastSession;
        LastSession = last is null ? _texts[TextKey.NotPlayedYet] : $"{Moment(last.StartedAt)}, {_texts.Duration(last.Minutes)}";
        Earned = last is { Achievements: > 0 } ? _texts.Count(last.Achievements, TextKey.AchievementsOne, TextKey.AchievementsMany) : null;
        Xp = last is { Achievements: > 0 } ? _texts.With(TextKey.XpGained, last.Xp) : string.Empty;
    }

    private void ReadCopies(LocalGame game, string? chosen)
    {
        var size = game.Store != GameStore.Minecraft && HasFile ? SizeOf(chosen!) : null;
        // A game can have copies of more than one file: one that waits or failed is said first, then the chosen one.
        CopySubject[] all = game.Store == GameStore.Minecraft ? []
            : [.. _session.Copies.Subjects.Where(found => found.Game == game.Id && found.Kind == CopyKind.Save)];
        var key = size is null ? null : CopyRequest.SaveSubject(game.Id, chosen!);
        var subject = all.FirstOrDefault(found => found.Percent is not null)
            ?? all.FirstOrDefault(found => found.Waiting is not null)
            ?? all.FirstOrDefault(found => found.Subject == key);
        var isBig = size > SaveRules.MaxBytes;
        BigNote = isBig ? _texts.With(TextKey.BigNote, _texts.Size(size!.Value)) : null;
        ShowsCopies = isBig || all.Length > 0;
        var count = all.Sum(found => found.Copies.Count);
        HasCopies = count > 0;
        CopiesTitle = count == 0 ? _texts[TextKey.CopiesYetNone]
            : _texts.Count(count, TextKey.CopiesCountOne, TextKey.CopiesCountMany);
        subject ??= isBig ? null : all.MaxBy(found => found.Copies.FirstOrDefault()?.Copy.TakenAt);
        CopiesStatus = subject is null
            ? new CopyLine(_texts[TextKey.CopiesFirst])
            : CopyLines.Of(_texts, _session.Clock, subject, withSize: true);
        _copies = all.Length == 0 ? null : new CopyTarget(
            all[0].Subject, CopyKind.Save, game.Id, game.Title, System.IO.Path.GetFileName(all[0].From) ?? string.Empty, IsLost: false);
    }

    private static long? SizeOf(string path)
    {
        try
        {
            var file = new System.IO.FileInfo(path);
            return file.Exists ? file.Length : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private void ReadRefusal(LocalGame game, GameActivity activity)
    {
        // A question can wait for days, so refused hours are not hidden by it.
        var isAsking = activity == GameActivity.ToChoose && game.SessionRefusal == SessionInvalid;
        HasRefusal = activity == GameActivity.Refused || isAsking;
        var code = game.SessionRefusal == GameNotFound ? GameNotFound
            : isAsking ? SessionInvalid
            : game.SaveRefusal ?? game.SessionRefusal;
        var isGone = code == GameNotFound;
        var isHours = code == SessionInvalid;
        IsSiteRefusal = code == "storage_full";
        RefusedTitle = _texts[isGone ? TextKey.NothingSentTitle : isHours ? TextKey.HoursRefusedTitle : TextKey.SiteRefusedTitle];
        RefusedText = HasRefusal ? _texts[Why(code)] : string.Empty;
        RefusedAction = !HasRefusal || isGone || isHours ? null : _texts[IsSiteRefusal ? TextKey.OpenSite : TextKey.ChooseAnother];
    }

    internal static TextKey Why(SaveFlaw flaw) => flaw switch
    {
        SaveFlaw.Empty => TextKey.WhyEmpty,
        SaveFlaw.TooLarge => TextKey.WhyTooLarge,
        SaveFlaw.Type => TextKey.WhyType,
        SaveFlaw.Link => TextKey.FileIsLink,
        SaveFlaw.Changing => TextKey.FileChanging,
        _ => TextKey.FileUnreadable,
    };

    internal static TextKey Why(string? code) => code switch
    {
        "storage_full" => TextKey.WhyFull,
        "save_other_game" => TextKey.WhyOtherGame,
        "save_too_large" => TextKey.WhyTooLarge,
        "save_empty" => TextKey.WhyEmpty,
        GameNotFound => TextKey.WhyGameRemoved,
        SessionInvalid => TextKey.WhyHoursRefused,
        _ => TextKey.WhyType,
    };

    private string Moment(DateTimeOffset time) => _texts.Moment(
        TimeZoneInfo.ConvertTime(time, _session.Clock.LocalTimeZone), _session.Clock.GetLocalNow());
}
