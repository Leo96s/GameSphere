using GameSphere_desktop.Storage;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Storage;

public sealed class FileErrorLogTests : IDisposable
{
    private readonly TemporaryData _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public void It_notes_the_type_of_the_error_and_never_its_text()
    {
        new FileErrorLog(_data.Folder, new ManualClock()).Write("Somewhere", new InvalidOperationException("gsd_secret", new IOException("gsd_secret")));

        var line = Assert.Single(File.ReadAllLines(_data.Folder.FilePath("app.log")));
        Assert.Contains("2026-12-23T10:00:00Z Somewhere System.InvalidOperationException", line);
        Assert.Empty(_data.FilesWith("gsd_secret"));
    }

    [Fact]
    public async Task Many_threads_write_whole_lines()
    {
        var log = new FileErrorLog(_data.Folder, new ManualClock());

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var index = 0; index < 50; index++)
            {
                log.Write("Somewhere", new IOException());
            }
        }, TestContext.Current.CancellationToken)));

        var lines = File.ReadAllLines(_data.Folder.FilePath("app.log"));
        Assert.Equal(400, lines.Length);
        Assert.Single(lines.Distinct());
    }

    [Fact]
    public void Failing_to_note_an_error_does_not_cause_another()
    {
        Directory.CreateDirectory(_data.Folder.FilePath("app.log"));

        Assert.Null(Record.Exception(() => new FileErrorLog(_data.Folder, new ManualClock()).Write("Somewhere", new IOException())));
    }
}
