namespace GameSphere_desktop.Discovery;

public sealed class RockstarSource(IErrorLog log, IStoreRegistry? registry = null) : GameSource(log)
{
    private const int ProgramLevels = 2;

    private static readonly string[] Programs = ["Launcher", "Social Club", "Rockstar Games Launcher", "Rockstar Games Social Club"];

    private readonly IStoreRegistry _registry = registry ?? StoreRegistry.ForThisPc(log);

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        var folders = scope.Libraries(StoreLibraries.Rockstar, "", "Program Files", "Program Files (x86)");
        foreach (var folder in folders.SelectMany(library => library.Folders()))
        {
            if (!IsProgram(folder.Name) && Executables.Exist(folder, ProgramLevels, scope))
            {
                yield return Game(folder.Name, GameStore.Rockstar, folder.Path);
            }
        }

        if (scope.Place.Kind == PlaceKind.System)
        {
            foreach (var entry in _registry.Games(GameStore.Rockstar))
            {
                yield return Attempt("registry", scope, () =>
                    scope.ResolveFolder(entry.Path) is { } path && !IsProgram(Path.GetFileName(path)) && !IsProgram(entry.Title)
                        ? Game(entry.Title ?? Path.GetFileName(path), GameStore.Rockstar, path)
                        : null);
            }
        }
    }

    private static bool IsProgram(string? name) => Programs.Contains(name, StringComparer.OrdinalIgnoreCase);
}
