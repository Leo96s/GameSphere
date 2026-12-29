using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Saves;

public enum SaveAction
{
    Nothing,
    Send,
    Ask,
    /// <summary>The chosen save changed and is too big for the site, so it is only copied on this PC.</summary>
    Copy,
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
            if (flaw == SaveFlaw.TooLarge && next is not null)
            {
                return new SaveDecision(SaveAction.Copy, next, Flaw: flaw);
            }

            return next is not null && canSend ? new SaveDecision(SaveAction.Send, next) : new SaveDecision(SaveAction.Nothing, Flaw: flaw);
        }

        var candidates = finder.Candidates(before, after);
        var big = finder.BigCandidates(before, after);
        // Only the clearest case is sent without asking, never while a question waits or a big one may be the save.
        if (canSend && game.SaveQuestion is null && big.Count == 0 && candidates is [{ HasSign: true, IsUnreadable: false } only]
            && after.Files[only.Path].IsExclusive)
        {
            return new SaveDecision(SaveAction.Send, only.Path, candidates);
        }

        // The signed ones first, the big among them.
        IReadOnlyList<SaveCandidate> asked =
        [
            .. big.Concat(candidates).OrderByDescending(candidate => candidate.HasSign).ThenByDescending(candidate => candidate.ChangedAt),
        ];
        return asked.Any(candidate => candidate.HasSign)
            ? new SaveDecision(SaveAction.Ask, Candidates: [.. asked.Take(MaxAsked)])
            : Nothing;
    }
}
