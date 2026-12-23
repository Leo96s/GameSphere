namespace GameSphere_desktop.Storage;

/// <summary>The folder where the app keeps its files, which only the person can open.</summary>
public sealed class DataFolder
{
    private const UnixFileMode OnlyOwner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public DataFolder(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Path);
            return;
        }

        Directory.CreateDirectory(Path, OnlyOwner);
        // A folder that already existed keeps the mode it had.
        if (File.GetUnixFileMode(Path) != OnlyOwner)
        {
            File.SetUnixFileMode(Path, OnlyOwner);
        }
    }

    /// <summary>The real one. On Linux, .NET follows <c>XDG_DATA_HOME</c>.</summary>
    public static DataFolder Default => new(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "GameSphere"));

    public string Path { get; }

    public string FilePath(string name) => System.IO.Path.Combine(Path, name);
}
