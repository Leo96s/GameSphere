using GameSphere_desktop.Records;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

// What WorkInProgress puts around the server and the desktop: each call that returns a task counts until the task ends.
// Written by hand, because the native code cannot make them while the app runs.

internal static class Counted
{
    public static TTask Call<TTask>(Func<IDisposable> start, Func<TTask> call)
        where TTask : Task
    {
        var work = start();
        try
        {
            var task = call();
            // Registered first, so it has ended when who asked goes on.
            _ = task.ContinueWith(
                _ => work.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
        catch
        {
            work.Dispose();
            throw;
        }
    }
}

internal sealed class CountedServerLink(IServerLink real, Func<IDisposable> start) : IServerLink
{
    public ILibrarySite Library => new CountedLibrarySite(real.Library, start);

    public IEditSite Edit => new CountedEditSite(real.Edit, start);

    public IAccountSite Account => new CountedAccountSite(real.Account, start);

    public IStoreSite Stores => new CountedStoreSite(real.Stores, start);

    public Task<bool> LoadKeyAsync() => Counted.Call(start, real.LoadKeyAsync);

    public Task<PairingOutcome> PairAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.PairAsync(pcName, show, cancellationToken));

    public Task CheckAsync(CancellationToken cancellationToken) => Counted.Call(start, () => real.CheckAsync(cancellationToken));

    public Task<ImportSummary> ImportAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ImportAsync(cancellationToken));

    public Task<ImportSummary> ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ConfirmAsync(choices, cancellationToken));

    public Task<SendSummary> SendQueueAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SendQueueAsync(cancellationToken));

    public Task UnlinkAsync(CancellationToken cancellationToken) => Counted.Call(start, () => real.UnlinkAsync(cancellationToken));

    public Task ForgetKeyAsync() => Counted.Call(start, real.ForgetKeyAsync);

    public void Dispose() => real.Dispose();
}

internal sealed class CountedLibrarySite(ILibrarySite real, Func<IDisposable> start) : ILibrarySite
{
    public Task<LinkedPc> CheckAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.CheckAsync(cancellationToken));

    public Task<SitePage> LibraryPageAsync(int page, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.LibraryPageAsync(page, cancellationToken));

    public Task<SiteGame> GameAsync(int gameId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.GameAsync(gameId, cancellationToken));

    public Task<SiteGameAchievements> AchievementsAsync(int gameId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.AchievementsAsync(gameId, cancellationToken));

    public Task<IReadOnlyList<SiteRecentAchievement>> RecentAchievementsAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.RecentAchievementsAsync(cancellationToken));

    public Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SavesAsync(gameId, cancellationToken));

    public Task<IReadOnlyList<SiteGeneralAchievement>> GeneralAchievementsAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.GeneralAchievementsAsync(cancellationToken));

    public Task<IReadOnlyList<SiteMedal>> MedalsAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.MedalsAsync(cancellationToken));

    public Task<SiteProgress> ProgressAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ProgressAsync(cancellationToken));

    public Task<byte[]> OwnCoverAsync(string coverUrl, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.OwnCoverAsync(coverUrl, cancellationToken));
}

internal sealed class CountedEditSite(IEditSite real, Func<IDisposable> start) : IEditSite
{
    public Task<SiteGame> SetStatusAsync(int gameId, SiteGameStatus status, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.SetStatusAsync(gameId, status, cancellationToken, changedAt, correction));

    public Task<SiteGame> SetColourAsync(int gameId, SiteCardColor colour, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.SetColourAsync(gameId, colour, cancellationToken, changedAt, correction));

    public Task<SiteGame> SaveReviewAsync(int gameId, int score, string text, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.SaveReviewAsync(gameId, score, text, cancellationToken, changedAt, correction));

    public Task<SiteGame> DeleteReviewAsync(int gameId, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.DeleteReviewAsync(gameId, cancellationToken, changedAt, correction));

    public Task<SiteGame> SetHoursAsync(int gameId, int minutes, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.SetHoursAsync(gameId, minutes, cancellationToken, changedAt, correction));

    public Task<SiteGame> SelectHoursAsync(int gameId, SitePlayTimeSource source, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        Counted.Call(start, () => real.SelectHoursAsync(gameId, source, cancellationToken, changedAt, correction));

    public Task<SiteGame> ImportHoursAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ImportHoursAsync(gameId, fileName, content, cancellationToken));

    public Task<SiteGame> ChooseSteamGameAsync(int gameId, int appId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ChooseSteamGameAsync(gameId, appId, cancellationToken));

    public Task<SiteGame> SetCoverAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SetCoverAsync(gameId, fileName, content, cancellationToken));

    public Task<CareerAnswer> WriteCareerAsync(int gameId, CareerTotals totals, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.WriteCareerAsync(gameId, totals, cancellationToken));

    public Task RemoveGameAsync(int gameId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.RemoveGameAsync(gameId, cancellationToken));

    public Task<UploadedSave> SendSaveAsync(int gameId, string fileName, byte[] content, IProgress<double>? progress, CancellationToken cancellationToken, DateTimeOffset? modifiedAt = null) =>
        Counted.Call(start, () => real.SendSaveAsync(gameId, fileName, content, progress, cancellationToken, modifiedAt));

    public Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SavesAsync(gameId, cancellationToken));

    public Task<byte[]> SaveContentAsync(int gameId, int saveId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SaveContentAsync(gameId, saveId, cancellationToken));

    public Task DeleteSaveAsync(int gameId, int saveId, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.DeleteSaveAsync(gameId, saveId, cancellationToken));

    public Task<SiteStorage> StorageAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.StorageAsync(cancellationToken));
}

internal sealed class CountedAccountSite(IAccountSite real, Func<IDisposable> start) : IAccountSite
{
    public Task<IReadOnlyList<SiteCatalogGame>> SearchCatalogAsync(string title, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SearchCatalogAsync(title, cancellationToken));

    public Task<SiteGame> AddGameAsync(NewGame game, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.AddGameAsync(game, cancellationToken));

    public Task<SiteSteam> SteamAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SteamAsync(cancellationToken));

    public Task<IReadOnlyList<SteamOwnedGame>> SteamGamesAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SteamGamesAsync(cancellationToken));

    public Task<SteamImported> ImportSteamAsync(IReadOnlyList<int> appIds, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ImportSteamAsync(appIds, cancellationToken));

    public Task SendContactAsync(ContactMessage message, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SendContactAsync(message, cancellationToken));

    public Task<IReadOnlyList<SitePc>> PcsAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.PcsAsync(cancellationToken));

    public Task<LinkedPc> CheckAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.CheckAsync(cancellationToken));
}

internal sealed class CountedStoreSite(IStoreSite real, Func<IDisposable> start) : IStoreSite
{
    public Task<int> SyncSteamAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SyncSteamAsync(cancellationToken));

    public Task<SitePlayTime> SendStoreHoursAsync(int gameId, string store, int minutes, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SendStoreHoursAsync(gameId, store, minutes, cancellationToken));

    public Task<SitePlayTime> SendOfficialSteamHoursAsync(int gameId, int steamAppId, int minutes, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SendOfficialSteamHoursAsync(gameId, steamAppId, minutes, cancellationToken));

    public Task RemoveEpicHoursAsync(CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.RemoveEpicHoursAsync(cancellationToken));

    public Task<SteamRecordAnswer> SendSteamRecordAsync(int gameId, int steamAppId, IReadOnlyList<RecordedAchievement> achievements, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.SendSteamRecordAsync(gameId, steamAppId, achievements, cancellationToken));

    public Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.MatchAsync(games, cancellationToken));

    public Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken) =>
        Counted.Call(start, () => real.ImportAsync(games, cancellationToken));
}

internal sealed class CountedDesktop(IDesktop real, Func<IDisposable> start) : IDesktop
{
    public bool IsWindowHidden => real.IsWindowHidden;

    public Task OpenAsync(Uri page) => Counted.Call(start, () => real.OpenAsync(page));

    public Task CopyAsync(string text) => Counted.Call(start, () => real.CopyAsync(text));

    public Task OpenFolderAsync(string path) => Counted.Call(start, () => real.OpenFolderAsync(path));

    public Task<string?> PickFolderAsync(string title) => Counted.Call(start, () => real.PickFolderAsync(title));

    public Task<string?> PickFileAsync(string title) => Counted.Call(start, () => real.PickFileAsync(title));

    public Task<string?> SaveFileAsync(string title, string suggestedName) =>
        Counted.Call(start, () => real.SaveFileAsync(title, suggestedName));

    public void HideWindow() => real.HideWindow();

    public void MinimiseWindow() => real.MinimiseWindow();

    public void ShowWindow() => real.ShowWindow();

    public void Quit() => real.Quit();
}
