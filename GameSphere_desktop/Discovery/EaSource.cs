using System.Xml.Linq;

namespace GameSphere_desktop.Discovery;

public sealed class EaSource(IErrorLog log) : GameSource(log)
{
    internal static bool IsGame(DiskFolder folder) => InstallerFile(folder) is not null;

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
        => scope.Libraries(StoreLibraries.Ea, "Program Files")
            .SelectMany(library => library.Folders())
            .Concat(scope.ChosenFolders())
            .Select(folder => InstallerFile(folder) is { } file
                ? Attempt("installerdata.xml", scope, () => Game(ReadTitle(file) ?? folder.Name, GameStore.Ea, folder.Path))
                : null);

    private static string? InstallerFile(DiskFolder folder) => folder.File("__Installer/installerdata.xml");

    /// <summary>The English title when there is one, because the catalogue is in English.</summary>
    private static string? ReadTitle(string file)
    {
        // Newer files use gameTitle; older ones have a title inside each localeInfo.
        var titles = StoreFile.ReadXml(file).Descendants()
            .Where(element => element.Name.LocalName == "gameTitle"
                || (element.Name.LocalName == "title" && element.Parent?.Name.LocalName == "localeInfo"))
            .ToList();
        return GameTitle.Clean((titles.FirstOrDefault(IsEnglish) ?? titles.FirstOrDefault())?.Value);
    }

    private static bool IsEnglish(XElement title)
        => (title.Attribute("locale") ?? title.Parent?.Attribute("locale"))?.Value
            .StartsWith("en", StringComparison.OrdinalIgnoreCase) == true;
}
