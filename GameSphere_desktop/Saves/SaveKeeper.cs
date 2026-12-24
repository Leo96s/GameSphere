using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Saves;

public enum SaveAction
{
    Nothing,
    Send,
    Ask,
}

/// <param name="Path">The file to send.</param>
/// <param name="Candidates">What the person chooses from, or what the file to send was taken from.</param>
/// <param name="Flaw">Why the chosen file changed and is not sent.</param>
public sealed record SaveDecision(
    SaveAction Action, string? Path = null, IReadOnlyList<SaveCandidate>? Candidates = null, SaveFlaw Flaw = SaveFlaw.None);

/// <summary>Decides what to do when a game closes: send its save, ask which one it is, or nothing.</summary>
public sealed class SaveKeeper(SaveFinder finder)
{
    private const int MaxAsked = 20;
    private static readonly SaveDecision Nothing = new(SaveAction.Nothing);

    /// <param name="canSend">False when what was noted before cannot be trusted enough to send by itself.</param>
    public SaveDecision Decide(LocalGame game, FolderSnapshot before, FolderSnapshot after, bool canSend = true)
    {
        if (game.SaveChoice is { } choice)
        {
            if (choice is not { Kind: SaveChoiceKind.File, Path: { } chosen })
            {
                return Nothing;
            }

            var (next, flaw) = finder.Successor(before, after, chosen);
            return next is not null && canSend ? new SaveDecision(SaveAction.Send, next) : new SaveDecision(SaveAction.Nothing, Flaw: flaw);
        }

        var candidates = finder.Candidates(before, after);
        // Only the clearest case is sent without asking, and never while a question waits.
        if (canSend && game.SaveQuestion is null && candidates is [{ HasSign: true, IsUnreadable: false } only]
            && after.Files[only.Path].IsExclusive)
        {
            return new SaveDecision(SaveAction.Send, only.Path, candidates);
        }

        return candidates.Any(candidate => candidate.HasSign)
            ? new SaveDecision(SaveAction.Ask, Candidates: [.. candidates.Take(MaxAsked)])
            : Nothing;
    }
}
