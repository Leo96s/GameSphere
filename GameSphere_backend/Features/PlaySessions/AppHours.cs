using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.PlaySessions;

/// <summary>
/// The hours of the app: a starting point, which is a number of hours known at a date, and the time of the
/// sessions after that date. The order in which the sessions arrive changes nothing.
/// </summary>
public static class AppHours
{
    /// <param name="anchorAt">Null when the starting point has no date, and then every session counts whole.</param>
    public static int Total(int anchorMinutes, DateTime? anchorAt, IEnumerable<PlaySession> sessions) =>
        (int)Math.Min(anchorMinutes + sessions.Sum(session => (long)After(anchorAt, session)), PlayTimeRecord.MaxMinutes);

    // Rounded up, because in case of doubt less is counted.
    private static int After(DateTime? anchorAt, PlaySession session) =>
        anchorAt is { } at && session.StartedAt < at
            ? Math.Max(0, session.Minutes - (int)Math.Ceiling((at - session.StartedAt).TotalMinutes))
            : session.Minutes;
}
