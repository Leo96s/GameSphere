namespace GameSphere_desktop.Copies;

/// <summary>Which copies give their place to a new one. Decided in whole before anything is deleted.</summary>
internal static class CopyPlan
{
    /// <param name="existing">The copies whose file is there.</param>
    /// <returns>Those to delete, or null when the new one does not fit without deleting an only copy.</returns>
    public static IReadOnlyList<CopyEntry>? For(IReadOnlyList<CopyEntry> existing, CopyEntry added, int perItem, long maxBytes)
    {
        var doomed = new List<CopyEntry>();
        // The new one counts as the newest of its own.
        doomed.AddRange(existing.Where(copy => copy.Subject == added.Subject)
            .OrderByDescending(copy => copy.TakenAt)
            .Skip(Math.Max(1, perItem) - 1));
        var kept = existing.Except(doomed).Append(added).ToList();
        var total = kept.Sum(copy => copy.Bytes);
        while (total > maxBytes)
        {
            var oldest = kept.GroupBy(copy => copy.Subject)
                .Where(same => same.Count() > 1)
                .SelectMany(same => same.Where(copy => copy.Id != added.Id))
                .MinBy(copy => copy.TakenAt);
            if (oldest is null)
            {
                return null;
            }

            kept.Remove(oldest);
            doomed.Add(oldest);
            total -= oldest.Bytes;
        }

        return doomed;
    }
}
