using System.Diagnostics;
using System.Text;

namespace GameSphere_desktop.Storage;

/// <summary>Notes the date, the place and the type of each error. The message stays out because it can hold private data.</summary>
public sealed class FileErrorLog(DataFolder folder, TimeProvider clock) : IErrorLog
{
    private const int MaxBytes = 1024 * 1024;
    private readonly Lock _gate = new();
    private readonly string _path = folder.FilePath("app.log");

    public void Write(string where, Exception error)
    {
        var line = Encoding.UTF8.GetBytes($"{clock.GetUtcNow():yyyy-MM-ddTHH:mm:ssZ} {where} {error.GetType().FullName}\n");
        lock (_gate)
        {
            try
            {
                var file = new FileInfo(_path);
                if (file.Exists && file.Length + line.Length > MaxBytes)
                {
                    File.Move(_path, _path + ".old", overwrite: true);
                }

                File.AppendAllBytes(_path, line);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Failing to note an error must not cause another one.
                Trace.WriteLine($"The log could not be written: {exception.GetType().Name}");
            }
        }
    }
}
