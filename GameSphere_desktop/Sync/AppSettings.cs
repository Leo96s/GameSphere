using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameSphere_desktop.Sync;

/// <param name="Language">Null until one is chosen, which means that of the system.</param>
/// <param name="Folders">The folders that the person added to the search.</param>
/// <param name="TrayNoticeShown">The person already knows that closing the window leaves the app in the tray.</param>
/// <param name="HasSearched">A first search was already made, so the app can search by itself.</param>
/// <param name="NoticesOff">The person does not want notices after playing. Off by default, so an old file keeps them.</param>
public sealed record AppSettings(
    string? Language, [property: JsonConverter(typeof(ServerAddressConverter))] ServerAddress Address, IReadOnlyList<string> Folders,
    bool TrayNoticeShown = false, bool HasSearched = false, bool NoticesOff = false)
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
