using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>A disk or folder of the search.</summary>
public sealed class PlaceViewModel(SearchedPlace place, Texts texts)
{
    public PlaceStatus Status { get; } = place.Status;

    public string Path { get; } = place.Place.Root;

    public string Name { get; } = texts[place.Place.Kind switch
    {
        PlaceKind.Home => TextKey.PlaceHome,
        PlaceKind.System => TextKey.PlaceSystem,
        PlaceKind.Folder => TextKey.PlaceFolder,
        _ => TextKey.PlaceDisk,
    }];

    /// <summary>The stores of the games that were found there.</summary>
    public string Stores { get; } = string.Join(", ", place.Games.Select(game => texts.Store(game.Store)).Distinct());

    public string StatusText { get; } = place.Status switch
    {
        PlaceStatus.Searching => texts[TextKey.PlaceSearching],
        PlaceStatus.Next => texts[TextKey.PlaceNext],
        PlaceStatus.Unplugged => texts[TextKey.PlaceUnplugged],
        _ => texts.Games(place.Games.Count),
    };

    public bool IsNext => Status == PlaceStatus.Next;

    public bool IsSearching => Status == PlaceStatus.Searching;

    public bool IsDone => Status == PlaceStatus.Done;

    public bool IsUnplugged => Status == PlaceStatus.Unplugged;
}
