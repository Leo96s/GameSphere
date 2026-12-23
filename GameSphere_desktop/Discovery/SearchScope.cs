namespace GameSphere_desktop.Discovery;

/// <summary>The place being searched, and the others that its files may point to.</summary>
internal sealed record SearchScope(
    SearchPlace Place,
    DiskFolder Root,
    IReadOnlyList<SearchPlace> Places,
    IErrorLog Log,
    CancellationToken CancellationToken)
{
    public string? Resolve(string? path) => InstallPath.Resolve(path, Place, Places, Log);

    public string? ResolveFolder(string? path) => Resolve(path) is { } found && Directory.Exists(found) ? found : null;

    public string? ResolveFile(string? path) => Resolve(path) is { } found && File.Exists(found) ? found : null;

    /// <summary>
    /// Every copy of a store's library folder in this place: below each parent, or, when the person chose the folder, also right
    /// inside it or the folder itself.
    /// </summary>
    public IEnumerable<DiskFolder> Libraries(string library, params string[] parents)
    {
        var folders = parents.Select(parent => Root.Folder(parent + "/" + library));
        if (Place.Kind == PlaceKind.Folder)
        {
            folders = folders.Append(Root.Folder(library)).Append(StoreLibraries.Within(Root, library));
        }

        return folders.OfType<DiskFolder>().DistinctBy(folder => folder.Path, RealPath.Comparer);
    }

    /// <summary>In a chosen folder, the games may be right there or be the folder itself.</summary>
    public IEnumerable<DiskFolder> ChosenFolders()
        => Place.Kind == PlaceKind.Folder ? Root.Folders().Prepend(Root) : [];
}
