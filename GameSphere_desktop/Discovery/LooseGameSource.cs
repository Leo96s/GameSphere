namespace GameSphere_desktop.Discovery;

/// <summary>
/// Games that no store knows, found by themselves. In a disk, the folders of the root and the ones inside them that have a
/// program. In Program Files, the programs of the person and their own folder, only the ones with a sign of a game engine.
/// </summary>
/// <param name="log">Where the failures are noted.</param>
/// <param name="personalFolder">The folder of the person, for when it is inside a disk, as on Windows.</param>
/// <param name="maxFolders">How many folders of one place are looked at.</param>
/// <param name="maxFoldersPerRoot">How many of them one folder of the root can take, so that a huge one leaves the others their turn.</param>
public sealed class LooseGameSource(IErrorLog log, string? personalFolder = null, int maxFolders = LooseGameSource.MaxFoldersPerPlace,
    int maxFoldersPerRoot = LooseGameSource.MaxFoldersPerRootFolder)
    : GameSource(log)
{
    public const int MaxFoldersPerCandidate = 500;
    private const int MaxFoldersPerPlace = 30_000;
    private const int MaxFoldersPerRootFolder = 10_000;
    private const int ProgramLevels = 3;
    private const string UserPrograms = "AppData/Local/Programs";

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        var walk = new Walk(scope, maxFolders, maxFoldersPerRoot);
        return scope.Place.Kind switch
        {
            PlaceKind.Folder => [],
            PlaceKind.Home => InPersonal(walk, scope.Root),
            _ => InDisk(walk, scope.Root),
        };
    }

    private IEnumerable<FoundGame?> InDisk(Walk walk, DiskFolder root)
    {
        foreach (var folder in root.Folders().Where(folder => !LooseRules.IsLeftOutAtRoot(folder)))
        {
            walk.StartRootFolder();
            foreach (var game in walk.Consider(folder, needsEngine: false))
            {
                yield return Loose(game);
            }
        }

        foreach (var name in LooseRules.ProgramFolders)
        {
            walk.StartRootFolder();
            foreach (var game in walk.InEach(root.Folder(name)))
            {
                yield return Loose(game);
            }
        }

        if (Personal(root) is { } personal)
        {
            foreach (var game in InPersonal(walk, personal))
            {
                yield return game;
            }
        }
    }

    private static IEnumerable<FoundGame?> InPersonal(Walk walk, DiskFolder personal)
    {
        foreach (var folder in personal.Folders().Where(folder => !folder.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase)))
        {
            if (LooseRules.IsLeftOut(folder))
            {
                continue;
            }

            walk.StartRootFolder();
            foreach (var game in walk.Consider(folder, needsEngine: true))
            {
                yield return Loose(game);
            }
        }

        walk.StartRootFolder();
        foreach (var game in walk.InEach(personal.Folder(UserPrograms)))
        {
            yield return Loose(game);
        }
    }

    private DiskFolder? Personal(DiskFolder root)
    {
        if (string.IsNullOrEmpty(personalFolder))
        {
            return null;
        }

        var relative = Path.GetRelativePath(root.Path, personalFolder);
        return relative == "." || Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal)
            ? null
            : root.Folder(relative);
    }

    private static FoundGame? Loose(DiskFolder folder) => Game(folder.Name, GameStore.Folder, folder.Path, needsConfirmation: true);

    /// <summary>Counts the folders looked at in one place, so that the search always ends.</summary>
    private sealed class Walk(SearchScope scope, int left, int perRoot)
    {
        private int _left = left;
        private readonly int _perRoot = perRoot;
        private int _leftInRoot = perRoot;
        private bool _isNoted;

        public void StartRootFolder() => _leftInRoot = _perRoot;

        public IEnumerable<DiskFolder> InEach(DiskFolder? parent) => (parent?.Folders() ?? [])
            .Where(folder => !LooseRules.IsLeftOut(folder))
            .SelectMany(folder => Consider(folder, needsEngine: true));

        /// <summary>The games of a folder: itself, or the folders inside it.</summary>
        public IEnumerable<DiskFolder> Consider(DiskFolder folder, bool needsEngine)
        {
            if (!HasTurn())
            {
                yield break;
            }

            var all = folder.Folders();
            var children = all.Where(child => !LooseRules.IsLeftOut(child)).ToList();
            // With a library inside, it is a place where games are kept, not a game.
            var keepsStores = children.Count < all.Count && all.Any(LooseRules.IsLibrary);
            var isItself = !keepsStores && (HasProgram(folder, 0) || (children.Any(LooseRules.IsUnrealEngine) && HasProgram(folder, ProgramLevels)));
            // A sign right there says that the folder is the game, with whatever is inside.
            if (isItself && (HasEngine(folder, levels: 0) || children.Any(LooseRules.IsUnrealEngine)))
            {
                yield return folder;
                yield break;
            }

            var withProgram = children.Where(child => HasProgram(child, ProgramLevels)).ToList();
            if (withProgram.TrueForAll(LooseRules.IsGeneric))
            {
                if (!keepsStores && (isItself || withProgram.Count > 0) && (!needsEngine || HasEngine(folder, ProgramLevels)))
                {
                    yield return folder;
                }

                yield break;
            }

            // A stray program must not hide the games inside.
            if (isItself && !needsEngine)
            {
                yield return folder;
            }

            foreach (var child in withProgram.Where(child => !LooseRules.IsGeneric(child)))
            {
                if (!needsEngine || HasEngine(child, ProgramLevels))
                {
                    yield return child;
                }
            }
        }

        private bool HasTurn()
        {
            if (_left > 0 && _leftInRoot > 0)
            {
                return true;
            }

            if (!_isNoted)
            {
                _isNoted = true;
                scope.Log.Write("LooseGameSource", new InvalidOperationException("Too many folders: some were not looked at."));
            }

            return false;
        }

        private bool HasProgram(DiskFolder folder, int levels) => Any(folder, levels, (_, files) => files.Any(IsProgram));

        private bool HasEngine(DiskFolder folder, int levels) => Any(folder, levels, (found, files) =>
            files.Any(LooseRules.IsEngineFile)
            || (files.Any(LooseRules.IsPackage) && files.Any(IsProgram))
            || LooseRules.IsUnrealEngine(found)
            || LooseRules.HasUnrealPackages(found));

        private bool IsProgram(string file) => !Executables.IsHelper(file) && Executables.IsExecutable(file, scope.Log);

        // Level by level, because what is looked for is usually near the top.
        private bool Any(DiskFolder folder, int levels, Func<DiskFolder, IReadOnlyList<string>, bool> isFound)
        {
            var queue = new Queue<(DiskFolder Folder, int Level)>([(folder, 0)]);
            for (var seen = 0; seen < MaxFoldersPerCandidate && queue.Count > 0 && HasTurn(); seen++)
            {
                var next = queue.Dequeue();
                scope.CancellationToken.ThrowIfCancellationRequested();
                _left--;
                _leftInRoot--;
                if (isFound(next.Folder, next.Folder.Files()))
                {
                    return true;
                }

                // Unreal keeps its packages deeper than its programs are looked for.
                if (next.Level <= levels)
                {
                    var below = next.Folder.Folders().Where(child => !child.Name.StartsWith('.'));
                    foreach (var child in below.Where(child => next.Level < levels || (levels > 0 && LooseRules.HasUnrealPackages(child))))
                    {
                        queue.Enqueue((child, next.Level + 1));
                    }
                }
            }

            return false;
        }
    }
}
