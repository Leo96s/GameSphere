using System.Collections.Concurrent;

namespace GameSphere_backend.Features.Contact;

/// <summary>Messages of each account in the last 24 hours. Kept in memory, so it starts again with the server.</summary>
public sealed class ContactDailyLimit(TimeProvider clock)
{
    private const int MessagesPerDay = 10;
    private readonly ConcurrentDictionary<int, Queue<DateTimeOffset>> _sent = new();

    /// <returns>Whether the account has messages left, without using one.</returns>
    public bool HasLeft(int userId)
    {
        if (!_sent.TryGetValue(userId, out var times))
        {
            return true;
        }

        lock (times)
        {
            Forget(times);
            return times.Count < MessagesPerDay;
        }
    }

    /// <returns>False when the account has no messages left.</returns>
    public bool TryTake(int userId)
    {
        var times = _sent.GetOrAdd(userId, _ => new Queue<DateTimeOffset>());
        lock (times)
        {
            Forget(times);
            if (times.Count >= MessagesPerDay)
            {
                return false;
            }

            times.Enqueue(clock.GetUtcNow());
            return true;
        }
    }

    private void Forget(Queue<DateTimeOffset> times)
    {
        var now = clock.GetUtcNow();
        while (times.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromDays(1))
        {
            times.Dequeue();
        }
    }
}
