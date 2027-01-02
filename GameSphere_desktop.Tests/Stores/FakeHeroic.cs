using GameSphere_desktop.Tests.Sync;
using System.Text.Json;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>The files of a Heroic in a temporary home folder, with a fictional session.</summary>
internal sealed class FakeHeroic : IDisposable
{
    public const string Token = "fictional-token-0123456789";
    public const string Account = "0123456789abcdef0123456789abcdef";
    public const string Native = ".config/heroic/";
    public const string Flatpak = ".var/app/com.heroicgameslauncher.hgl/config/heroic/";

    public string Home { get; } = Directory.CreateTempSubdirectory("gamesphere-tests-").FullName;

    public void Write(string relativePath, string text)
    {
        var path = Path.Combine([Home, .. relativePath.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Json(string relativePath, object value) => Write(relativePath, JsonSerializer.Serialize(value, TestJson.Plain));

    public void SignIn(DateTimeOffset until, string install = Native, string token = Token, string account = Account) =>
        Json(install + "legendaryConfig/legendary/user.json", new
        {
            access_token = token,
            account_id = account,
            expires_at = until.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
        });

    public void Played(string install = Native, params (string App, int Minutes)[] games) => Json(
        install + "store/timestamp.json", games.ToDictionary(game => game.App, game => new { totalPlayed = game.Minutes }));

    public void Version(string version, string install = Native) => Write(
        (install == Native ? ".local/state/Heroic/logs/heroic.log" : ".var/app/com.heroicgameslauncher.hgl/.local/state/Heroic/logs/heroic.log"),
        $"(10:00:00) [INFO]:  Starting the app\n(10:00:00) [INFO]:  Heroic: {version} Some name\n");

    public void Library(params (string App, string Title, bool IsExtra)[] games) => Json(Native + "store_cache/legendary_library.json", new
    {
        library = games.Select(game => new { app_name = game.App, title = game.Title, install = new { is_dlc = game.IsExtra } }),
    });

    // A window that was shown disposes the desk, and the test disposes it again.
    public void Dispose()
    {
        if (Directory.Exists(Home))
        {
            Directory.Delete(Home, recursive: true);
        }
    }
}
