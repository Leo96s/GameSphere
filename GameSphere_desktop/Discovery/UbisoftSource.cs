namespace GameSphere_desktop.Discovery;

public sealed class UbisoftSource(IErrorLog log, IStoreRegistry? registry = null) : GameSource(log)
{
    private const int ProgramLevels = 2;

    private readonly IStoreRegistry _registry = registry ?? StoreRegistry.ForThisPc(log);

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        var folders = scope.Libraries(
            StoreLibraries.Ubisoft, "", "Ubisoft", "Program Files (x86)", "Program Files (x86)/Ubisoft", "Program Files", "Program Files/Ubisoft");
        foreach (var folder in folders.SelectMany(library => library.Folders()))
        {
            if (Executables.Exist(folder, ProgramLevels, scope))
            {
                yield return Game(folder.Name, GameStore.Ubisoft, folder.Path);
            }
        }

        if (scope.Place.Kind == PlaceKind.System)
        {
            foreach (var entry in _registry.Games(GameStore.Ubisoft))
            {
                yield return Attempt("registry", scope, () => scope.ResolveFolder(entry.Path) is { } path
                    ? Game(entry.Title ?? Path.GetFileName(path), GameStore.Ubisoft, path)
                    : null);
            }
        }
    }
}
