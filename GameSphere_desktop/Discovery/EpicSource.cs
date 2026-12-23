using System.Text.Json;

namespace GameSphere_desktop.Discovery;

public sealed class EpicSource(IErrorLog log) : GameSource(log)
{
    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
        => (scope.Root.Folder("ProgramData/Epic/EpicGamesLauncher/Data/Manifests")?.Files() ?? [])
            .Where(path => path.EndsWith(".item", StringComparison.OrdinalIgnoreCase))
            .Select(path => Attempt("manifest", scope, () => ReadGame(StoreFile.ReadJson(path), scope)));

    private static FoundGame? ReadGame(JsonElement manifest, SearchScope scope)
    {
        var isGame = manifest.Get("AppCategories").Items()
            .Any(category => category.ValueKind == JsonValueKind.String
                && "games".Equals(category.GetString(), StringComparison.OrdinalIgnoreCase));
        var mainGame = manifest.Text("MainGameAppName");
        var isExtra = !string.IsNullOrEmpty(mainGame) && mainGame != manifest.Text("AppName");
        if (!isGame || isExtra || manifest.IsTrue("bIsIncompleteInstall"))
        {
            return null;
        }

        return scope.ResolveFolder(manifest.Text("InstallLocation")) is { } path
            ? Game(manifest.Text("DisplayName"), GameStore.Epic, path)
            : null;
    }
}
