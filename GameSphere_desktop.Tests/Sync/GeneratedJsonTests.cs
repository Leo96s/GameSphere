using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>
/// The app is compiled to native code and only has the JSON code that was generated. Every type with it is written as it
/// was before, with the same options, by reflection.
/// </summary>
public sealed class GeneratedJsonTests
{
    [Fact]
    public void Reflection_is_off_so_that_a_type_left_out_fails_here()
        => Assert.False(JsonSerializer.IsReflectionEnabledByDefault);

    [Theory]
    [InlineData("WebJson")]
    [InlineData("OutboxJson")]
    [InlineData("FileJson")]
    [InlineData("PlainJson")]
    public void Every_type_is_written_and_read_as_before(string name)
    {
        var type = typeof(LocalState).Assembly.GetType($"GameSphere_desktop.{name}", throwOnError: true)!;
        var context = (JsonSerializerContext)type.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var before = Before(name);
        var types = type.GetCustomAttributesData().Where(data => data.AttributeType == typeof(JsonSerializableAttribute))
            .Select(data => (Type)data.ConstructorArguments[0].Value!).ToList();
        Assert.NotEmpty(types);

        foreach (var written in types)
        {
            var info = context.GetTypeInfo(written);
            Assert.True(info is not null, written.Name);
            foreach (var isEmpty in new[] { false, true })
            {
                var value = Filled(written, isEmpty, 0);
                var expected = JsonSerializer.Serialize(value, written, before);

                Assert.Equal(expected, JsonSerializer.Serialize(value, info));
                if (!isEmpty)
                {
                    Assert.Equal(expected, JsonSerializer.Serialize(JsonSerializer.Deserialize(expected, info), info));
                }
            }
        }
    }

    [Theory]
    [InlineData("WebJson")]
    [InlineData("OutboxJson")]
    [InlineData("FileJson")]
    [InlineData("PlainJson")]
    public void A_member_that_is_missing_is_read_as_before(string name)
    {
        var type = typeof(LocalState).Assembly.GetType($"GameSphere_desktop.{name}", throwOnError: true)!;
        var context = (JsonSerializerContext)type.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var before = Before(name);
        // Only to compare: it writes a member that is missing as the null that it is.
        var shown = Before(name);
        shown.RespectNullableAnnotations = false;
        var seen = new HashSet<Type>();
        var waiting = new Stack<Type>(type.GetCustomAttributesData().Where(data => data.AttributeType == typeof(JsonSerializableAttribute))
            .Select(data => (Type)data.ConstructorArguments[0].Value!));
        var wrong = new List<string>();

        while (waiting.TryPop(out var next))
        {
            if (!seen.Add(Nullable.GetUnderlyingType(next) ?? next))
            {
                continue;
            }

            var read = Nullable.GetUnderlyingType(next) ?? next;
            var info = before.GetTypeInfo(read);
            if (info.ElementType is { } element)
            {
                waiting.Push(element);
            }

            if (info.Kind != JsonTypeInfoKind.Object)
            {
                continue;
            }

            // One that is never in the file has no generated code.
            foreach (var property in info.Properties.Where(property => property.Get is not null || property.Set is not null))
            {
                waiting.Push(property.PropertyType);
            }

            var expected = Read(() => JsonSerializer.Serialize(JsonSerializer.Deserialize("{}", info), read, shown));
            var actual = Read(() => JsonSerializer.Serialize(JsonSerializer.Deserialize("{}", context.GetTypeInfo(read)!), read, shown));
            if (expected != actual)
            {
                wrong.Add($"{read.Name}: {expected} became {actual}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    private static string Read(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return "refused";
        }
    }

    // The options that each file and the network had in 0.2.0.
    private static JsonSerializerOptions Before(string name)
    {
        var options = name == "PlainJson" ? new JsonSerializerOptions() : new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.TypeInfoResolver = new DefaultJsonTypeInfoResolver();
        options.RespectNullableAnnotations = name is "OutboxJson" or "FileJson";
        if (name == "FileJson")
        {
            options.WriteIndented = true;
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        }

        return options;
    }

    // Something in every place, or nothing in the places that can have nothing.
    private static object? Filled(Type type, bool isEmpty, int depth)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            return isEmpty ? null : Filled(inner, isEmpty, depth);
        }

        if (type == typeof(string))
        {
            return "Ás <1> & \"2\"";
        }

        if (type == typeof(bool))
        {
            return !isEmpty;
        }

        if (type.IsEnum)
        {
            return Enum.GetValues(type).Cast<object>().Last();
        }

        if (type == typeof(int) || type == typeof(long) || type == typeof(uint) || type == typeof(double))
        {
            return Convert.ChangeType(7, type);
        }

        if (type == typeof(Guid))
        {
            return Guid.Parse("11111111-1111-1111-1111-111111111111");
        }

        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.FromHours(1));
        }

        if (type == typeof(DateTime))
        {
            return new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
        }

        if (type == typeof(DateOnly))
        {
            return new DateOnly(2026, 12, 30);
        }

        if (type == typeof(JsonElement))
        {
            using var document = JsonDocument.Parse("[1]");
            return document.RootElement.Clone();
        }

        if (type == typeof(ServerAddress))
        {
            return ServerAddress.Default;
        }

        if (type.IsGenericType && type.GetGenericArguments() is [var key, var value]
            && typeof(IEnumerable).IsAssignableFrom(type))
        {
            var map = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(key, value))!;
            map.Add("Key One", Filled(value, isEmpty, depth + 1));
            return map;
        }

        if (type.IsArray || (type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type)))
        {
            var item = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
            var array = Array.CreateInstance(item, depth > 6 ? 0 : 1);
            if (array.Length > 0)
            {
                array.SetValue(Filled(item, isEmpty, depth + 1), 0);
            }

            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)
                ? Activator.CreateInstance(type, array)
                : array;
        }

        var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            // Not the one that records use to copy themselves.
            .Where(found => found.GetParameters() is not [var only] || only.ParameterType != type)
            .OrderByDescending(found => found.GetParameters().Length)
            .First();
        var made = constructor.Invoke([.. constructor.GetParameters().Select(parameter => Part(parameter, isEmpty, depth))]);
        var taken = constructor.GetParameters().Select(parameter => parameter.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var property in type.GetProperties().Where(property => property.SetMethod is { IsPublic: true } && !taken.Contains(property.Name)))
        {
            property.SetValue(made, isEmpty && new NullabilityInfoContext().Create(property).WriteState == NullabilityState.Nullable
                ? null
                : Filled(property.PropertyType, isEmpty, depth + 1));
        }

        return made;
    }

    private static object? Part(ParameterInfo parameter, bool isEmpty, int depth) =>
        isEmpty && new NullabilityInfoContext().Create(parameter).WriteState == NullabilityState.Nullable
            ? null
            : Filled(parameter.ParameterType, isEmpty, depth + 1);
}
