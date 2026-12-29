using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tracking;

/// <summary>A question about which player of a world is the person.</summary>
public sealed record PlayerQuestion(Guid Game, WorldQuestion World);

public enum PlayerAnswer
{
    Kept,
    /// <summary>The statistics of that player could not be read. Nothing was sent.</summary>
    Unreadable,
}

/// <summary>
/// What happens after Minecraft closes: each world that changed is marked to be copied, and the statistics of the person in
/// it go to the queue, or the person is asked who they are. Every call that changes the queue is made inside the gate of
/// <see cref="BackgroundWork"/>.
/// </summary>
internal sealed class MinecraftEnding(
    MinecraftWorlds worlds, Outbox outbox, LocalState state, CopyService? copies, TimeProvider clock, IErrorLog log)
{
    public FolderSnapshot Snapshot(CancellationToken cancellationToken) => worlds.Snapshot(cancellationToken);

    /// <summary>Reads what changed. Nothing is kept yet.</summary>
    public IReadOnlyList<ChangedWorld> Read(Guid game, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var remembered = state.Games.FirstOrDefault(found => found.Id == game)?.Players ?? [];
        var changed = new List<ChangedWorld>();
        foreach (var world in worlds.Find(cancellationToken).Where(world => world.ChangedSince(since)))
        {
            var players = world.Players.Where(player => player.ChangedAt >= since).ToList();
            var own = players.Count == 1
                ? players[0]
                : players.Where(player => remembered.Contains(player.Id)).MaxBy(player => player.ChangedAt);
            var question = own is null && players.Count > 1
                ? new WorldQuestion(world.Key, world.Name, [.. players.OrderByDescending(player => player.ChangedAt)
                    .Select(player => new PlayerCandidate(
                        player.Id, player.Path, worlds.PlayerName(world.From, player.Id), player.ChangedAt, worlds.Hours(player.Path)))])
                : null;
            var statistics = own is null ? null : Content(own.Path, out var flaw) is { } content
                ? new Statistics(content, SaveFlaw.None)
                : new Statistics(null, FlawOf(own.Path));
            changed.Add(new ChangedWorld(world, statistics, question));
        }

        return changed;
    }

    /// <summary>Marks each changed world to be copied. Inside the gate.</summary>
    public void RequestCopies(Guid id, IReadOnlyList<ChangedWorld> changed)
    {
        foreach (var (world, _, _) in changed)
        {
            var launcher = world.From.Launcher == MinecraftLauncher.Official ? "" : $"{world.From.Launcher}, ";
            copies?.Request(new CopyRequest(world.Key, CopyKind.World, id, world.Name, launcher + world.From.Instance, world.Path)
            {
                HasSeed = world.HasSeed,
            });
        }
    }

    /// <summary>
    /// Takes out the questions about worlds that are no longer there, so that their answer never goes to another world.
    /// Inside the gate.
    /// </summary>
    /// <returns>True when some were taken out.</returns>
    public bool Prune(Guid id)
    {
        if (state.Games.FirstOrDefault(found => found.Id == id) is not { PlayerQuestions: { } questions })
        {
            return false;
        }

        var there = questions.Where(question => !IsGone(question)).ToList();
        if (there.Count == questions.Count)
        {
            return false;
        }

        state.Update(id, found => found with { PlayerQuestions = there.Count > 0 ? there : null });
        return true;
    }

    /// <summary>Marks the copies and queues the statistics. Inside the gate.</summary>
    /// <returns>True when there is now a question and there was none.</returns>
    public bool Keep(Guid id, Guid? session, IReadOnlyList<ChangedWorld> changed, bool isHeld)
    {
        if (state.Games.FirstOrDefault(found => found.Id == id) is not { } game)
        {
            return false;
        }

        RequestCopies(id, changed);
        var questions = (game.PlayerQuestions ?? []).ToList();
        var problem = SaveFlaw.None;
        foreach (var (world, statistics, question) in changed)
        {
            if (statistics is null && question is null)
            {
                continue;
            }

            // Also one asked before the seed of this world could be read.
            questions.RemoveAll(found => found.World == world.Key
                || (RealPath.Comparer.Equals(WorldOf(found), world.Path) && (world.HasSeed || !found.HasSeed)));
            if (question is not null)
            {
                questions.Add(question with { HasSeed = world.HasSeed });
            }
            else if (statistics!.Content is { } content)
            {
                Queue(game, world.Key, world.Name, content, session, isHeld);
            }
            else
            {
                problem = statistics.Flaw;
            }
        }

        var isNew = game.PlayerQuestions is not { Count: > 0 } && questions.Count > 0;
        state.Update(id, found => found with { PlayerQuestions = questions.Count > 0 ? questions : null, SaveProblem = problem });
        return isNew;
    }

    /// <summary>
    /// The person is this player: the answer is kept and used for every world that waits and has them. Inside the gate.
    /// </summary>
    public PlayerAnswer Answer(Guid id, string player, bool isHeld)
    {
        if (state.Games.FirstOrDefault(found => found.Id == id) is not { PlayerQuestions: { } questions } game
            || !questions.Any(question => question.Candidates.Any(candidate => candidate.Id == player)))
        {
            return PlayerAnswer.Unreadable;
        }

        var waiting = new List<WorldQuestion>();
        var ready = new List<(WorldQuestion Question, byte[] Content)>();
        foreach (var question in questions)
        {
            if (question.Candidates.FirstOrDefault(candidate => candidate.Id == player) is not { } own)
            {
                waiting.Add(question);
            }
            else if (Content(own.File, out _) is { } content)
            {
                ready.Add((question, content));
            }
            else
            {
                waiting.Add(question);
            }
        }

        if (ready.Count == 0)
        {
            return PlayerAnswer.Unreadable;
        }

        foreach (var (question, content) in ready)
        {
            Queue(game, question.World, question.Name, content, null, isHeld);
        }

        state.Update(id, found => found with
        {
            Players = [.. (found.Players ?? []).Where(other => other != player).Append(player)],
            PlayerQuestions = waiting.Count > 0 ? waiting : null,
        });
        return PlayerAnswer.Kept;
    }

    private void Queue(LocalGame game, string world, string name, byte[] content, Guid? session, bool isHeld)
    {
        var file = string.Concat(name.Select(letter => char.IsControl(letter) || "/\\:*?\"<>|".Contains(letter) ? '_' : letter)) + ".json";
        outbox.QueueSave(
            game.Id, file, outbox.WriteCopy(content), clock.GetUtcNow(), session, game.WorldHashes?.GetValueOrDefault(world), isHeld, world);
    }

    private bool IsGone(WorldQuestion question)
    {
        // Without the folder of the worlds, as with a disk unplugged, nobody can tell.
        if (WorldOf(question) is not { } world || !Directory.Exists(Path.GetDirectoryName(world)))
        {
            return false;
        }

        if (!Directory.Exists(world))
        {
            return true;
        }

        // Without a seed, then or now, only the path tells a world.
        var (key, hasSeed) = worlds.Identify(world);
        return question.HasSeed && hasSeed && key != question.World;
    }

    // The statistics are in stats or in players/stats of the world.
    private static string? WorldOf(WorldQuestion question)
    {
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(question.Candidates.FirstOrDefault()?.File));
        return Path.GetFileName(folder) == "players" && Path.GetFileName(Path.GetDirectoryName(folder)) != "saves"
            ? Path.GetDirectoryName(folder)
            : folder;
    }

    private byte[]? Content(string path, out SaveFlaw flaw)
    {
        try
        {
            return SaveRules.Read(path, out flaw);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Write("Background.Minecraft", exception);
            flaw = SaveFlaw.Unreadable;
            return null;
        }
    }

    private static SaveFlaw FlawOf(string path) => SaveRules.Check(path) is var flaw and not SaveFlaw.None ? flaw : SaveFlaw.Changing;

    internal sealed record Statistics(byte[]? Content, SaveFlaw Flaw);

    internal sealed record ChangedWorld(MinecraftWorld World, Statistics? Statistics, WorldQuestion? Question);
}
