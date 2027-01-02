using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>How many things wait for the site, and since when.</summary>
internal static class WaitingLine
{
    /// <returns>Null when nothing waits.</returns>
    public static string? Of(AppSession session, Texts texts) => session.Waiting is (> 0 and var count, { } since)
        ? texts.With(count == 1 ? TextKey.WaitingOne : TextKey.WaitingMany, count,
            texts.MomentInline(TimeZoneInfo.ConvertTime(since, session.Clock.LocalTimeZone), session.Clock.GetLocalNow()))
        : null;
}
