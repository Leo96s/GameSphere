using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace GameSphere_desktop.Storage;

/// <summary>Keeps the images of one host in this PC. One that fails is only missing.</summary>
public sealed class CoverCache
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private const int MaxAtOnce = 4;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);
    private readonly string _folder;
    private readonly string _host;
    private readonly Lock _gate = new();
    private int _generation;
    private readonly HttpClient _client;
    private readonly TimeProvider _clock;
    private readonly IErrorLog _log;
    private readonly SemaphoreSlim _turns = new(MaxAtOnce);
    // One for each cover, because Windows may refuse two writes of the same file at once.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _covers = new();

    /// <param name="handler">Must not follow redirects, as <see cref="Sync.HttpHandlers.ForCovers"/>.</param>
    public CoverCache(
        DataFolder folder, HttpMessageHandler handler, TimeProvider clock, IErrorLog log, string name = "covers",
        string host = "images.igdb.com")
    {
        _folder = folder.FilePath(name);
        _host = host;
        _client = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _clock = clock;
        _log = log;
    }

    /// <summary>The path of the image in this PC, or null when there is none.</summary>
    public async Task<string?> GetAsync(string? coverUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(coverUrl, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
            || address.Host != _host || !address.IsDefaultPort || address.UserInfo.Length > 0)
        {
            return null;
        }

        var path = Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri))));
        if (File.Exists(path))
        {
            return path;
        }

        // Before any wait, so that what was asked for before a Clear is never kept after it.
        var generation = Volatile.Read(ref _generation);
        var cover = _covers.GetOrAdd(path, _ => new SemaphoreSlim(1));
        await cover.WaitAsync(cancellationToken);
        try
        {
            // Another request may have brought it while this one waited.
            if (!File.Exists(path) && generation == Volatile.Read(ref _generation))
            {
                await BringAsync(address, path, generation, cancellationToken);
            }

            // Cleared while it was coming.
            return File.Exists(path) ? path : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _log.Write("CoverCache", exception);
            return null;
        }
        finally
        {
            cover.Release();
        }
    }

    /// <summary>Deletes every image kept, and drops what is still coming.</summary>
    /// <returns>False when something could not be deleted.</returns>
    public bool Clear()
    {
        lock (_gate)
        {
            _generation++;
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // Nothing was kept.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.Write("CoverCache.Clear", exception);
                return false;
            }

            return true;
        }
    }

    private async Task BringAsync(Uri address, string path, int generation, CancellationToken cancellationToken)
    {
        await _turns.WaitAsync(cancellationToken);
        try
        {
            var image = await DownloadAsync(address, cancellationToken);
            lock (_gate)
            {
                if (generation == _generation)
                {
                    Directory.CreateDirectory(_folder);
                    AtomicFile.Write(path, image);
                }
            }
        }
        finally
        {
            _turns.Release();
        }
    }

    private async Task<byte[]> DownloadAsync(Uri address, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(TimeLimit, _clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, either.Token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(MaxBytes, either.Token);
        var image = await response.Content.ReadAsByteArrayAsync(either.Token);
        return image.Length > 0 ? image : throw new IOException("The cover is empty.");
    }
}
