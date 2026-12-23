using System.Diagnostics;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>The limits of one automatic reading. Passing one stops the reading and the save stays without a reader.</summary>
internal sealed class ReadBudget(TimeSpan maxTime)
{
    public const int MaxDepth = 64;
    private const int MaxValues = 200_000;
    private const long MaxLayerBytes = 32 * 1024 * 1024;
    private readonly long _start = Stopwatch.GetTimestamp();
    private long _produced;

    public void CheckTime()
    {
        if (Stopwatch.GetElapsedTime(_start) > maxTime)
        {
            throw new ReadLimitException();
        }
    }

    /// <summary>Counts the bytes that each layer gives, as they come out, whatever size the file declares.</summary>
    public void Produced(int bytes)
    {
        _produced += bytes;
        if (_produced > MaxLayerBytes)
        {
            throw new ReadLimitException();
        }
    }

    /// <summary>Before bytes are made that are only counted when they are written.</summary>
    public void CheckRoom(long bytes)
    {
        if (_produced + bytes > MaxLayerBytes)
        {
            throw new ReadLimitException();
        }
    }

    /// <param name="count">How many values the current interpretation has seen.</param>
    public void Values(int count)
    {
        if (count > MaxValues)
        {
            throw new ReadLimitException();
        }

        if ((count & 1023) == 0)
        {
            CheckTime();
        }
    }
}

internal sealed class ReadLimitException : Exception;
