using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class MinecraftTests : IDisposable
{
    private readonly MinecraftFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public void Every_launcher_gives_its_game_folders()
    {
        var elsewhere = _files.At("elsewhere/mine");
        Directory.CreateDirectory(elsewhere);
        _files.Write(".minecraft/launcher_profiles.json",
            """{"profiles":{"a":{"name":"Outro","gameDir":DIR},"b":{"name":"Sem pasta"}}}"""
                .Replace("DIR", System.Text.Json.JsonSerializer.Serialize(elsewhere, TestJson.Plain)));
        Directory.CreateDirectory(_files.At(".local/share/ModrinthApp/profiles/Fabric"));
        Directory.CreateDirectory(_files.At(".var/app/com.modrinth.ModrinthApp/data/ModrinthApp/profiles/Flat"));
        Directory.CreateDirectory(_files.At(".local/share/PrismLauncher/instances/one/minecraft"));
        _files.Write(".local/share/PrismLauncher/instances/one/instance.cfg", "[General]\nname=Survival\n");
        _files.Write(".var/app/org.prismlauncher.PrismLauncher/data/PrismLauncher/prismlauncher.cfg",
            $"[General]\nInstanceDir={_files.At("moved")}\n");
        Directory.CreateDirectory(_files.At("moved/two/.minecraft"));
        _files.Write("Documents/curseforge/minecraft/Instances/pack/minecraftinstance.json", """{"name":"Big Pack"}""");

        var found = _files.Folders.Current();

        Assert.Equal(
            [
                (MinecraftLauncher.Official, ".minecraft"), (MinecraftLauncher.Official, "Outro"), (MinecraftLauncher.Modrinth, "Fabric"),
                (MinecraftLauncher.Modrinth, "Flat"), (MinecraftLauncher.Prism, "Survival"), (MinecraftLauncher.Prism, "two"),
                (MinecraftLauncher.CurseForge, "Big Pack"),
            ],
            found.Select(folder => (folder.Launcher, folder.Instance)));
    }

    [Fact]
    public void A_bad_file_leaves_out_only_what_it_says_and_the_same_folder_counts_once()
    {
        _files.Write(".minecraft/launcher_profiles.json", "{ not json");
        _files.Write("curseforge/minecraft/Instances/pack/minecraftinstance.json", "[");

        var found = _files.Folders.Current();

        Assert.Equal([".minecraft", "pack"], found.Select(folder => folder.Instance));
        Assert.NotEmpty(_files.Log.Entries);
        Assert.DoesNotContain(_files.Log.Entries, entry => entry.Where.Contains(_files.Home));
    }

    [Fact]
    public void It_is_one_game_and_there_is_none_without_a_folder()
    {
        var source = new MinecraftSource(_files.Folders);
        SearchPlace[] places = [new(_files.Home, PlaceKind.Home)];
        Assert.Empty(source.Find(places, TestContext.Current.CancellationToken));

        Directory.CreateDirectory(_files.At(".minecraft"));
        Directory.CreateDirectory(_files.At(".local/share/ModrinthApp/profiles/Fabric"));

        var game = Assert.Single(source.Find(places, TestContext.Current.CancellationToken));
        Assert.Equal(("Minecraft: Java Edition", GameStore.Minecraft, _files.At(".minecraft")), (game.Title, game.Store, game.Path));
    }

    [Fact]
    public void A_folder_of_a_launcher_or_an_instance_is_not_a_loose_game()
    {
        _files.Write("chosen/PrismLauncher/prismlauncher.exe", "MZ");
        _files.Write("chosen/pack/minecraftinstance.json", "{}");
        _files.Write("chosen/pack/run.exe", "MZ");
        _files.Write("chosen/Game/game.exe", "MZ");

        var found = new FolderSource(_files.Log).Find([new SearchPlace(_files.At("chosen"), PlaceKind.Folder)], TestContext.Current.CancellationToken);

        Assert.Equal("Game", Assert.Single(found).Title);
    }

    [Fact]
    public void Worlds_have_the_name_of_the_game_and_statistics_of_both_layouts()
    {
        var old = _files.World(".minecraft", "old", "Vale do Moinho", seed: 1);
        _files.Stats(old, "aaa");
        var recent = _files.World(".minecraft", "new folder", null);
        _files.Stats(recent, "bbb", folder: "players/stats");

        var worlds = new MinecraftWorlds(_files.Folders, _files.Log).Find(TestContext.Current.CancellationToken);

        Assert.Equal(
            [("Vale do Moinho", "aaa"), ("new folder", "bbb")],
            worlds.Select(world => (world.Name, Assert.Single(world.Players).Id)).OrderBy(world => world.Item2));
    }

    [Fact]
    public void A_new_world_with_the_name_of_a_deleted_one_is_another_world()
    {
        var worlds = new MinecraftWorlds(_files.Folders, _files.Log);
        _files.World(".minecraft", "w", "W", seed: 1);
        var first = Assert.Single(worlds.Find(TestContext.Current.CancellationToken)).Key;

        _files.World(".minecraft", "w", "W", seed: 2);

        Assert.NotEqual(first, Assert.Single(worlds.Find(TestContext.Current.CancellationToken)).Key);
    }

    [Fact]
    public void A_damaged_level_still_is_a_world_with_the_name_of_its_folder()
    {
        _files.Write(".minecraft/saves/broken/level.dat", "not gzip");

        var world = Assert.Single(new MinecraftWorlds(_files.Folders, _files.Log).Find(TestContext.Current.CancellationToken));

        Assert.Equal("broken", world.Name);
    }
}
