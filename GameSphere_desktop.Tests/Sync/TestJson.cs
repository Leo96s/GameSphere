using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>
/// What the tests write and read for their own use, by reflection. It is off by default, so that the app only passes with the
/// JSON code that was generated for it.
/// </summary>
internal static class TestJson
{
    public static JsonSerializerOptions Plain { get; } = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    public static JsonSerializerOptions Web { get; } =
        new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
}
