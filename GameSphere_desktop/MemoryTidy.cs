using System.Runtime;
using System.Runtime.InteropServices;

namespace GameSphere_desktop;

/// <summary>Gives back to the system what the start and the window used. Only when asked, and once each time.</summary>
/// <remarks>Also with a game open, which is when the memory is wanted. The pause is only of this process.</remarks>
public sealed class MemoryTidy(TimeProvider clock, Action clean) : IDisposable
{
    private readonly Lock _gate = new();
    private ITimer? _waiting;

    /// <summary>Cleans after this long, outside the thread of the window. Takes the place of one that still waits.</summary>
    public void Ask(TimeSpan after)
    {
        lock (_gate)
        {
            _waiting?.Dispose();
            _waiting = clock.CreateTimer(_ => clean(), null, after, Timeout.InfiniteTimeSpan);
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _waiting?.Dispose();
            _waiting = null;
        }
    }

    public void Dispose() => Cancel();

    /// <summary>Collects everything, compacts, and on glibc returns the free pages of the native memory too.</summary>
    public static void Clean()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        // What the finalisers free, such as images, goes in the second pass.
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            _ = MallocTrim(0);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // Another C library, which has no such function.
        }
    }

    // The name that only glibc has.
    [DllImport("libc.so.6", EntryPoint = "malloc_trim")]
    private static extern int MallocTrim(nint pad);
}
