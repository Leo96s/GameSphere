using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;

namespace GameSphere_desktop.ViewModels;

/// <summary>A notice in the small window of the app.</summary>
public sealed class NoticeViewModel(Notice notice, Texts texts, Action open, Action close)
{
    public string Title => notice.Title;

    public string Body => notice.Body;

    public bool HasBody => Body.Length > 0;

    public string? XpText => notice.XpText;

    public bool HasXp => XpText is not null;

    public int ColourNumber => notice.ColourNumber;

    public string ActionText => texts[notice.Kind == NoticeKind.Question ? TextKey.ChooseTheSave : TextKey.SeeInGames];

    public Command OpenCommand { get; } = new(open);

    public Command CloseCommand { get; } = new(close);
}
