using System.Text.Json;
using System.Text.Json.Serialization;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Stores;

namespace GameSphere_desktop.Sync;

/// <summary>What the app remembers between runs. Can be used from any thread. Never has the key.</summary>
public sealed class LocalState
{
    private const int Version = 1;
    // The oldest ones are left out after this many.
    private const int MaxRemoved = 500;
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Lock _gate = new();
    // Apart from the other, so that writing to a slow disk does not stop who only reads.
    private readonly Lock _saving = new();
    private readonly string _path;
    private AppSettings _settings = AppSettings.Default;
    private IReadOnlyList<LocalGame> _games = [];
    private StoreState? _stores;
    private IReadOnlyList<RemovedGame> _removed = [];

    /// <summary>Reads the saved state. A corrupted one is set aside as <c>state.json.bad</c>.</summary>
    public LocalState(DataFolder folder, IErrorLog log)
    {
        _path = folder.FilePath("state.json");
        if (!File.Exists(_path))
        {
            return;
        }

        try
        {
            var saved = JsonSerializer.Deserialize<StateFile>(File.ReadAllBytes(_path), Format);
            if (saved is not { Version: Version, Settings: { } settings, Games: { } games } || settings.Address is null || settings.Folders is null
                || settings.Folders.Contains(null!) || settings.UsedCopyFolders?.Contains(null!) == true || games.Any(game => !IsWhole(game)) || saved.Stores?.IsWhole() == false)
            {
                throw new JsonException("The state has missing values.");
            }

            _settings = settings;
            _games = [.. games.Select(game => game.Migrated())];
            _stores = saved.Stores;
            _removed = ReadRemoved(saved.Removed, log);
        }
        catch (JsonException exception)
        {
            log.Write("LocalState", exception);
            File.Move(_path, _path + ".bad", overwrite: true);
        }
    }

    public AppSettings Settings
    {
        get
        {
            lock (_gate)
            {
                return _settings;
            }
        }
        set
        {
            lock (_gate)
            {
                _settings = value;
            }
        }
    }

    /// <summary>The games at this moment. The list never changes: later changes make another one.</summary>
    public IReadOnlyList<LocalGame> Games
    {
        get
        {
            lock (_gate)
            {
                return _games;
            }
        }
    }

    /// <summary>What is kept about the hours of the stores.</summary>
    public StoreState Stores
    {
        get
        {
            lock (_gate)
            {
                return _stores ?? StoreState.None;
            }
        }
    }

    internal void UpdateStores(Func<StoreState, StoreState> change)
    {
        lock (_gate)
        {
            _stores = change(_stores ?? StoreState.None);
        }
    }

    /// <returns>False when there was nothing to forget.</returns>
    internal bool ForgetStores()
    {
        lock (_gate)
        {
            var had = _stores is not null;
            _stores = null;
            return had;
        }
    }

    public void Save()
    {
        lock (_saving)
        {
            StateFile file;
            lock (_gate)
            {
                file = new StateFile(Version, _settings, _games, _stores, JsonSerializer.SerializeToElement(_removed, Format));
            }

            AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(file, Format));
        }
    }

    /// <summary>Adds what a search found. A game that was not found stays.</summary>
    public void Merge(IReadOnlyList<FoundGame> found)
    {
        lock (_gate)
        {
            var games = new KnownGames(_games, _removed);
            foreach (var game in found)
            {
                games.Add(game);
            }

            _games = games.ToList();
        }
    }

    /// <summary>Kept for every account, as the mark of an entry is.</summary>
    internal void Remember(RemovedGame removed)
    {
        lock (_gate)
        {
            _removed = [.. _removed.Append(removed).TakeLast(MaxRemoved)];
        }
    }

    /// <summary>The entry is of a game that the person removed.</summary>
    internal bool IsRemoved(LocalGame game)
    {
        lock (_gate)
        {
            return _removed.Any(removed => removed.Same().Has(game));
        }
    }

    /// <summary>The person wants these again.</summary>
    /// <returns>Those that were forgotten.</returns>
    internal IReadOnlyList<RemovedGame> Forget(Func<RemovedGame, bool> isWanted)
    {
        lock (_gate)
        {
            var wanted = _removed.Where(isWanted).ToList();
            _removed = [.. _removed.Except(wanted, ReferenceEqualityComparer.Instance).Cast<RemovedGame>()];
            return wanted;
        }
    }

    /// <summary>
    /// After linking again, everything is sent again, because the account can be another one. The chosen saves stay.
    /// </summary>
    public void ForgetLibrary() => Change(
        _ => true,
        game => (game.Status == LocalGameStatus.InLibrary
            ? game with { Status = LocalGameStatus.Waiting, GameId = null, IsNew = null }
            : game) with { SaveHash = null, SaveSentAt = null, WorldHashes = null, SessionRefusal = null, SaveRefusal = null });

    /// <summary>Changes one game from what it is now, which can be newer than what the caller read.</summary>
    internal void Update(Guid id, Func<LocalGame, LocalGame> change) => Change(game => game.Id == id, change);

    private void Change(Func<LocalGame, bool> isChanged, Func<LocalGame, LocalGame> change)
    {
        lock (_gate)
        {
            _games = [.. _games.Select(game => isChanged(game) ? change(game) : game)];
        }
    }

    // One entry at a time, so that a damaged one does not lose the rest.
    private static IReadOnlyList<RemovedGame> ReadRemoved(JsonElement? saved, IErrorLog log)
    {
        if (saved is not { ValueKind: not JsonValueKind.Null } list)
        {
            return [];
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            log.Write("LocalState", new JsonException("The removed games are not a list."));
            return [];
        }

        var removed = new List<RemovedGame>();
        foreach (var item in list.EnumerateArray())
        {
            try
            {
                if (item.Deserialize<RemovedGame>(Format) is { } game && game.IsWhole())
                {
                    removed.Add(game);
                }
                else
                {
                    log.Write("LocalState", new JsonException("A removed game has missing values."));
                }
            }
            catch (JsonException exception)
            {
                log.Write("LocalState", exception);
            }
        }

        return [.. removed.TakeLast(MaxRemoved)];
    }

    // A file edited by hand can have nulls where the types say there are none.
    private static bool IsWhole(LocalGame? game) =>
        game is { Title: not null, Path: not null, Candidates: not null } && game.Id != Guid.Empty
        && game.Candidates.All(candidate => candidate is { Title: not null })
        && game.SaveChoice is null or { Kind: SaveChoiceKind.None } or { Path: not null }
        && (game.SaveQuestion?.All(candidate => candidate is { Path: not null }) ?? true)
        && game.Heroic is null or { AppName: not null }
        && (game.WorldHashes?.Values.All(hash => hash is not null) ?? true)
        && (game.Players?.All(player => player is not null) ?? true)
        && (game.PlayerQuestions?.All(question => question is { World: not null, Name: not null, Candidates: not null }
            && question.Candidates.All(candidate => candidate is { Id: not null, File: not null })) ?? true);

    private sealed record StateFile(
        int Version, AppSettings? Settings, IReadOnlyList<LocalGame>? Games, StoreState? Stores = null, JsonElement? Removed = null);
}
