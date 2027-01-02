using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop;

// The app is compiled to native code, so the code that reads and writes JSON is generated here. A type left out fails in
// the tests, which run without reflection too. Each class has the options of one format, and changing them changes it.

/// <summary>What goes to and comes from the site, what is kept of it, and the comment of a copy.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(GameSphereApi.PairingRequest))]
[JsonSerializable(typeof(GameSphereApi.TokenRequest))]
[JsonSerializable(typeof(GameSphereApi.MatchRequest))]
[JsonSerializable(typeof(GameSphereApi.ImportRequest))]
[JsonSerializable(typeof(GameSphereApi.SessionRequest))]
[JsonSerializable(typeof(MatchResult))]
[JsonSerializable(typeof(GameSphereApi.AddGameRequest))]
[JsonSerializable(typeof(GameSphereApi.SteamImportRequest))]
[JsonSerializable(typeof(GameSphereApi.ContactRequest))]
[JsonSerializable(typeof(GameSphereApi.StatusRequest))]
[JsonSerializable(typeof(GameSphereApi.ColourRequest))]
[JsonSerializable(typeof(GameSphereApi.ReviewRequest))]
[JsonSerializable(typeof(GameSphereApi.HoursRequest))]
[JsonSerializable(typeof(GameSphereApi.HoursSourceRequest))]
[JsonSerializable(typeof(CareerTotals))]
[JsonSerializable(typeof(GameSphereApi.StoreHoursRequest))]
[JsonSerializable(typeof(GameSphereApi.SteamHoursRequest))]
[JsonSerializable(typeof(GameSphereApi.SteamRecordRequest))]
[JsonSerializable(typeof(PairingStarted))]
[JsonSerializable(typeof(GameSphereApi.TokenAnswer))]
[JsonSerializable(typeof(GameSphereApi.ErrorAnswer))]
[JsonSerializable(typeof(GameSphereApi.SteamSynced))]
[JsonSerializable(typeof(List<MatchedGame>))]
[JsonSerializable(typeof(List<ImportedGame>))]
[JsonSerializable(typeof(SessionAnswer))]
[JsonSerializable(typeof(MatchAnswer))]
[JsonSerializable(typeof(UploadedSave))]
[JsonSerializable(typeof(List<ServerSave>))]
[JsonSerializable(typeof(LinkedPc))]
[JsonSerializable(typeof(List<SiteCatalogGame>))]
[JsonSerializable(typeof(SiteGame))]
[JsonSerializable(typeof(SiteSteam))]
[JsonSerializable(typeof(List<SteamOwnedGame>))]
[JsonSerializable(typeof(SteamImported))]
[JsonSerializable(typeof(List<SitePc>))]
[JsonSerializable(typeof(SiteStorage))]
[JsonSerializable(typeof(CareerAnswer))]
[JsonSerializable(typeof(SitePlayTime))]
[JsonSerializable(typeof(SteamRecordAnswer))]
[JsonSerializable(typeof(SitePage))]
[JsonSerializable(typeof(SiteGameAchievements))]
[JsonSerializable(typeof(List<SiteRecentAchievement>))]
[JsonSerializable(typeof(List<SiteGeneralAchievement>))]
[JsonSerializable(typeof(List<SiteMedal>))]
[JsonSerializable(typeof(SiteProgress))]
[JsonSerializable(typeof(LibraryCache.Kept<LibrarySnapshot>))]
[JsonSerializable(typeof(LibraryCache.Kept<GameSnapshot>))]
[JsonSerializable(typeof(AchievementLooks.Data))]
[JsonSerializable(typeof(CopyManifest))]
internal sealed partial class WebJson : JsonSerializerContext
{
    /// <exception cref="NotSupportedException">The type was left out above.</exception>
    public static JsonTypeInfo<T> Of<T>() => (JsonTypeInfo<T>)Of(typeof(T));

    /// <exception cref="NotSupportedException">The type was left out above.</exception>
    public static JsonTypeInfo Of(Type type) =>
        Default.GetTypeInfo(type) ?? throw new NotSupportedException($"No JSON code was generated for {type.Name}.");
}

/// <summary><c>outbox.json</c>.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(Outbox.OutboxFile))]
[JsonSerializable(typeof(List<PendingChange>))]
[JsonSerializable(typeof(List<LostChange>))]
internal sealed partial class OutboxJson : JsonSerializerContext;

/// <summary><c>state.json</c> and <c>copies.json</c>. Every enum in them has to be listed here, to be written by name.</summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web, RespectNullableAnnotations = true, WriteIndented = true,
    Converters =
    [
        typeof(NamedEnum<LocalGameStatus>), typeof(NamedEnum<GameStore>), typeof(NamedEnum<HeroicRunner>),
        typeof(NamedEnum<SaveChoiceKind>), typeof(NamedEnum<SaveFlaw>), typeof(NamedEnum<SteamReading>),
        typeof(NamedEnum<EpicFailure>), typeof(NamedEnum<CopyKind>), typeof(NamedEnum<CopyWait>),
    ])]
[JsonSerializable(typeof(LocalState.StateFile))]
[JsonSerializable(typeof(IReadOnlyList<RemovedGame>))]
[JsonSerializable(typeof(CopyIndex.IndexFile))]
internal sealed partial class FileJson : JsonSerializerContext;

/// <summary>The list of releases of the repository.</summary>
[JsonSerializable(typeof(ReleaseSource.Release[]))]
internal sealed partial class PlainJson : JsonSerializerContext;

/// <summary>By name in camel case, and never a number.</summary>
internal sealed class NamedEnum<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where T : struct, Enum;
