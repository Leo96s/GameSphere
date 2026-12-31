using System.Net;
using System.Net.Sockets;

namespace GameSphere_desktop.RocketLeague;

/// <summary>Reads the game on this PC. It never writes to the connection.</summary>
public static class StatsReader
{
    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    /// <summary>Until cancelled, connects again with longer waits each time.</summary>
    public static async Task RunAsync(
        int port, MatchTracker tracker, Func<IReadOnlyCollection<string>> mine, Action<MatchResult, MatchTracker> finished,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var wait = FirstWait;
        var buffer = new byte[16 * 1024];
        void Give(MatchResult? match)
        {
            if (match is not null)
            {
                finished(match, tracker);
            }
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var socket = new TcpClient();
                await socket.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                var network = socket.GetStream();
                var stream = new StatsStream();
                Task<int>? read = null;
                while (true)
                {
                    read ??= network.ReadAsync(buffer, cancellationToken).AsTask();
                    if (await Task.WhenAny(read, Task.Delay(Tick, clock, cancellationToken)) == read)
                    {
                        var length = await read;
                        read = null;
                        if (length == 0)
                        {
                            break;
                        }

                        wait = FirstWait;
                        foreach (var message in stream.Add(buffer.AsSpan(0, length)))
                        {
                            Give(tracker.Read(message, mine()));
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    Give(tracker.Due(mine()));
                }
            }
            catch (Exception exception) when (exception is SocketException or IOException or OperationCanceledException)
            {
                // The game is not listening yet, or closed. Tried again below, unless it is over.
            }

            // What had ended is not lost with the connection. When it is stopped, what had not ended is kept.
            Give(cancellationToken.IsCancellationRequested ? tracker.Stop(mine()) : tracker.Finish(mine()));
            try
            {
                await Task.Delay(wait, clock, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            wait = wait * 2 < LongestWait ? wait * 2 : LongestWait;
        }
    }
}
