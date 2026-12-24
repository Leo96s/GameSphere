using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>How the values of the site are written.</summary>
public static class SiteTexts
{
    public static readonly IReadOnlyList<string> Genres = ["action", "adventure", "platformer", "puzzle", "rpg", "simulation", "survival"];

    public static string Of(Texts texts, SiteGameStatus status) => texts[status switch
    {
        SiteGameStatus.Playing => TextKey.StatusPlaying,
        SiteGameStatus.Paused => TextKey.StatusPaused,
        SiteGameStatus.Finished => TextKey.StatusFinished,
        SiteGameStatus.Completed => TextKey.StatusCompleted,
        SiteGameStatus.Abandoned => TextKey.StatusAbandoned,
        SiteGameStatus.Archived => TextKey.StatusArchived,
        _ => TextKey.StatusBacklog,
    }];

    /// <summary>A genre that the app does not know yet shows as the site sends it.</summary>
    public static string Genre(Texts texts, string genre) => genre switch
    {
        "action" => texts[TextKey.GenreAction],
        "adventure" => texts[TextKey.GenreAdventure],
        "platformer" => texts[TextKey.GenrePlatformer],
        "puzzle" => texts[TextKey.GenrePuzzle],
        "rpg" => texts[TextKey.GenreRpg],
        "simulation" => texts[TextKey.GenreSimulation],
        "survival" => texts[TextKey.GenreSurvival],
        _ => genre,
    };

    public static string Hours(Texts texts, int? minutes) => minutes is > 0 and var played ? texts.Hours(played) : "0 h";

    /// <summary>Of the card colours of the app.</summary>
    public static int Colour(SiteCardColor colour) => colour switch
    {
        SiteCardColor.Green => 1,
        SiteCardColor.Red => 2,
        SiteCardColor.Slate => 3,
        SiteCardColor.Pink => 5,
        SiteCardColor.Orange => 6,
        _ => 0,
    };
}
