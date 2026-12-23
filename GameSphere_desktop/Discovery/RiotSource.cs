namespace GameSphere_desktop.Discovery;

public sealed class RiotSource(IErrorLog log) : GameSource(log)
{
    private const string FileEnd = ".product_settings.yaml";
    private const string PathKey = "product_install_full_path:";

    private static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["league_of_legends"] = "League of Legends",
        ["valorant"] = "VALORANT",
        ["bacon"] = "Legends of Runeterra",
    };

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
        => (scope.Root.Folder("ProgramData/Riot Games/Metadata")?.Folders() ?? [])
            .SelectMany(product => product.Files())
            .Where(path => path.EndsWith(FileEnd, StringComparison.OrdinalIgnoreCase))
            .Select(path => Attempt("product settings", scope, () => ReadGame(path, scope)));

    private static FoundGame? ReadGame(string file, SearchScope scope)
    {
        // Files are named after the product and its channel: valorant.live.product_settings.yaml
        var product = Path.GetFileName(file).Split('.')[0];
        return Titles.TryGetValue(product, out var title) && scope.ResolveFolder(ReadInstallPath(file)) is { } path
            ? Game(title, GameStore.Riot, path)
            : null;
    }

    private static string? ReadInstallPath(string file)
    {
        var value = StoreFile.ReadText(file).Split('\n')
            .FirstOrDefault(line => line.StartsWith(PathKey, StringComparison.Ordinal))?[PathKey.Length..].Trim();
        return value switch
        {
            ['"', .. var text, '"'] => text.Replace(@"\\", @"\"),
            ['\'', .. var text, '\''] => text.Replace("''", "'"),
            _ => value,
        };
    }
}
