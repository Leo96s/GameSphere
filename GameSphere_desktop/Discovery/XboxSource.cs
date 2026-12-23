namespace GameSphere_desktop.Discovery;

public sealed class XboxSource(IErrorLog log) : GameSource(log)
{
    internal static bool IsGame(DiskFolder folder) => ConfigFile(folder) is not null;

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
        => scope.Libraries(StoreLibraries.Xbox, "")
            .SelectMany(library => library.Folders())
            .Concat(scope.ChosenFolders())
            .Where(folder => !folder.Name.Equals("GameSave", StringComparison.OrdinalIgnoreCase))
            .Select(folder => ConfigFile(folder) is { } file
                ? Attempt("MicrosoftGame.Config", scope, () => Game(ReadTitle(file) ?? folder.Name, GameStore.Xbox, folder.Path))
                : null);

    private static string? ConfigFile(DiskFolder folder) => folder.File("Content/MicrosoftGame.Config");

    private static string? ReadTitle(string file)
    {
        var title = GameTitle.Clean(StoreFile.ReadXml(file).Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "ShellVisuals")
            ?.Attribute("DefaultDisplayName")?.Value);

        // A reference to a text inside the game's own package, which only Windows can read.
        return title?.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) == true ? null : title;
    }
}
