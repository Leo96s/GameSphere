using System.Text.Json;
using System.Text.Json.Serialization;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>A library with what the background work leaves in it, and the saves in a temporary folder.</summary>
internal static class BackgroundScene
{
    public const string Long = "The Legend of Heroes: Trails through Daybreak II";
    private const string LongName =
        "SaveData_Perfil-principal_Capitulo-07_Depois-da-tempestade_2026-12-19_18-05-33_automatico.sav";

    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Hades is open in no program; each game shows one thing that can happen.</summary>
    public static async Task<TestDesk> OpenAsync(Texts? texts = null, Func<IReadOnlyList<LocalGame>, IReadOnlyList<LocalGame>>? change = null,
        MinecraftFiles? minecraft = null)
    {
        var data = new TemporaryData();
        var folder = data.Folder.FilePath("game-saves");
        IReadOnlyList<LocalGame> games =
        [
            Game("Hades", 1) with { LastSession = Session(91) with { Achievements = 1, Xp = 100 }, SaveSentAt = Now.AddDays(-8),
                SaveChoice = File(folder, "Hades", "user1.dat") },
            Game("Dave the Diver", 2) with { LastSession = Session(72), SaveQuestion =
                [Candidate(folder, "dave/SteamSData/GameSave_00_GD.sav", true), Candidate(folder, "dave/SteamSData/SaveOptions_GD.sav", true)] },
            Game("The Last of Us Part I", 3) with { LastSession = Session(105), SaveQuestion =
                [.. new[] { "AUTOSAVE00", "SAVEFILE03", "AUTOSAVE01" }.Select(slot => Candidate(folder, $"tlou/savedata/{slot}/USR-DATA", true))] },
            Game(Long, 4) with { LastSession = Session(184), SaveQuestion =
                [Candidate(folder, "trails/FalcomGames/Perfis/Rita Marques/Partidas guardadas/Automaticas/" + LongName, true),
                    Candidate(folder, "trails/FalcomGames/Perfis/Rita Marques/system_common_progress_index.dat", false)] },
            Game("Elden Ring", 5) with { LastSession = Session(126), SaveChoice = File(folder, "Elden", "ER0000.sl2"),
                SaveRefusal = "storage_full" },
            Game("Stardew Valley", 6) with { LastSession = Session(64) with { IsSaveUnchanged = true },
                SaveChoice = File(folder, "Stardew", "Rita_318204") },
            Game("Celeste", 7) with { LastSession = Session(26), SaveChoice = new SaveChoice(SaveChoiceKind.None, null) },
            Game("Portal 2", 8),
        ];
        games = change?.Invoke(games) ?? games;
        Write(data, games);
        var desk = new TestDesk(data, texts, minecraft: minecraft);
        foreach (var game in games.Where(game => game is { Status: LocalGameStatus.InLibrary, GameId: not null }))
        {
            desk.Library.Owned[game.Title] = game.GameId!.Value;
        }

        await desk.StartAsync();
        return desk;
    }

    public static LocalGame Find(this TestDesk desk, string title) => desk.Kept(title);

    public static void Select(this TestDesk desk, string title) =>
        desk.Main.Library.ShowPc(desk.Main.Library.Games.Single(game => game.Title == title));

    public static async Task PlayAsync(this TestDesk desk, params string[] titles)
    {
        desk.Programs.Running =
        [
            .. titles.Select((title, index) => new RunningProgram(
                index + 1, "/steam/reaper", ["reaper", "SteamLaunch", $"AppId={desk.Kept(title).SteamAppId}"])),
        ];
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        await desk.Session.Background.TickAsync();
        // The loop of the app looks too, and what it tells is posted to the window.
        await TestDesk.Until(() => titles.All(title =>
            desk.Main.Library.Games.Single(game => game.Title == title).Activity == GameActivity.Playing));
    }

    /// <summary>Closes what is open. Its save stays being looked for, because the clock does not move on.</summary>
    public static async Task CloseGamesAsync(this TestDesk desk)
    {
        desk.Programs.Running = [];
        // The loop of the app can end a look that began before the game closed, which opens it again.
        for (var tries = 0; tries == 0 || (tries < 5 && desk.Session.Background.Playing.Count > 0); tries++)
        {
            for (var i = 0; i < 4; i++)
            {
                desk.Clock.Advance(TimeSpan.FromSeconds(5));
                await desk.Session.Background.TickAsync();
            }
        }

        // The loop of the app looks too, and what it tells is posted to the window.
        await TestDesk.Until(() => desk.Main.Library.Games.All(game => game.Activity != GameActivity.Playing));
    }

    public static void Queue(this TestDesk desk, string title, int minutes) =>
        desk.Outbox.Record(Guid.NewGuid(), desk.Kept(title).Id, Now, minutes, isOpen: false);

    public static void QueueSave(this TestDesk desk, string title) =>
        desk.Outbox.QueueSave(desk.Kept(title).Id, "save.sav", [1, 2, 3], Now, null, null);

    private static LocalGame Game(string title, int number) =>
        new(Guid.NewGuid(), title, GameStore.Steam, "/games/" + title, number, number == 8 ? null : 49 * 60, false, LocalGameStatus.InLibrary)
        {
            GameId = number,
        };

    private static LastSession Session(int minutes) => new(Now.AddHours(-3), minutes) { Key = Guid.NewGuid() };

    private static SaveChoice File(string folder, string game, string name) =>
        new(SaveChoiceKind.File, Create(folder, $"{game}/saves/{name}"));

    private static SaveCandidate Candidate(string folder, string path, bool hasSign) =>
        new(Create(folder, path), 2_200_000, Now.AddHours(-1), hasSign);

    private static string Create(string folder, string path)
    {
        var full = Path.Combine([folder, .. path.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, path);
        return full;
    }

    private static void Write(TemporaryData data, IReadOnlyList<LocalGame> games) => System.IO.File.WriteAllBytes(
        data.Folder.FilePath("state.json"),
        JsonSerializer.SerializeToUtf8Bytes(
            new { Version = 1, Settings = AppSettings.Default, Games = games },
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }, TypeInfoResolver = TestJson.Web.TypeInfoResolver }));
}
