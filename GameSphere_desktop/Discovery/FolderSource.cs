namespace GameSphere_desktop.Discovery;

/// <summary>Games in a folder the person chose that no store knows about.</summary>
public sealed class FolderSource(IErrorLog log) : GameSource(log)
{
    private const int ProgramLevels = 3;

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        if (scope.Place.Kind != PlaceKind.Folder || LooseRules.IsLibrary(scope.Root) || IsStoreGame(scope.Root)
            || MinecraftFolders.IsOfLauncher(scope.Root))
        {
            yield break;
        }

        var found = false;
        foreach (var folder in scope.Root.Folders().Where(folder => !IsHidden(folder) && !MinecraftFolders.IsOfLauncher(folder)))
        {
            // What belongs to a store is left to its own source, which knows the real title.
            var isStore = LooseRules.IsLibrary(folder) || IsStoreGame(folder);
            if (isStore || Executables.Exist(folder, ProgramLevels, scope))
            {
                found = true;
                yield return isStore ? null : Game(folder.Name, GameStore.Folder, folder.Path, needsConfirmation: true);
            }
        }

        if (!found && Executables.Exist(scope.Root, 0, scope))
        {
            yield return Game(scope.Root.Name, GameStore.Folder, scope.Root.Path, needsConfirmation: true);
        }
    }

    private static bool IsStoreGame(DiskFolder folder)
        => GogSource.IsGame(folder) || XboxSource.IsGame(folder) || EaSource.IsGame(folder);

    // Such as .git or the recycle bin of a Windows disk, which may still have programs in it.
    private static bool IsHidden(DiskFolder folder) => folder.Name.StartsWith('.') || folder.Name.StartsWith('$');
}
