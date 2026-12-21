#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Saves;

namespace GameSphere_backend.Tests.Infrastructure;

/// <summary>Storage for tests that do not look at the disk.</summary>
public sealed class InMemorySaveStorage : ISaveStorage
{
    private readonly ConcurrentDictionary<Guid, byte[]> _files = new();

    public async Task WriteAsync(Guid key, Stream content, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        _files[key] = copy.ToArray();
    }

    public Stream? OpenRead(Guid key) => _files.TryGetValue(key, out var content) ? new MemoryStream(content) : null;

    public void Delete(Guid key) => _files.TryRemove(key, out _);
}
