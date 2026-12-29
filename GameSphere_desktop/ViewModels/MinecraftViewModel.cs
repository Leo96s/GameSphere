using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One world, or what is left of one that is no longer in the game.</summary>
public sealed class WorldRowViewModel : ObservableObject
{
    private CopyTarget _target;

    internal WorldRowViewModel(CopyTarget target, Action<CopyTarget> see)
    {
        _target = target;
        Status = new CopyLine(string.Empty);
        SeeCommand = new Command(() => see(_target));
    }

    public string Name => _target.Name;

    public string From { get; private set; } = string.Empty;

    public CopyLine Status { get; private set; }

    public string SeeName { get; private set; } = string.Empty;

    public Command SeeCommand { get; }

    internal void Show(CopyTarget target, string from, CopyLine status, string seeName)
    {
        (_target, From, Status, SeeName) = (target, from, status, seeName);
        RaiseAll();
    }
}

/// <summary>A place where a launcher keeps Minecraft.</summary>
public sealed record MinecraftPlace(string Name, string Path);

/// <summary>What the gear of Minecraft opens: its worlds and where it was found.</summary>
public sealed class MinecraftViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Dictionary<string, WorldRowViewModel> _rows = [];
    private readonly Action<CopyTarget> _see;
    private IReadOnlyList<MinecraftWorld>? _worlds;
    private IReadOnlyList<MinecraftFolder> _folders = [];
    private LocalGame? _game;
    private int _reading;

    internal MinecraftViewModel(
        LibraryViewModel library, AppSession session, Texts texts, Action<CopyTarget> see, Action askPlayer, Action changeLimit)
    {
        (Library, _session, _texts, _see) = (library, session, texts, see);
        AnswerCommand = new Command(askPlayer);
        NoteCommand = new Command(changeLimit);
    }

    /// <summary>For what the page of each game of this PC has: the way back and the message at the top.</summary>
    public LibraryViewModel Library { get; }

    public Command AnswerCommand { get; }

    /// <summary>Goes to where the limits and the folder of the copies are.</summary>
    public Command NoteCommand { get; }

    public IReadOnlyList<WorldRowViewModel> Worlds { get; private set; } = [];

    public IReadOnlyList<MinecraftPlace> Places { get; private set; } = [];

    /// <summary>The worlds were never read yet.</summary>
    public bool IsReading => _worlds is null;

    public bool HasWorlds => !IsReading && Worlds.Count > 0;

    public bool HasNoWorlds => !IsReading && Worlds.Count == 0;

    public string Line { get; private set; } = string.Empty;

    public string? Note { get; private set; }

    public bool HasNote => Note is not null;

    public string? NoteAction { get; private set; }

    public bool CanAnswer { get; private set; }

    /// <summary>Reads the worlds again from the disk, outside the thread of the window.</summary>
    public async Task ReadAsync()
    {
        var reading = ++_reading;
        var folders = await _session.MinecraftFoldersAsync();
        var worlds = await _session.MinecraftWorldsAsync();
        if (reading != _reading)
        {
            return;
        }

        (_folders, _worlds) = (folders, worlds);
        Show(_game);
    }

    public void Show(LocalGame? game)
    {
        _game = game;
        if (game is null)
        {
            return;
        }

        var subjects = _session.Copies.Subjects.Where(subject => subject.Game == game.Id && subject.Kind == CopyKind.World).ToList();
        ShowWorlds(game, subjects);
        ShowNote(subjects);
        Places = [.. _folders.Select(folder => new MinecraftPlace(Launcher(folder.Launcher), Root(folder))).Distinct()];
        ShowLine(game, subjects);
        CanAnswer = game.PlayerQuestions is { Count: > 0 } && !IsPlaying(game);
        RaiseAll();
    }

    private bool IsPlaying(LocalGame game) => _session.Background.Playing.Any(playing => playing.Game == game.Id);

    private void ShowWorlds(LocalGame game, List<CopySubject> subjects)
    {
        var found = (_worlds ?? []).OrderByDescending(world => world.ChangedAt)
            .Select(world => (
                Target: new CopyTarget(world.Key, CopyKind.World, game.Id, world.Name, From(world.From), IsLost: false),
                From: From(world.From)))
            .ToList();
        var there = found.Select(world => world.Target.Subject).ToHashSet();
        // Until the worlds are read, nobody can tell that one is gone.
        var lost = _worlds is null ? [] : subjects.Where(subject => !there.Contains(subject.Subject) && subject.Copies.Count > 0).ToList();
        foreach (var subject in lost)
        {
            var from = subject.From == ".minecraft" ? _texts[TextKey.OfficialLauncher] : subject.From ?? string.Empty;
            found.Add((
                new CopyTarget(subject.Subject, CopyKind.World, game.Id, subject.Name, from, IsLost: true),
                _texts.With(TextKey.WorldGone, from)));
        }

        var rows = found.Select(world =>
        {
            var key = world.Target.Subject;
            if (!_rows.TryGetValue(key, out var row))
            {
                _rows[key] = row = new WorldRowViewModel(world.Target, _see);
            }

            var status = CopyLines.Of(_texts, _session.Clock, subjects.Find(subject => subject.Subject == key));
            row.Show(world.Target, world.From, status, _texts.With(TextKey.SeeCopiesName, world.Target.Name));
            return row;
        }).ToList();
        // The same list stays, so that the button with the focus is not made again.
        if (!rows.SequenceEqual(Worlds))
        {
            Worlds = rows;
        }
    }

    private void ShowNote(List<CopySubject> subjects)
    {
        bool Waits(CopyWait why) => subjects.Any(subject => subject.Waiting == why && subject.Percent is null);
        (Note, NoteAction) = Waits(CopyWait.FolderMissing) ? (_texts[TextKey.NoteCopyFolder], _texts[TextKey.Change])
            : Waits(CopyWait.NoSpace) ? (_texts.With(TextKey.NoteCopySpace, _session.Copies.MaxGb), _texts[TextKey.ChangeLimit])
            : Waits(CopyWait.Cancelled) ? (_texts[TextKey.NoteCopyStopped], null)
            : ((string?)null, (string?)null);
    }

    private void ShowLine(LocalGame game, List<CopySubject> subjects)
    {
        var playing = _session.Background.Playing.FirstOrDefault(found => found.Game == game.Id);
        var copying = _session.Copies.Progress?.Game == game.Id
            ? subjects.Count(subject => subject.Percent is not null || subject.Waiting == CopyWait.Waiting)
            : 0;
        Line = playing is not null ? _texts.With(TextKey.PlayingLine, _texts.Duration(playing.Minutes))
            : copying > 0 ? _texts.Count(copying, TextKey.ClosedCopyingOne, TextKey.ClosedCopyingMany)
            : game.LastSession is not { } last ? _texts[TextKey.NotPlayedYet]
            : _texts.With(
                TextKey.LastSessionLine,
                $"{CopyLines.When(_texts, _session.Clock, last.StartedAt)}, {_texts.Duration(last.Minutes)}");
    }

    private string Launcher(MinecraftLauncher launcher) =>
        launcher == MinecraftLauncher.Official ? _texts[TextKey.OfficialLauncher] : launcher.ToString();

    private string From(MinecraftFolder folder) => folder.Launcher != MinecraftLauncher.Official
        ? $"{folder.Launcher}, {folder.Instance}"
        : folder.Instance == ".minecraft" ? Launcher(folder.Launcher) : $"{Launcher(folder.Launcher)}, {folder.Instance}";

    // The folder that holds the instances of a launcher, and each folder of the official one.
    private static string Root(MinecraftFolder folder)
    {
        var up = folder.Launcher switch
        {
            MinecraftLauncher.Official => folder.Path,
            MinecraftLauncher.Prism => Path.GetDirectoryName(Path.GetDirectoryName(folder.Path)),
            _ => Path.GetDirectoryName(folder.Path),
        };
        return up ?? folder.Path;
    }
}
