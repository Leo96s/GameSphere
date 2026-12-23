using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One answer to what a game is.</summary>
public sealed class DoubtOption(DoubtViewModel doubt, Choice choice, string title, string? detail, int colourNumber = 0) : ObservableObject
{
    public Choice Choice { get; } = choice;

    public string Title { get; } = title;

    public string? Detail { get; } = detail;

    public bool IsCandidate => Choice.Kind == ChoiceKind.Candidate;

    public int ColourNumber { get; } = colourNumber;

    /// <summary>The options of a game exclude each other, and those of other games do not.</summary>
    public string Group { get; } = choice.Game.ToString();

    public string Description => Detail is null ? Title : $"{Title}, {Detail}";

    public bool IsPicked
    {
        get => doubt.Picked == this;
        set
        {
            if (value)
            {
                doubt.Picked = this;
            }
        }
    }

    internal void RefreshPick() => Raise(nameof(IsPicked));
}

/// <summary>A game that needs an answer of the person.</summary>
public sealed class DoubtViewModel : ObservableObject
{
    private readonly Texts _texts;
    private readonly Action _changed;
    private DoubtOption? _picked;
    private LocalGame _game;
    private Choice? _answer;

    public DoubtViewModel(LocalGame game, Texts texts, Action changed)
    {
        (_game, _texts, _changed) = (game, texts, changed);
        Options = MakeOptions();
    }

    public Guid Id => _game.Id;

    public string Title => _game.Title;

    public string Path => _game.Path;

    public IReadOnlyList<DoubtOption> Options { get; private set; }

    public bool HasCandidates => _game.Candidates.Count > 0;

    /// <summary>Why the app did not decide by itself.</summary>
    public string Reason => _texts[
        _game.Candidates.Count(candidate => IsSameName(candidate.Title)) > 1 ? TextKey.ReasonSameName
        : _game.NeedsConfirmation ? TextKey.ReasonFolder
        : HasCandidates ? TextKey.ReasonSimilar
        : TextKey.ReasonUnknown];

    /// <summary>What the person picked and did not send yet.</summary>
    public DoubtOption? Picked
    {
        get => _picked;
        set
        {
            if (_picked == value)
            {
                return;
            }

            var before = _picked;
            _picked = value;
            before?.RefreshPick();
            value?.RefreshPick();
            Raise(nameof(Picked));
            _changed();
        }
    }

    public bool IsOpen => _answer is null;

    public bool IsAnswered => !IsOpen;

    /// <summary>What happened to the answer.</summary>
    public string Result => _answer switch
    {
        null => string.Empty,
        { Kind: ChoiceKind.Skip } => _texts[TextKey.NotAdded],
        _ when _game.Status != LocalGameStatus.InLibrary => _texts[TextKey.AddedLater],
        { Kind: ChoiceKind.NameOnly } => _texts[TextKey.AddedNameOnly],
        { CatalogId: var id } => _game.Candidates.FirstOrDefault(candidate => candidate.CatalogId == id)?.ReleaseYear is { } year
            ? _texts.With(TextKey.AddedYear, year)
            : _texts[TextKey.Added],
    };

    public void PickFirst()
    {
        if (HasCandidates)
        {
            Picked ??= Options[0];
        }
    }

    public void Answer()
    {
        _answer = Picked?.Choice;
        RaiseAll();
    }

    /// <summary>The answer could not be kept, so it is asked again with the same pick.</summary>
    public void ReopenIfUnanswered()
    {
        if (IsAnswered && _game.Status == LocalGameStatus.ToConfirm)
        {
            _answer = null;
            RaiseAll();
        }
    }

    /// <summary>Takes the game as it is now. What was picked stays, when it still exists.</summary>
    public void Update(LocalGame game)
    {
        if (ReferenceEquals(game, _game))
        {
            return;
        }

        var hasNewOptions = !game.Candidates.SequenceEqual(_game.Candidates);
        _game = game;
        // The site refused the answer, or the person asked to choose again.
        if (_answer is not null && game.Status == LocalGameStatus.ToConfirm)
        {
            _answer = null;
            _picked = null;
            hasNewOptions = true;
        }

        if (hasNewOptions)
        {
            RefreshOptions();
        }

        RaiseAll();
    }

    public void RefreshTexts()
    {
        RefreshOptions();
        RaiseAll();
    }

    private bool IsSameName(string title) => GameTitle.Simplify(title) == GameTitle.Simplify(Title);

    private void RefreshOptions()
    {
        var picked = _picked?.Choice;
        Options = MakeOptions();
        _picked = Options.FirstOrDefault(option => option.Choice == picked);
    }

    private IReadOnlyList<DoubtOption> MakeOptions() =>
    [
        .. _game.Candidates.Select((candidate, index) => new DoubtOption(
            this, new Choice(Id, ChoiceKind.Candidate, candidate.CatalogId), candidate.Title,
            candidate.ReleaseYear?.ToString(_texts.Culture) ?? _texts[TextKey.YearUnknown],
            // So that candidates of the same name do not look the same.
            (GameViewModel.NumberOf(Title) + index) % GameViewModel.CardColours)),
        new DoubtOption(
            this, new Choice(Id, ChoiceKind.NameOnly), _texts[HasCandidates ? TextKey.NoneOfThese : TextKey.JustTheName], _texts[TextKey.NameOnly]),
        new DoubtOption(this, new Choice(Id, ChoiceKind.Skip), _texts[TextKey.DoNotAdd], null),
    ];
}
