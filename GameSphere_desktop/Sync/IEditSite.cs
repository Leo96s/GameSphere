namespace GameSphere_desktop.Sync;

/// <summary>
/// The changes that the person makes to the library, with the key of this PC. Every failure is an
/// <see cref="ApiException"/>. A game that comes back has no <see cref="SiteGame.Progress"/>. Where there is a
/// <c>changedAt</c>, it is when the person made the change, and the site refuses it when it has a newer one.
/// </summary>
public interface IEditSite
{
    Task<SiteGame> SetStatusAsync(int gameId, SiteGameStatus status, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> SetColourAsync(int gameId, SiteCardColor colour, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> SaveReviewAsync(int gameId, int score, string text, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> DeleteReviewAsync(int gameId, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> SetHoursAsync(int gameId, int minutes, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> SelectHoursAsync(int gameId, SitePlayTimeSource source, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null);

    Task<SiteGame> ImportHoursAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken);

    /// <summary>Which game of the Steam account the hours of this one come from.</summary>
    Task<SiteGame> ChooseSteamGameAsync(int gameId, int appId, CancellationToken cancellationToken);

    Task<SiteGame> SetCoverAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken);

    Task<CareerAnswer> WriteCareerAsync(int gameId, CareerTotals totals, CancellationToken cancellationToken);

    Task RemoveGameAsync(int gameId, CancellationToken cancellationToken);

    Task<UploadedSave> SendSaveAsync(
        int gameId, string fileName, byte[] content, IProgress<double>? progress, CancellationToken cancellationToken, DateTimeOffset? modifiedAt = null);

    Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken);

    Task<byte[]> SaveContentAsync(int gameId, int saveId, CancellationToken cancellationToken);

    Task DeleteSaveAsync(int gameId, int saveId, CancellationToken cancellationToken);

    Task<SiteStorage> StorageAsync(CancellationToken cancellationToken);
}
