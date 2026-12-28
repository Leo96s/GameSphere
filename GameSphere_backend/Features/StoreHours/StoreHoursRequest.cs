using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.StoreHours;

/// <summary>Who counted a total that the app of a PC sends.</summary>
[JsonConverter(typeof(HoursStoreConverter))]
public enum HoursStore
{
    /// <summary>The Epic account.</summary>
    Epic,

    /// <summary>The Heroic launcher of that PC. It has no source of its own.</summary>
    Heroic,
}

/// <summary>Only the two names. The usual converter of enums also takes numbers and lists of names.</summary>
public sealed class HoursStoreConverter : JsonConverter<HoursStore>
{
    public override HoursStore Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "epic" => HoursStore.Epic,
            "heroic" => HoursStore.Heroic,
            _ => throw new JsonException(),
        };

    public override void Write(Utf8JsonWriter writer, HoursStore value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == HoursStore.Epic ? "epic" : "heroic");
}

public sealed class StoreHoursRequest
{
    [Required]
    public HoursStore? Store { get; set; }

    [Required, Range(0, PlayTimeRecord.MaxMinutes)]
    public int? Minutes { get; set; }
}
