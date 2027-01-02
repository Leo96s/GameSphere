using GameSphere_desktop.Discovery;
using GameSphere_desktop.Tests.Sync;
using System.Text;
using System.Text.Json;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>A temporary folder that stands for the disks of a PC. Nothing outside it is ever read.</summary>
public abstract class DiscoveryTest : IDisposable
{
    protected const int MaxFileBytes = 16 * 1024 * 1024;

    protected DiscoveryTest()
    {
        Root = Path.GetFullPath(Directory.CreateTempSubdirectory("gamesphere-tests-").FullName);
        Disk = Place("disk", PlaceKind.Disk);
        Home = Place("home", PlaceKind.Home);
    }

    protected string Root { get; }

    protected SearchPlace Disk { get; }

    protected SearchPlace Home { get; }

    protected RecordingLog Log { get; } = new();

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Directory.Delete(Root, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Paths in the tests are written with "/" and start at the temporary folder.</summary>
    protected string At(string relativePath) => Path.Combine([Root, .. relativePath.Split('/')]);

    protected SearchPlace Place(string relativePath, PlaceKind kind) => new(Folder(relativePath), kind);

    protected string Folder(string relativePath) => Directory.CreateDirectory(At(relativePath)).FullName;

    protected string Write(string relativePath, string text) => Write(relativePath, Encoding.UTF8.GetBytes(text));

    protected string Write(string relativePath, byte[] bytes)
    {
        var path = At(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    protected string Json(string relativePath, object value) => Write(relativePath, JsonSerializer.Serialize(value, TestJson.Plain));

    /// <summary>A valid start followed by enough to pass the limit, without using that much memory.</summary>
    protected void Enlarge(string path, long length)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write);
        stream.SetLength(length);
    }

    protected string Program(string relativePath) => Write(relativePath, "MZ");

    protected static List<FoundGame> Search(IGameSource source, params SearchPlace[] places) => [.. source.Find(places, Token)];

    protected static string[] Titles(IEnumerable<FoundGame> games) => [.. games.Select(game => game.Title).Order(StringComparer.Ordinal)];

    protected static void OnlyOnLinux(string reason) => Assert.SkipUnless(OperatingSystem.IsLinux(), reason);

    protected void AssertLogged() => Assert.NotEmpty(Log.Entries);

    protected sealed class FakeRegistry(params RegisteredGame[] games) : IStoreRegistry
    {
        public IReadOnlyList<RegisteredGame> Games(GameStore store) => games;
    }
}

public sealed class RecordingLog : IErrorLog
{
    public List<(string Where, Exception Error)> Entries { get; } = [];

    public void Write(string where, Exception error)
    {
        lock (Entries)
        {
            Entries.Add((where, error));
        }
    }
}
