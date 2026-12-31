using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Notices;

public enum NoticeKind
{
    /// <summary>What was won by playing.</summary>
    Earned,
    /// <summary>Which file is the save.</summary>
    Question,
}

/// <param name="XpText">Such as <c>+200 XP</c>, or null when there is none.</param>
/// <param name="Game">The <c>LocalGame.Id</c>, or null when it is about several.</param>
/// <param name="ColourNumber">Of the memory card. Negative is the card of this PC.</param>
public sealed record Notice(NoticeKind Kind, string Title, string Body, string? XpText, Guid? Game, int ColourNumber)
{
    /// <summary>Of the achievement that the notice names. Null when it names none.</summary>
    public NoticeIcon? Icon { get; init; }

    /// <summary>How many more were won.</summary>
    public string? More { get; init; }

    /// <summary>How many, where, and the hours, when the title names one of them.</summary>
    public string? Context { get; init; }
}

public sealed record NoticeIcon(string Symbol, AchievementDifficulty Difficulty, string? IconUrl);

public interface INotifier
{
    /// <summary>Ends when the notice is no longer of the app, or <paramref name="close"/> takes it away.</summary>
    Task ShowAsync(Notice notice, CancellationToken close);
}
