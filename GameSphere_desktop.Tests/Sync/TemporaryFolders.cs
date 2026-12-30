using GameSphere_desktop.Tests.Sync;

[assembly: AssemblyFixture(typeof(TemporaryFolders))]

namespace GameSphere_desktop.Tests.Sync;

/// <summary>
/// Deletes what the tests left as part of the run. The test platform gives the process ten seconds to end after it, and
/// thousands of files take longer than that on Windows.
/// </summary>
public sealed class TemporaryFolders : IDisposable
{
    public void Dispose() => TemporaryData.DeleteLeft();
}
