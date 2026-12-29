using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The library of <see cref="BackgroundScene"/> with Minecraft, its worlds and the copies, all made up.</summary>
internal static class CopyScene
{
    public const string Mill = "Vale do Moinho";
    public const string Lighthouse = "Ilha do Farol";
    public const string First = "Primeiro mundo";
    public const string Big = "Stardew Valley";
    private const string Instance = ".local/share/ModrinthApp/profiles/Fabric 1.21";

    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    /// <summary>The scene, with what the screens need already read.</summary>
    /// <param name="hasWorlds">Three worlds: one copied three times, one once and one that is no longer in the game.</param>
    /// <param name="players">The mill asks who the person is.</param>
    public static async Task<TestDesk> OpenAsync(Texts? texts = null, bool hasWorlds = true, bool players = false)
    {
        var files = new MinecraftFiles();
        Directory.CreateDirectory(files.At(".minecraft"));
        var (mill, lighthouse, first) = ("", "", "");
        if (hasWorlds)
        {
            mill = files.World(Instance, "moinho", Mill);
            lighthouse = files.World(".minecraft", "farol", Lighthouse);
            first = files.World(".minecraft", "primeiro", First);
        }

        var minecraft = new LocalGame(
            Guid.NewGuid(), MinecraftSource.Title, GameStore.Minecraft, files.At(".minecraft"), null, null, false,
            LocalGameStatus.InLibrary)
        {
            GameId = 9,
            LastSession = new LastSession(Now.AddHours(-2), 78) { Key = Guid.NewGuid() },
        };
        if (players)
        {
            var written = Now.AddHours(-1).UtcDateTime;
            minecraft = minecraft with
            {
                PlayerQuestions =
                [
                    new WorldQuestion("mill", Mill,
                    [
                        new PlayerCandidate("a", files.Stats(mill, "a", written), "Rita_318", written, 118),
                        new PlayerCandidate("b", files.Stats(mill, "b", written), "TomasBlocos", written, 42),
                        new PlayerCandidate("c", files.Stats(mill, "c", written), null, written, null),
                    ]),
                ],
            };
        }

        var desk = await BackgroundScene.OpenAsync(texts, games => [.. games, minecraft], files);
        await TestDesk.Until(() => desk.Session.Library.Library is not null && !desk.Session.Library.IsReading);
        if (hasWorlds)
        {
            var worlds = await desk.Session.MinecraftWorldsAsync();
            for (var i = 0; i < 3; i++)
            {
                await desk.CopyAsync(worlds.Single(world => world.Name == Mill));
            }

            await desk.CopyAsync(worlds.Single(world => world.Name == Lighthouse));
            await desk.CopyAsync(worlds.Single(world => world.Name == First));
            Directory.Delete(first, recursive: true);
        }

        return desk;
    }

    public static CopySubject Copied(this TestDesk desk, string name) =>
        desk.Session.Copies.Subjects.Single(subject => subject.Name == name);

    /// <summary>Asks for a copy of a world and waits for the work to end, whatever the end.</summary>
    public static Task CopyAsync(this TestDesk desk, MinecraftWorld world)
    {
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        desk.Session.Copies.Request(new CopyRequest(
            world.Key, CopyKind.World, desk.Kept(MinecraftSource.Title).Id, world.Name,
            world.From.Launcher == MinecraftLauncher.Official ? world.From.Instance : "Modrinth, Fabric 1.21", world.Path));
        return desk.Session.Copies.Retry();
    }

    public static async Task<MinecraftViewModel> ShowMinecraftAsync(this TestDesk desk)
    {
        desk.Select(MinecraftSource.Title);
        var page = desk.Main.Library.Minecraft;
        await page.ReadAsync();
        return page;
    }

    public static async Task<CopiesViewModel> ShowCopiesAsync(this TestDesk desk, string world)
    {
        var minecraft = await desk.ShowMinecraftAsync();
        minecraft.Worlds.Single(row => row.Name == world).SeeCommand.Execute(null);
        return desk.Main.Library.CopiesPage;
    }

    /// <summary>The save of a game grows past what the site takes, after being copied a number of times.</summary>
    public static async Task ShowBigAsync(this TestDesk desk, int copies)
    {
        var game = desk.Kept(Big);
        var path = game.SaveChoice!.Path!;
        for (var i = 0; i < copies; i++)
        {
            desk.Clock.Advance(TimeSpan.FromMinutes(1));
            desk.Session.Copies.Request(CopyRequest.OfSave(game.Id, game.Title, path));
            await desk.Session.Copies.Retry();
        }

        using (var file = File.OpenWrite(path))
        {
            file.SetLength(SaveRules.MaxBytes + 1);
        }

        desk.Select(Big);
    }

    /// <summary>Holds the next copy, or the next saving elsewhere, in its middle.</summary>
    public static Task HoldCopyAsync(this TestDesk desk, Action start, Func<bool> isThere)
    {
        desk.CopyDisk.Reset();
        start();
        return TestDesk.Until(isThere);
    }
}
