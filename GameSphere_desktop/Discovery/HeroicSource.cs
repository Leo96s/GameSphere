using System.Text.Json;

namespace GameSphere_desktop.Discovery;

/// <summary>Games installed by the Heroic launcher, from Epic, GOG, Amazon and the ones added to it by hand.</summary>
public sealed class HeroicSource(IErrorLog log) : GameSource(log)
{
    private static readonly string[] Installs =
    [
        ".config/heroic",
        ".var/app/com.heroicgameslauncher.hgl/config/heroic",
    ];

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
        => Installs.Select(scope.Root.Folder).OfType<DiskFolder>().SelectMany(heroic => ReadInstall(heroic, scope));

    private IEnumerable<FoundGame?> ReadInstall(DiskFolder heroic, SearchScope scope)
    {
        var titles = ReadTitles(heroic, scope);
        var played = ReadJson(heroic, "store/timestamp.json", scope);

        return ReadEntries(heroic, scope)
            .Where(entry => !entry.IsExtra)
            .Select(entry => Attempt("game", scope, () =>
            {
                var path = scope.Resolve(entry.Path);
                if (path is null)
                {
                    return null;
                }

                var title = entry.Title ?? titles.GetValueOrDefault(entry.Id)
                    ?? throw new InvalidDataException("Installed game without a title.");
                var minutes = PlayTime.Parse(played?.Get(entry.Id)?.Text("totalPlayed"));
                return Game(title, GameStore.Heroic, path, minutes: minutes, isProgram: entry.IsProgram);
            }));
    }

    private List<Entry> ReadEntries(DiskFolder heroic, SearchScope scope)
    {
        var epic = ReadJson(heroic, "legendaryConfig/legendary/installed.json", scope);
        var gog = ReadJson(heroic, "gog_store/installed.json", scope);
        var amazon = ReadJson(heroic, "nile_config/nile/installed.json", scope);
        var byHand = ReadJson(heroic, "sideload_apps/library.json", scope);

        return
        [
            .. epic is { ValueKind: JsonValueKind.Object } games
                ? games.EnumerateObject().Select(game => new Entry(
                    game.Name, game.Value.Text("title"), game.Value.Text("install_path"), game.Value.IsTrue("is_dlc")))
                : [],
            .. (gog?.Get("installed")).Items().Select(game => new Entry(
                game.Text("appName") ?? "", null, game.Text("install_path"), game.IsTrue("is_dlc"))),
            .. amazon.Items().Select(game => new Entry(
                game.Text("id") ?? "", null, game.Text("path"), IsExtra: false)),
            .. (byHand?.Get("games")).Items().Select(game => new Entry(
                game.Text("app_name") ?? "", game.Text("title"), game.Get("install")?.Text("executable"),
                game.Get("install")?.IsTrue("is_dlc") ?? false, IsProgram: true)),
        ];
    }

    private Dictionary<string, string> ReadTitles(DiskFolder heroic, SearchScope scope)
    {
        var titles = new Dictionary<string, string>();
        var files = (heroic.Folder("store_cache")?.Files() ?? [])
            .Where(path => path.EndsWith("_library.json", StringComparison.OrdinalIgnoreCase));
        foreach (var path in files)
        {
            var library = Attempt(Path.GetFileName(path), scope, () => (JsonElement?)StoreFile.ReadJson(path));
            if (library is not { ValueKind: JsonValueKind.Object } stores)
            {
                continue;
            }

            // The list is called "library" or "games", depending on the store.
            foreach (var game in stores.EnumerateObject().SelectMany(list => ((JsonElement?)list.Value).Items()))
            {
                var title = Attempt("title", scope, () => game.Text("title"));
                if (title is not null && game.Text("app_name") is { } id)
                {
                    titles.TryAdd(id, title);
                }
            }
        }

        return titles;
    }

    private JsonElement? ReadJson(DiskFolder heroic, string file, SearchScope scope)
        => heroic.File(file) is { } path
            ? Attempt(Path.GetFileName(path), scope, () => (JsonElement?)StoreFile.ReadJson(path))
            : null;

    private sealed record Entry(string Id, string? Title, string? Path, bool IsExtra, bool IsProgram = false);
}
