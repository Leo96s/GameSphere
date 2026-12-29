using GameSphere_desktop.Copies;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>A sentence about the copies of one thing, and the sign that goes with it.</summary>
public sealed record CopyLine(string Text, bool IsOk = false, bool IsWarn = false);

/// <summary>What the screens say of a world or of a big save.</summary>
internal static class CopyLines
{
    /// <summary>Such as <c>Hoje, 21:14</c>.</summary>
    public static string Date(Texts texts, TimeProvider clock, DateTimeOffset time) =>
        texts.Moment(TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone), clock.GetLocalNow());

    /// <summary>The same inside a sentence.</summary>
    public static string When(Texts texts, TimeProvider clock, DateTimeOffset time)
    {
        var (local, now) = (TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone), clock.GetLocalNow());
        return (now.Date - local.Date).Days is 0 or 1 ? texts.MomentInline(local, now) : texts.Moment(local, now);
    }

    /// <param name="subject">Null when nothing was ever copied or wanted.</param>
    /// <param name="withSize">The size of the last copy is said too.</param>
    public static CopyLine Of(Texts texts, TimeProvider clock, CopySubject? subject, bool withSize = false)
    {
        if (subject?.Percent is { } percent)
        {
            return new(texts.With(TextKey.CopyingNow, percent));
        }

        // The newest that can still be recovered.
        var good = subject?.Copies.FirstOrDefault(row => !row.IsMissing)?.Copy;
        var kept = good is null ? null : When(texts, clock, good.TakenAt);
        return subject?.Waiting switch
        {
            CopyWait.Failed => Warn(kept is null ? texts[TextKey.CopyFailed] : texts.With(TextKey.CopyFailedKept, kept)),
            CopyWait.NoSpace => Warn(kept is null ? texts[TextKey.CopyNoSpace] : texts.With(TextKey.CopyNoSpaceKept, kept)),
            CopyWait.Cancelled => Warn(texts[TextKey.CopyStopped]),
            CopyWait.FolderMissing => Warn(texts[TextKey.CopyNoFolder]),
            CopyWait.Waiting => new(texts[TextKey.CopyPending]),
            _ when good is not null => new(
                withSize ? texts.With(TextKey.CopiedSize, kept!, texts.Size(good.Bytes)) : texts.With(TextKey.CopiedWhen, kept!),
                IsOk: true),
            _ when subject is { Copies.Count: > 0 } => Warn(texts[TextKey.CopyMissing]),
            _ => new(texts[TextKey.CopyNone]),
        };
    }

    private static CopyLine Warn(string text) => new(text, IsWarn: true);
}
