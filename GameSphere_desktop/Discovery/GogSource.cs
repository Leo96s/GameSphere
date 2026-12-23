using System.Text.Json;

namespace GameSphere_desktop.Discovery;

public sealed class GogSource(IErrorLog log, IStoreRegistry? registry = null) : GameSource(log)
{
    private readonly IStoreRegistry _registry = registry ?? StoreRegistry.ForThisPc(log);

    internal static bool IsGame(DiskFolder folder) => InfoFiles(folder).Any();

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        var folders = scope.Libraries(StoreLibraries.Gog, "")
            .Concat(scope.Libraries(StoreLibraries.GogGalaxy, "Program Files (x86)"))
            .SelectMany(library => library.Folders())
            .Concat(scope.ChosenFolders());
        foreach (var game in folders.SelectMany(folder => ReadGames(folder, scope)))
        {
            yield return game;
        }

        if (scope.Place.Kind == PlaceKind.System)
        {
            foreach (var entry in _registry.Games(GameStore.Gog))
            {
                yield return Attempt("registry", scope, () => scope.ResolveFolder(entry.Path) is { } path
                    ? Game(entry.Title ?? Path.GetFileName(path), GameStore.Gog, path)
                    : null);
            }
        }
    }

    private static IEnumerable<string> InfoFiles(DiskFolder folder)
        => folder.Files().Where(path => Path.GetFileName(path).StartsWith("goggame-", StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".info", StringComparison.OrdinalIgnoreCase));

    private IEnumerable<FoundGame?> ReadGames(DiskFolder folder, SearchScope scope)
        => InfoFiles(folder).Select(file => Attempt(Path.GetFileName(file), scope, () =>
        {
            var info = StoreFile.ReadJson(file);
            return IsMainGame(info) ? Game(info.Text("name"), GameStore.Gog, folder.Path) : null;
        }));

    // Extra content has a file of its own, that points to the game it belongs to.
    private static bool IsMainGame(JsonElement info)
        => info.Text("gameId") is { Length: > 0 } id && id == info.Text("rootGameId");
}
