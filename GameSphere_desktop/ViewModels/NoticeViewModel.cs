using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>A notice in the small window of the app.</summary>
public sealed class NoticeViewModel(
    Notice notice, Texts texts, Action open, Action close, Func<string, Task<string?>>? bring = null)
{
    public string Title => notice.Title;

    public string Body => notice.Body;

    public bool HasBody => Body.Length > 0;

    public string? XpText => notice.XpText;

    public bool HasXp => XpText is not null;

    public int ColourNumber => notice.ColourNumber;

    /// <summary>The notice names an achievement, and shows its icon instead of the card of the game.</summary>
    public bool HasIcon => notice.Icon is not null;

    public bool HasNoIcon => !HasIcon;

    public string Symbol => notice.Icon?.Symbol ?? "star";

    public AchievementDifficulty Difficulty => notice.Icon?.Difficulty ?? AchievementDifficulty.Easy;

    public CoverViewModel Icon { get; } = new(
        notice.Icon?.IconUrl is { } url && bring is not null ? () => BringAsync(bring, url) : null);

    public string Kind => texts[TextKey.AchNoticeKind];

    public string? More => notice.More;

    public bool HasMore => More is not null;

    public string? Context => notice.Context;

    public bool HasContext => Context is not null;

    public bool ShowsXpBelow => HasXp && !HasIcon;

    public string ActionText => texts[notice.Kind == NoticeKind.Question ? TextKey.ChooseTheSave : TextKey.SeeInGames];

    public Command OpenCommand { get; } = new(open);

    public Command CloseCommand { get; } = new(close);

    private static async Task<string?> BringAsync(Func<string, Task<string?>> bring, string url)
    {
        try
        {
            return await bring(url);
        }
        catch (Exception)
        {
            // The symbol stays, and what failed is already in the log of the images.
            return null;
        }
    }
}
