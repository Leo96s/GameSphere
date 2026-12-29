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

    /// <summary>The time that Steam counted for a game added to it from outside. No source of its own.</summary>
    SteamShortcut,

    /// <summary>The time that Steam counted under the official game that such a program says it is. No source of its own.</summary>
    SteamOfficial,
}

/// <summary>Only the names. The usual converter of enums also takes numbers and lists of names.</summary>
public sealed class HoursStoreConverter : JsonConverter<HoursStore>
{
    public override HoursStore Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "epic" => HoursStore.Epic,
            "heroic" => HoursStore.Heroic,
            "steam-shortcut" => HoursStore.SteamShortcut,
            "steam-official" => HoursStore.SteamOfficial,
            _ => throw new JsonException(),
        };

    public override void Write(Utf8JsonWriter writer, HoursStore value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value switch
        {
            HoursStore.Epic => "epic",
            HoursStore.Heroic => "heroic",
            HoursStore.SteamShortcut => "steam-shortcut",
            _ => "steam-official",
        });
}

public sealed class StoreHoursRequest : IValidatableObject
{
    [Required]
    public HoursStore? Store { get; set; }

    [Required, Range(0, PlayTimeRecord.MaxMinutes)]
    public int? Minutes { get; set; }

    /// <summary>Only with <see cref="HoursStore.SteamOfficial"/>: the Steam number that the program says it is. Never stored.</summary>
    [Range(1, int.MaxValue)]
    public int? SteamAppId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if ((Store == HoursStore.SteamOfficial) != (SteamAppId is not null))
        {
            yield return new ValidationResult("steamAppId goes with steam-official and only with it.", [nameof(SteamAppId)]);
        }
    }
}
