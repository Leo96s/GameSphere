using System.Security.Cryptography;
using System.Text;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Records;

/// <summary>Sends to the site what the records say was earned, when a game closes and when the app opens.</summary>
public sealed class SteamRecordSync(
    Func<IStoreSite> site, SteamRecords records, Func<IReadOnlyList<LocalGame>> games, LocalState state, IErrorLog log,
    Func<bool> isPaused, Action<CancellationToken> refused, Action<Guid, IReadOnlyList<UnlockedAchievement>> won, Action changed,
    WorkInProgress work)
{
    // The most that the server takes at once.
    private const int MaxSent = 500;
    private readonly SemaphoreSlim _turn = new(1);
    private CancellationToken _link = new(canceled: true);

    public SteamRecords Records => records;

    public void Activate(CancellationToken link)
    {
        _link = link;
        // Once again for each opening and each link: the site can have corrected the game or learnt more achievements.
        if (state.Stores.Records.Count > 0)
        {
            state.UpdateStores(stores => stores with { Records = [] });
        }
    }

    /// <summary>One look at the programs, to find the numbers of the open games.</summary>
    public void Look(IReadOnlySet<Guid> open, IReadOnlyList<Tracking.RunningProgram> programs)
    {
        records.KeepOnly(open);
        foreach (var game in open)
        {
            Note(game, programs);
        }
    }

    public void Request() => _ = UpdateAsync();

    public void Note(Guid game, IReadOnlyList<Tracking.RunningProgram> programs)
    {
        if (games().FirstOrDefault(found => found.Id == game) is { } open && records.Note(open, programs) is { } number)
        {
            Remember(game, number);
        }
    }

    private void Remember(Guid game, RecordNumber? number)
    {
        state.Update(game, found => found with { RecordNumber = number });
        try
        {
            state.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Records.Save", exception);
        }
    }

    public async Task UpdateAsync()
    {
        var link = _link;
        if (link.IsCancellationRequested || isPaused())
        {
            return;
        }

        using var working = work.Exchange();
        try
        {
            await _turn.WaitAsync(link);
            try
            {
                await RunAsync(link);
            }
            finally
            {
                _turn.Release();
            }
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked.
        }
        catch (Exception exception)
        {
            // What was not sent goes another time.
            log.Write("Records.Read", new IOException(exception.GetType().Name));
        }
    }

    private async Task RunAsync(CancellationToken link)
    {
        foreach (var game in await Task.Run(() => games().Where(records.IsStale).ToList(), link))
        {
            Remember(game.Id, null);
        }

        var list = games();
        var found = await Task.Run(() => records.Read(list, link), link);
        var isSent = false;
        foreach (var record in found)
        {
            var sent = new SentRecord(record.GameId, record.SteamAppId, Hash(record));
            if (state.Stores.Records.Contains(sent))
            {
                continue;
            }

            link.ThrowIfCancellationRequested();
            if (isPaused())
            {
                break;
            }

            try
            {
                var earned = new List<UnlockedAchievement>();
                foreach (var chunk in record.Achievements.Chunk(MaxSent))
                {
                    var answer = await Task.Run(
                        () => site().SendSteamRecordAsync(record.GameId, record.SteamAppId, chunk, link), link);
                    link.ThrowIfCancellationRequested();
                    earned.AddRange(answer.Earned);
                }

                Keep(sent);
                isSent = true;
                if (earned.Count > 0)
                {
                    won(record.Game, earned);
                }
            }
            catch (ApiException exception)
            {
                link.ThrowIfCancellationRequested();
                log.Write("Records.Send", exception);
                if (exception.Kind == ApiFailure.Unauthorized)
                {
                    refused(link);
                    return;
                }

                // An answer: the number is of another game. Asked again only when the record changes.
                if (exception.Code == "steam_app_mismatch")
                {
                    Keep(sent);
                }
                else if (exception.Kind is ApiFailure.Offline or ApiFailure.Limited)
                {
                    break;
                }
            }
        }

        if (isSent)
        {
            changed();
        }
    }

    private void Keep(SentRecord sent) => state.UpdateStores(stores => stores with
    {
        Records = [.. stores.Records.Where(old => old.GameId != sent.GameId), sent],
    });

    // Of what is sent, so that nothing of the record itself is kept.
    private static string Hash(GameRecord record) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', record.Achievements.Select(item => $"{item.Name}\t{item.UnlockedAt?.ToUnixTimeSeconds()}")))));
}
