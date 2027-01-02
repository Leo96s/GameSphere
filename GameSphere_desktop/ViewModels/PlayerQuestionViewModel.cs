using System.ComponentModel;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.ViewModels;

/// <summary>One player of a world that the person can say to be.</summary>
public sealed class PlayerOption(string group, string id, Action<PlayerOption> picked) : ObservableObject
{
    private bool _isPicked;

    public string Group { get; } = group;

    public string Id { get; } = id;

    public string Name { get; init; } = string.Empty;

    public string Changed { get; init; } = string.Empty;

    /// <summary>Played in this world, or empty when the statistics do not say.</summary>
    public string Hours { get; init; } = string.Empty;

    /// <summary>What a screen reader says.</summary>
    public string Description { get; init; } = string.Empty;

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Set(ref _isPicked, value) && value)
            {
                picked(this);
            }
        }
    }
}

/// <summary>Who the person is in a world that several people changed.</summary>
public sealed class PlayerQuestionViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private readonly Action<Guid?> _done;
    private PlayerQuestion _question;
    private bool _isUnreadable;

    internal PlayerQuestionViewModel(
        AppSession session, Texts texts, Announcer announcer, PlayerQuestion question, Action<Guid?> done)
    {
        (_session, _texts, _announcer, _question, _done) = (session, texts, announcer, question, done);
        Answer = session.Background.AnswerPlayerAsync;
        AnswerCommand = new AsyncCommand(AnswerPickedAsync, () => Picked is not null && !IsBusy);
        BackCommand = new Command(() => _done(_question.Game));
        session.Background.Changed += Refresh;
        session.Copies.Changed += Refresh;
        texts.PropertyChanged += Translate;
        Build(keep: false);
    }

    /// <summary>Tells the view that another world is on the screen.</summary>
    public event Action? Moved;

    /// <summary>Gives the answer. Another one only to hold the screen while it works.</summary>
    public Func<Guid, string, Task<PlayerAnswer>> Answer { get; set; }

    public AsyncCommand AnswerCommand { get; }

    public Command BackCommand { get; }

    public string Title { get; private set; } = string.Empty;

    public int ColourNumber { get; } = GameViewModel.NumberOf(MinecraftSource.Title);

    public string Intro { get; private set; } = string.Empty;

    public string Promise { get; private set; } = string.Empty;

    public string OfflineText => _texts[_session.IsWaking ? TextKey.WakingLong : TextKey.PlayerOffline];

    public bool IsOffline => _session.Background.Failure == ApiFailure.Offline;

    public IReadOnlyList<PlayerOption> Options { get; private set; } = [];

    public bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    public bool HasError => _isUnreadable && !IsBusy;

    public string Status => _texts[IsBusy ? TextKey.Storing
        : _isUnreadable ? TextKey.PlayerUnreadable
        : Picked is null ? TextKey.PlayerChoose
        : TextKey.PlayerOnly];

    public string AnswerText => _texts[IsBusy ? TextKey.Storing : _isUnreadable ? TextKey.TryAgain : TextKey.ThisIsMe];

    private PlayerOption? Picked => Options.FirstOrDefault(option => option.IsPicked);

    /// <summary>The screen is gone, so nothing moves it any more.</summary>
    public void Forget()
    {
        _session.Background.Changed -= Refresh;
        _session.Copies.Changed -= Refresh;
        _texts.PropertyChanged -= Translate;
    }

    private void Translate(object? sender, PropertyChangedEventArgs change)
    {
        Build(keep: true);
        RaiseAll();
    }

    private void Refresh()
    {
        // The answer raises it too, and then the question is already gone.
        if (IsBusy)
        {
            return;
        }

        var now = _session.Background.PlayerQuestion;
        if (now is null || now.Game != _question.Game
            || _session.Background.Playing.Any(playing => playing.Game == _question.Game))
        {
            _done(_question.Game);
        }
        else if (now.World.World != _question.World.World)
        {
            Go(now);
        }
        else
        {
            _question = now;
            ShowPromise();
            RaiseAll();
        }
    }

    private void Go(PlayerQuestion question)
    {
        (_question, _isUnreadable) = (question, false);
        Build(keep: false);
        RaiseAll();
        AnswerCommand.Refresh();
        Moved?.Invoke();
    }

    private void Build(bool keep)
    {
        var picked = keep ? Picked?.Id : null;
        var world = _question.World;
        Title = _texts.With(TextKey.PlayerTitle, world.Name);
        Intro = _texts.With(TextKey.PlayerIntro, world.Candidates.Count);
        ShowPromise();
        Options = [.. world.Candidates.Select(Option)];
        if (Options.FirstOrDefault(option => option.Id == picked) is { } again)
        {
            again.IsPicked = true;
        }
    }

    // Only said to be copied when it is.
    private void ShowPromise()
    {
        var subject = _session.Copies.Subjects.FirstOrDefault(found => found.Subject == _question.World.World);
        Promise = _texts[subject is { Waiting: null, Copies.Count: > 0 } ? TextKey.PlayerNotSentCopied : TextKey.PlayerNotSent];
    }

    private PlayerOption Option(PlayerCandidate player)
    {
        var name = player.Name ?? _texts[TextKey.PlayerUnknown];
        var changed = _texts.With(TextKey.ChangedWhen, CopyLines.When(_texts, _session.Clock, player.ChangedAt));
        var hours = player.Hours is { } played
            ? _texts.With(TextKey.HoursInWorld, _texts.Hours((int)Math.Round(played * 60)))
            : string.Empty;
        return new PlayerOption("player " + _question.World.World, player.Id, OnPicked)
        {
            Name = name,
            Changed = changed,
            Hours = hours,
            Description = string.Join(", ", new[] { name, changed, hours }.Where(part => part.Length > 0)),
        };
    }

    private void OnPicked(PlayerOption picked)
    {
        foreach (var option in Options.Where(option => option != picked))
        {
            option.IsPicked = false;
        }

        _isUnreadable = false;
        RaiseAll();
        AnswerCommand?.Refresh();
    }

    private async Task AnswerPickedAsync()
    {
        if (Picked is not { } picked)
        {
            return;
        }

        IsBusy = true;
        _isUnreadable = false;
        RaiseAll();
        AnswerCommand.Refresh();
        PlayerAnswer answer;
        try
        {
            answer = await Answer(_question.Game, picked.Id);
        }
        finally
        {
            IsBusy = false;
        }

        var now = _session.Background.PlayerQuestion;
        var isSame = now?.Game == _question.Game && now.World.World == _question.World.World;
        // Not kept and no longer asked: its world is gone.
        if (answer != PlayerAnswer.Kept && isSame)
        {
            _isUnreadable = true;
            RaiseAll();
            AnswerCommand.Refresh();
            return;
        }

        if (answer == PlayerAnswer.Kept)
        {
            _announcer.Say(_texts[TextKey.PlayerAnswered]);
        }

        // A world with none of this player asks about the others.
        if (now is not null && now.Game == _question.Game && !isSame)
        {
            Go(now);
        }
        else
        {
            _done(_question.Game);
        }
    }
}
