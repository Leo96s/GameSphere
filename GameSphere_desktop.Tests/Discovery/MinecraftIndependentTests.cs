using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;
using System.IO.Compression;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Written from the contract, A, B1 and C1: discovery, hostile files and the token.</summary>
public sealed class MinecraftIndependentTests : IDisposable
{
    private const string Token = "made-up-token-7f3a";
    private readonly MinecraftFiles _files = new();

    public void Dispose() => _files.Dispose();

    private IReadOnlyList<MinecraftWorld> Worlds() =>
        new MinecraftWorlds(_files.Folders, _files.Log).Find(TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("java", "--accessToken", Token)]
    [InlineData("java", "--accessToken=" + Token)]
    [InlineData("java", "--gameDir", "--accessToken", Token)]
    [InlineData("java", "--gameDir", "--accessToken=" + Token)]
    [InlineData("java", "--accessToken")]
    [InlineData("java", "Main", "--accessToken", Token, "--gameDir", "/games/mc", "--accessToken", Token)]
    [InlineData("java", "--session", "token:" + Token)]
    [InlineData("java --accessToken " + Token + " Main")]
    [InlineData("bash", "/usr/bin/gamemoderun", "java", "--accessToken", Token)]
    [InlineData("flatpak-spawn", "java", "--accessToken=" + Token)]
    [InlineData("sh", "-c", "exec java --accessToken=" + Token)]
    public void No_form_of_the_token_is_kept(params string[] arguments)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Reads the /proc of Linux.");
        var folder = _files.At($"proc-{Guid.NewGuid():N}/7");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "cmdline"), string.Join('\0', arguments) + "\0");
        File.CreateSymbolicLink(
            Path.Combine(folder, "exe"), arguments[0].StartsWith("java", StringComparison.Ordinal) ? "/usr/bin/java" : "/usr/bin/x");

        var program = Assert.Single(new SystemPrograms(Path.GetDirectoryName(folder)!).Current());

        Assert.DoesNotContain(program.Arguments, argument => argument.Contains(Token, StringComparison.Ordinal));
        Assert.DoesNotContain(Token, program.ToString());
    }

    [Fact]
    public void Windows_places_give_the_four_launchers()
    {
        var appData = _files.At("AppData/Roaming");
        Directory.CreateDirectory(Path.Combine(appData, ".minecraft"));
        Directory.CreateDirectory(Path.Combine(appData, "com.modrinth.theseus", "profiles", "Old"));
        Directory.CreateDirectory(Path.Combine(appData, "PrismLauncher", "instances", "p", "minecraft"));
        Directory.CreateDirectory(_files.At("curseforge/minecraft/Instances/c"));

        var found = new MinecraftFolders(_files.Home, appData, isWindows: true, _files.Log).Current();

        Assert.Equal(
            [MinecraftLauncher.Official, MinecraftLauncher.Modrinth, MinecraftLauncher.Prism, MinecraftLauncher.CurseForge],
            found.Select(folder => folder.Launcher));
    }

    [Fact]
    public void A_link_that_leaves_a_launcher_is_not_followed_and_one_inside_counts_once()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links needs a right that the machine may not have.");
        var profiles = _files.At(".local/share/ModrinthApp/profiles");
        Directory.CreateDirectory(Path.Combine(profiles, "Real"));
        Directory.CreateDirectory(_files.At("private"));
        Directory.CreateSymbolicLink(Path.Combine(profiles, "Out"), _files.At("private"));
        Directory.CreateSymbolicLink(Path.Combine(profiles, "Again"), Path.Combine(profiles, "Real"));

        var folder = Assert.Single(_files.Folders.Current());

        Assert.Equal(Path.Combine(profiles, "Real"), folder.Path);
    }

    [Fact]
    public void Broken_launcher_files_leave_the_rest()
    {
        _files.Write(".minecraft/launcher_profiles.json",
            """{"profiles":{"a":5,"b":{"gameDir":7},"c":{"gameDir":"relative"},"d":{"gameDir":"/nowhere/at/all"}}}""");
        _files.Write(".local/share/PrismLauncher/prismlauncher.cfg", "[General]\nInstanceDir=\0bad\n");
        Directory.CreateDirectory(_files.At(".local/share/ModrinthApp/profiles/Fabric"));
        _files.Write("curseforge/minecraft/Instances/big/minecraftinstance.json", "{\"name\":\"" + new string('x', 20_000_000) + "\"}");

        var found = _files.Folders.Current();

        Assert.Equal([".minecraft", "Fabric", "big"], found.Select(folder => folder.Instance));
    }

    public static TheoryData<string> Hostile => ["huge", "deep", "truncated", "long list", "negative array", "wrong types", "not compound", "empty"];

    [Theory]
    [MemberData(nameof(Hostile))]
    public void A_hostile_level_is_a_world_with_the_name_of_its_folder(string kind)
    {
        var data = new MemoryStream();
        void Bytes(params byte[] bytes) => data.Write(bytes);
        // A root compound with an empty name.
        Bytes(10, 0, 0);
        switch (kind)
        {
            case "huge":
                Bytes(7, 0, 1, (byte)'a', 3, 0, 0, 0);
                data.Write(new byte[50 * 1024 * 1024]);
                Bytes(0);
                break;
            case "deep":
                for (var i = 0; i < 100_000; i++)
                {
                    Bytes(10, 0, 1, (byte)'a');
                }

                break;
            case "truncated":
                Bytes(10, 0, 4, (byte)'D', (byte)'a');
                break;
            case "long list":
                Bytes(9, 0, 1, (byte)'a', 1, 0x7F, 0xFF, 0xFF, 0xFF, 0);
                break;
            case "negative array":
                Bytes(12, 0, 1, (byte)'a', 0xFF, 0xFF, 0xFF, 0xFF, 0);
                break;
            case "wrong types":
                // Data is a number and there is no name.
                Bytes(3, 0, 4, (byte)'D', (byte)'a', (byte)'t', (byte)'a', 0, 0, 0, 1, 0);
                break;
            case "not compound":
                data.SetLength(0);
                Bytes(8, 0, 0, 0, 0);
                break;
            default:
                data.SetLength(0);
                break;
        }

        var world = _files.At(".minecraft/saves/the folder");
        Directory.CreateDirectory(world);
        using (var gzip = new GZipStream(File.Create(Path.Combine(world, "level.dat")), CompressionMode.Compress))
        {
            gzip.Write(data.ToArray());
        }

        Assert.Equal("the folder", Assert.Single(Worlds()).Name);
    }

    [Fact]
    public void Hostile_statistics_and_names_do_not_hide_the_worlds()
    {
        var world = _files.World(".minecraft", "w", "  Name\twith\ncontrols  ", seed: 1);
        _files.Write(".minecraft/saves/w/stats/a.json", "[1,2,3]");
        _files.Write(".minecraft/saves/w/players/stats/b.json", new string('[', 100_000));

        var found = Assert.Single(Worlds());

        Assert.Equal(2, found.Players.Count);
        Assert.DoesNotContain(found.Name, char.IsControl);
        Assert.Equal(world, found.Path);
    }

    [Fact]
    public void Two_launchers_with_the_same_world_path_give_it_once()
    {
        _files.World(".minecraft", "w", "W", seed: 1);
        _files.Write(".minecraft/launcher_profiles.json",
            """{"profiles":{"a":{"gameDir":DIR}}}""".Replace("DIR", System.Text.Json.JsonSerializer.Serialize(_files.At(".minecraft/"), TestJson.Plain)));

        Assert.Single(_files.Folders.Current());
        Assert.Single(Worlds());
    }

    [Fact]
    public void In_a_world_with_many_players_the_one_who_played_is_still_read()
    {
        var world = _files.World(".minecraft", "w", "W", seed: 1);
        for (var i = 0; i < 150; i++)
        {
            _files.Stats(world, $"{i:x8}-guest");
        }

        var played = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        _files.Stats(world, "ffffffff-me", played);

        var found = Assert.Single(Worlds());

        Assert.True(found.ChangedSince(new DateTimeOffset(played.AddMinutes(-1))));
        Assert.Contains(found.Players, player => player.Id == "ffffffff-me");
    }
}
