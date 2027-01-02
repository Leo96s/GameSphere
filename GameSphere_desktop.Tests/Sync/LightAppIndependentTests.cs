using System.Collections;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Contract A2: the generated JSON code does what version 0.2.0 did by reflection, whatever the file has.</summary>
public sealed class LightAppFilesIndependentTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _data.Dispose();

    // The options of each format as version 0.2.0 had them.
    private static JsonSerializerOptions Before(string context)
    {
        var options = context switch
        {
            "FileJson" => new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = true,
                RespectNullableAnnotations = true,
                Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
            },
            "OutboxJson" => new JsonSerializerOptions(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true },
            "PlainJson" => new JsonSerializerOptions(),
            _ => new JsonSerializerOptions(JsonSerializerDefaults.Web),
        };
        options.TypeInfoResolver = new DefaultJsonTypeInfoResolver();
        return options;
    }

    private static Type Context(string name) => typeof(LocalState).Assembly.GetType("GameSphere_desktop." + name, throwOnError: true)!;

    public static TheoryData<string, string> Types()
    {
        var found = new TheoryData<string, string>();
        foreach (var context in new[] { "WebJson", "OutboxJson", "FileJson", "PlainJson" })
        {
            foreach (var attribute in Context(context).GetCustomAttributesData()
                .Where(attribute => attribute.AttributeType == typeof(JsonSerializableAttribute)))
            {
                found.Add(context, ((Type)attribute.ConstructorArguments[0].Value!).AssemblyQualifiedName!);
            }
        }

        return found;
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void Every_type_reads_and_writes_as_by_reflection_with_members_missing_null_or_unknown(string context, string typeName)
    {
        var type = Type.GetType(typeName, throwOnError: true)!;
        var before = Before(context);
        var generated = ((JsonSerializerContext)Context(context).GetProperty("Default")!.GetValue(null)!).GetTypeInfo(type)!;
        var full = Sample(before.GetTypeInfo(type), before, 0);
        var different = new List<string>();
        // The sample has to be one that is read, or the comparison says nothing.
        Assert.DoesNotContain(Outcome(() => JsonSerializer.Serialize(JsonSerializer.Deserialize(full!.ToJsonString(), type, before), type, before)),
            new[] { "refused", "NotSupportedException", "InvalidOperationException", "ArgumentException" });

        foreach (var (what, json) in Variants(full))
        {
            var text = json?.ToJsonString() ?? "null";
            var old = Outcome(() => JsonSerializer.Serialize(JsonSerializer.Deserialize(text, type, before), type, before));
            var now = Outcome(() => JsonSerializer.Serialize(JsonSerializer.Deserialize(text, generated), generated));
            // Lists that 0.2.0 started empty and are empty again are the same; a null one is not.
            if (old != now)
            {
                different.Add($"{what}\n  0.2.0: {old}\n  now:   {now}");
            }
        }

        Assert.True(different.Count == 0, $"{different.Count} differences:\n{string.Join('\n', different.Take(6))}");
    }

    private static string Outcome(Func<string> work)
    {
        try
        {
            return work();
        }
        catch (JsonException)
        {
            return "refused";
        }
        catch (Exception error)
        {
            return error.GetType().Name;
        }
    }

    private static IEnumerable<(string, JsonNode?)> Variants(JsonNode? full)
    {
        yield return ("whole", full?.DeepClone());
        foreach (var path in Paths(full, []))
        {
            foreach (var change in new[] { "missing", "null", "unknown" })
            {
                var copy = full!.DeepClone();
                var parent = path[..^1].Aggregate(copy, (node, step) => step is string name ? node![name]! : node![(int)step]!);
                if (path[^1] is not string member)
                {
                    continue;
                }

                var holder = parent.AsObject();
                if (change == "missing")
                {
                    holder.Remove(member);
                }
                else if (change == "null")
                {
                    holder[member] = null;
                }
                else
                {
                    holder["fromAFutureVersion"] = new JsonObject { ["a"] = 1 };
                }

                yield return ($"{string.Join('.', path)} {change}", copy);
            }
        }
    }

    private static IEnumerable<object[]> Paths(JsonNode? node, object[] so)
    {
        if (node is JsonObject holder)
        {
            foreach (var (name, child) in holder)
            {
                object[] path = [.. so, name];
                yield return path;
                foreach (var deeper in Paths(child, path))
                {
                    yield return deeper;
                }
            }
        }
        else if (node is JsonArray list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                foreach (var deeper in Paths(list[i], [.. so, i]))
                {
                    yield return deeper;
                }
            }
        }
    }

    // A value with every member filled, made from what reflection knows of the type.
    private static JsonNode? Sample(JsonTypeInfo info, JsonSerializerOptions options, int depth)
    {
        var type = Nullable.GetUnderlyingType(info.Type) ?? info.Type;
        if (type == typeof(string)) { return "a"; }
        if (type == typeof(bool)) { return true; }
        if (type == typeof(Guid)) { return "22222222-2222-2222-2222-222222222222"; }
        if (type == typeof(DateTimeOffset) || type == typeof(DateTime)) { return "2026-12-30T09:00:00+00:00"; }
        if (type == typeof(DateOnly)) { return "2026-12-30"; }
        if (type == typeof(Uri) || type == typeof(ServerAddress)) { return "https://example.org/"; }
        if (type == typeof(JsonElement)) { return new JsonArray(); }
        if (type.IsEnum)
        {
            return JsonNode.Parse(JsonSerializer.Serialize(Enum.GetValues(type).GetValue(Enum.GetValues(type).Length - 1), type, options));
        }

        if (type.IsPrimitive || type == typeof(decimal)) { return 1; }
        JsonTypeInfo Of(Type found) => options.GetTypeInfo(found);
        if (info.Kind == JsonTypeInfoKind.Dictionary)
        {
            return new JsonObject { ["a"] = Sample(Of(info.ElementType!), options, depth + 1) };
        }

        if (info.Kind == JsonTypeInfoKind.Enumerable)
        {
            return depth > 6 ? new JsonArray() : new JsonArray(Sample(Of(info.ElementType!), options, depth + 1));
        }

        var holder = new JsonObject();
        if (depth <= 6)
        {
            foreach (var property in info.Properties.Where(property => property.Get is not null))
            {
                holder[property.Name] = Sample(Of(property.PropertyType), options, depth + 1);
            }
        }

        return holder;
    }

    private void Put(string name, string text) => File.WriteAllText(_data.Folder.FilePath(name), text);

    [Fact]
    public void A_queue_of_0_2_0_with_the_least_in_it_still_takes_the_answer_of_its_session()
    {
        var session = Guid.NewGuid();
        var game = Guid.NewGuid();
        Put("outbox.json", $$"""
            {"version":1,"later":true,
             "sessions":[{"key":"{{session}}","game":"{{game}}","startedAt":"2026-12-30T09:00:00+00:00","minutes":12,"sentMinutes":-1,"isOpen":false,"x":1}],
             "saves":[],"reports":[{"session":"{{session}}","game":"{{game}}","minutes":12}]}
            """);
        var outbox = new Outbox(_data.Folder, _log);
        Assert.Equal(12, Assert.Single(outbox.Sessions).Minutes);

        outbox.Accept(session, 12, [new UnlockedAchievement(1, 50)]);

        Assert.Single(Assert.Single(outbox.TakeReports()).Unlocked);
        Assert.Empty(outbox.Sessions);
    }

    [Fact]
    public void A_state_with_the_least_in_it_loads_with_no_null_lists()
    {
        var id = Guid.NewGuid();
        Put("state.json", $$"""
            {"version":1,"settings":{"address":"https://example.org","folders":[]},"stores":{},
             "games":[{"id":"{{id}}","title":"Celeste","store":"steam","path":"/games/celeste","status":"inLibrary","gameId":7}]}
            """);

        var state = new LocalState(_data.Folder, _log);

        var game = Assert.Single(state.Games);
        Assert.NotNull(game.Candidates);
        Assert.Empty(state.Stores.Sent);
        Assert.Empty(state.Stores.Brought);
        Assert.Empty(state.Stores.Missing);
        Assert.NotNull(state.Stores.Records);
        Assert.Empty(_log.Entries);
        Assert.Equal(3, state.Settings.CopiesPerItem);
        Assert.Equal(10, state.Settings.CopiesMaxGb);
        state.Save();
        Assert.Single(new LocalState(_data.Folder, _log).Games);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"version":2,"sessions":[],"saves":[],"reports":[]}""")]
    [InlineData("""{"version":1,"sessions":null,"saves":[],"reports":[]}""")]
    [InlineData("""{"version":1,"sessions":[null],"saves":[],"reports":[]}""")]
    [InlineData("""{"version":1,"sessions":[{"minutes":"many"}],"saves":[],"reports":[]}""")]
    public void A_badly_formed_queue_is_set_aside_whole(string text)
    {
        Put("outbox.json", text);

        var outbox = new Outbox(_data.Folder, _log);

        Assert.Empty(outbox.Sessions);
        Assert.Equal(text, File.ReadAllText(_data.Folder.FilePath("outbox.json.bad")));
    }

    [Fact]
    public async Task Bodies_with_nothing_in_the_optional_members_are_as_before()
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(400));
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());
        var token = TestContext.Current.CancellationToken;
        var web = TestJson.Web;

        await Assert.ThrowsAsync<ApiException>(() => api.AddGameAsync(
            new NewGame("Ç \"x\"", "", [], null, SiteCardColor.Sea, SiteGameStatus.Playing, null), token));
        Assert.Equal(
            JsonSerializer.Serialize(new
            {
                Title = "Ç \"x\"", Description = "", Genres = Array.Empty<string>(), ReleaseDate = (DateOnly?)null,
                cardColor = "sea", status = "playing", CatalogId = (int?)null,
            }, web),
            handler.Requests[^1].Body);

        await Assert.ThrowsAsync<ApiException>(() => api.SendContactAsync(
            new ContactMessage(ContactSubject.Bug, null, null, "olá", false), token));
        Assert.Equal(
            JsonSerializer.Serialize(
                new { subject = "bug", GameId = (int?)null, SaveId = (int?)null, Message = "olá", IncludeSave = false }, web),
            handler.Requests[^1].Body);
    }
}
