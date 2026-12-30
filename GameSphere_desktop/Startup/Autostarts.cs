namespace GameSphere_desktop.Startup;

internal static class Autostarts
{
    /// <param name="root">Of the installation: the AppImage on Linux, a folder on Windows. Null when not installed.</param>
    public static IAutostart ForThisPc(string? root, bool hasOwnData)
    {
        if (root is null)
        {
            return new NoAutostart(AutostartState.NotInstalled);
        }

        if (hasOwnData)
        {
            return new NoAutostart(AutostartState.OtherDataFolder);
        }

        return OperatingSystem.IsWindows()
            ? new WindowsAutostart(new RunRegistry(), Path.Combine(root, Path.GetFileName(Environment.ProcessPath!)))
            : new LinuxAutostart(
                LinuxAutostart.Folder(
                    Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                root);
    }
}
