namespace GameSphere_desktop.Discovery;

internal static class Executables
{
    private static readonly string[] LinuxExtensions = [".x86_64", ".x86", ".appimage", ".sh"];

    /// <summary>Looks for a program in a folder and in up to <paramref name="levels"/> levels of folders below it.</summary>
    public static bool Exist(DiskFolder folder, int levels, SearchScope scope)
    {
        scope.CancellationToken.ThrowIfCancellationRequested();
        return folder.Files().Any(path => IsExecutable(path, scope.Log))
            || (levels > 0 && folder.Folders().Any(child => Exist(child, levels - 1, scope)));
    }

    private static bool IsExecutable(string path, IErrorLog log)
    {
        var extension = Path.GetExtension(path);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            // Windows disks mark every file as executable, so that alone says nothing.
            return File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute)
                && (extension.Length == 0 ? IsLinuxProgram(path) : LinuxExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log.Write("Discovery executable", error);
            return false;
        }
    }

    private static bool IsLinuxProgram(string path)
    {
        if (new FileInfo(path).Length < 4)
        {
            return false;
        }

        using var stream = File.OpenRead(path);
        Span<byte> start = stackalloc byte[4];
        stream.ReadExactly(start);
        return start.SequenceEqual("\u007fELF"u8);
    }
}
