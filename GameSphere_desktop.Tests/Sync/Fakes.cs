using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Tests.Sync;

internal sealed record SentRequest(HttpMethod Method, Uri Uri, string? Authorization, string Body, CancellationToken Token)
{
    public string Path => Uri.AbsolutePath;
}

/// <summary>Answers instead of the network, and remembers what was asked.</summary>
internal sealed class FakeHandler(Func<SentRequest, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentRequest> _requests = new();

    public FakeHandler(Func<SentRequest, HttpResponseMessage> answer) : this(request => Task.FromResult(answer(request)))
    {
    }

    public IReadOnlyList<SentRequest> Requests => [.. _requests];

    /// <summary>Gives each answer once, in order, and the last one for ever.</summary>
    public static FakeHandler InOrder(params Func<HttpResponseMessage>[] answers)
    {
        var next = 0;
        return new FakeHandler(_ => answers[Math.Min(next++, answers.Length - 1)]());
    }

    public static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Error(int status, string? code = null, string? retryAfter = null)
    {
        var response = Json(code is null ? "" : $$"""{"title":"Error","status":{{status}},"code":"{{code}}"}""", (HttpStatusCode)status);
        if (retryAfter is not null)
        {
            response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
        }

        return response;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var sent = new SentRequest(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), body, cancellationToken);
        _requests.Enqueue(sent);
        return await answer(sent);
    }
}

internal sealed class MemoryKeyStore : IKeyStore
{
    public string? Saved { get; set; }

    public Exception? OnRead { get; set; }

    public Exception? OnSave { get; set; }

    public Exception? OnDelete { get; set; }

    public int Calls { get; private set; }

    public Task<string?> ReadAsync()
    {
        Calls++;
        return OnRead is null ? Task.FromResult(Saved) : Task.FromException<string?>(OnRead);
    }

    public Task SaveAsync(string key)
    {
        Calls++;
        if (OnSave is not null)
        {
            return Task.FromException(OnSave);
        }

        Saved = key;
        return Task.CompletedTask;
    }

    public Task DeleteAsync()
    {
        Calls++;
        if (OnDelete is not null)
        {
            return Task.FromException(OnDelete);
        }

        Saved = null;
        return Task.CompletedTask;
    }
}

internal sealed class MemoryLog : IErrorLog
{
    private readonly ConcurrentQueue<(string Where, Exception Error)> _entries = new();

    public IReadOnlyList<(string Where, Exception Error)> Entries => [.. _entries];

    public void Write(string where, Exception error) => _entries.Enqueue((where, error));
}

/// <summary>A data folder of its own, deleted at the end.</summary>
internal sealed class TemporaryData : IDisposable
{
    private static readonly ConcurrentBag<string> Made = [];

    // A test that does not dispose, or a write that ends after it did, would leave its folder behind for good: each
    // run filled the disk of the temporary files a bit more. TemporaryFolders takes most of them before this.
    static TemporaryData() => AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteLeft();

    /// <summary>Deletes the folders that the tests left.</summary>
    public static void DeleteLeft() => Parallel.ForEach(Made.Where(Directory.Exists), path =>
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only this one stays.
            Console.Error.WriteLine($"A folder of a test stayed: {exception.GetType().Name}");
        }
    });

    public TemporaryData()
    {
        Folder = new DataFolder(Path.Combine(Path.GetTempPath(), "gamesphere-tests", Guid.NewGuid().ToString("N")));
        Made.Add(Folder.Path);
    }

    public DataFolder Folder { get; }

    public string[] Files => Directory.GetFiles(Folder.Path, "*", SearchOption.AllDirectories);

    /// <summary>The names of the files where a text can be read.</summary>
    public string[] FilesWith(string text)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return [.. Files.Where(file => TextOf(file).Contains(text, StringComparison.Ordinal)).Select(file => Path.GetFileName(file)!)];
            }
            catch (IOException) when (watch.Elapsed < TimeSpan.FromSeconds(5))
            {
                // One of them was being written or took the place of another, so all are read again.
                Thread.Sleep(10);
            }
        }
    }

    /// <summary>Reads without getting in the way of the app, which Windows would refuse to write a file that is being read.</summary>
    /// <exception cref="IOException">The app is writing it now, on Windows.</exception>
    public static string TextOf(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.Latin1, detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }

    // A write that had already started can still end in another thread, and Windows does not delete a file in use.
    public void Dispose()
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(Folder.Path, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                && watch.Elapsed < TimeSpan.FromSeconds(5))
            {
                Thread.Sleep(10);
            }
        }
    }
}
