using System.Text.Json;
using System.Text.Json.Serialization;
using GameSphere_desktop.RocketLeague;

namespace GameSphere_desktop.Sync;

/// <param name="Language">Null until one is chosen, which means that of the system.</param>
/// <param name="Folders">The folders that the person added to the search.</param>
/// <param name="TrayNoticeShown">The person already knows that closing the window leaves the app in the tray.</param>
/// <param name="HasSearched">A first search was already made, so the app can search by itself.</param>
/// <param name="NoticesOff">The person does not want notices after playing. Off by default, so an old file keeps them.</param>
/// <param name="CopiesFolder">Where the full copies go. Null is the folder <c>copies</c> of the app.</param>
/// <param name="CopiesPerItem">How many copies of each world or save are kept.</param>
/// <param name="CopiesMaxGb">The most space that all the copies can take.</param>
/// <param name="AutostartAsked">The person already answered whether the app opens with the system.</param>
/// <param name="KnownVersion">The last version of the app that the person was told about, or the first one.</param>
/// <param name="UpdatingTo">The version being installed, to know at the next opening whether it was.</param>
/// <param name="LastUpdateCheck">When a new version was last looked for and the answer came.</param>
/// <param name="UsedCopyFolders">Folders chosen for the copies, also those left, so that their copies are found again.</param>
public sealed record AppSettings(
    string? Language, [property: JsonConverter(typeof(ServerAddressConverter))] ServerAddress Address, IReadOnlyList<string> Folders,
    bool TrayNoticeShown = false, bool HasSearched = false, bool NoticesOff = false,
    string? CopiesFolder = null, int CopiesPerItem = 3, int CopiesMaxGb = 10, IReadOnlyList<string>? UsedCopyFolders = null,
    bool AutostartAsked = false, string? KnownVersion = null, string? UpdatingTo = null, DateTimeOffset? LastUpdateCheck = null,
    RocketLeagueSettings? RocketLeague = null)
{
    public static AppSettings Default { get; } = new(null, ServerAddress.Default, []);
}

/// <summary>An address that is not allowed becomes the default one, to which no other key belongs.</summary>
internal sealed class ServerAddressConverter : JsonConverter<ServerAddress>
{
    public override ServerAddress Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ServerAddress.TryParse(reader.GetString(), out var address) ? address : ServerAddress.Default;

    public override void Write(Utf8JsonWriter writer, ServerAddress value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
