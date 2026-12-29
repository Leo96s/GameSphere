namespace GameSphere_desktop.Discovery;

/// <summary>Minecraft: Java Edition, one game whatever the number of launchers and instances.</summary>
public sealed class MinecraftSource(IMinecraftFolders folders) : IGameSource
{
    public const string Title = "Minecraft: Java Edition";

    public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        // The folders are those of the person, so they are read with the place that holds it: the home, or the system disk.
        if (!places.Any(place => place.Kind is PlaceKind.Home or PlaceKind.System))
        {
            return [];
        }

        cancellationToken.ThrowIfCancellationRequested();
        return folders.Current() is [var first, ..] ? [new FoundGame(Title, GameStore.Minecraft, first.Path, null, null, false)] : [];
    }
}
