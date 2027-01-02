namespace GameSphere_desktop.Sync;

/// <summary>
/// Sends one change that waits. The request made when the person changes and the sending round both come here, one at a
/// time for each game, so that the same change is never sent twice at once.
/// </summary>
public static class ChangeSending
{
    private const string GameNotFound = "game_not_found";

    /// <param name="notesRefusal">Whether a refusal is kept to be told, because nobody is looking.</param>
    /// <returns>The game that the site answered, or null when there was nothing left to send.</returns>
    /// <exception cref="ApiException">The change stays, unless the site refused it.</exception>
    public static async Task<SiteGame?> SendAsync(
        IEditSite site, Outbox outbox, int gameId, ChangeField field, bool notesRefusal, CancellationToken cancellationToken)
    {
        using var turn = await outbox.TurnAsync(gameId, cancellationToken);
        while (true)
        {
            var waiting = outbox.Changes.Where(change => !change.IsHeld && change.GameId == gameId).ToList();
            if (waiting.Find(change => change.Field == field) is not { } wanted)
            {
                return null;
            }

            // What the site would take for newer than this one cannot go before it. The queue is in the order they were
            // made, whatever the clock said.
            var next = waiting.Take(waiting.IndexOf(wanted) + 1).First(change => change.SharesTimeWith(field));
            try
            {
                var answer = await CallAsync(site, next, cancellationToken);
                outbox.ChangeDone(next.Id);
                if (next.Id == wanted.Id)
                {
                    return answer;
                }
            }
            catch (ApiException exception) when (exception.Kind == ApiFailure.Rejected)
            {
                outbox.ChangeRefused(next, exception.Code,
                    notesRefusal || next.Id != wanted.Id || exception.Code == LostChange.Outdated);
                if (exception.Code == GameNotFound)
                {
                    // When nobody else is told of them, each of the others is.
                    if (!notesRefusal)
                    {
                        foreach (var other in waiting.Where(change => change.Id != next.Id))
                        {
                            outbox.ChangeRefused(other, exception.Code, isTold: true);
                        }
                    }

                    outbox.DropChanges(gameId, keepsLost: true);
                }

                if (next.Id == wanted.Id || exception.Code == GameNotFound)
                {
                    throw;
                }
            }
        }
    }

    private static Task<SiteGame> CallAsync(IEditSite site, PendingChange change, CancellationToken cancellationToken)
    {
        var (gameId, at, off) = (change.GameId, change.MadeAt, change.Correction);
        return change.Field switch
        {
            ChangeField.Status => site.SetStatusAsync(gameId, Enum.Parse<SiteGameStatus>(change.Value!), cancellationToken, at, off),
            ChangeField.Colour => site.SetColourAsync(gameId, Enum.Parse<SiteCardColor>(change.Value!), cancellationToken, at, off),
            ChangeField.Review => change.Score is { } score
                ? site.SaveReviewAsync(gameId, score, change.Text!, cancellationToken, at, off)
                : site.DeleteReviewAsync(gameId, cancellationToken, at, off),
            ChangeField.Hours => site.SetHoursAsync(gameId, change.Minutes!.Value, cancellationToken, at, off),
            _ => site.SelectHoursAsync(gameId, Enum.Parse<SitePlayTimeSource>(change.Value!), cancellationToken, at, off),
        };
    }
}
