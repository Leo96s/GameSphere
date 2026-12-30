using System.Text;

namespace GameSphere_desktop.Startup;

/// <summary>The autostart entry of the desktop, in <c>~/.config/autostart</c>.</summary>
/// <param name="folder">That folder, or the one of another configuration.</param>
/// <param name="program">The package, such as the AppImage.</param>
public sealed class LinuxAutostart(string folder, string program) : IAutostart
{
    private readonly string _entry = Path.Combine(folder, "GameSphere.desktop");

    /// <summary>Where the desktop looks for the entries of the person.</summary>
    public static string Folder(string? configHome, string home) => Path.Combine(
        !string.IsNullOrEmpty(configHome) && Path.IsPathRooted(configHome) ? configHome : Path.Combine(home, ".config"), "autostart");

    public AutostartState Read()
    {
        if (!File.Exists(_entry))
        {
            return AutostartState.Off;
        }

        var isOff = File.ReadLines(_entry).Select(line => line.Replace(" ", string.Empty, StringComparison.Ordinal))
            .Any(line => line is "Hidden=true" or "X-GNOME-Autostart-enabled=false");
        return isOff ? AutostartState.TurnedOffOutside : AutostartState.On;
    }

    public void TurnOn()
    {
        var text = Entry();
        Directory.CreateDirectory(folder);
        File.WriteAllText(_entry, text);
    }

    public void TurnOff()
    {
        // Also when the whole folder was removed outside.
        if (File.Exists(_entry))
        {
            File.Delete(_entry);
        }
    }

    public void Repair()
    {
        // Only the two lines that point at the app, so that what the desktop added stays.
        if (Read() != AutostartState.On)
        {
            return;
        }

        var wanted = Entry().Split('\n').Where(IsPath).ToList();
        var lines = File.ReadAllLines(_entry).ToList();
        // Only the group that is read: others can follow it, with keys of their own.
        var start = lines.FindIndex(line => line.Trim() == "[Desktop Entry]");
        if (start < 0)
        {
            return;
        }

        var end = lines.FindIndex(start + 1, line => line.StartsWith('['));
        end = end < 0 ? lines.Count : end;
        var group = lines[(start + 1)..end];
        if (!group.Where(IsPath).SequenceEqual(wanted))
        {
            var kept = group.Where(line => !IsPath(line)).ToList();
            // Before the empty lines that separate the next group.
            var at = kept.FindLastIndex(line => line.Trim().Length > 0) + 1;
            kept.InsertRange(at, wanted);
            File.WriteAllText(_entry, string.Join('\n', lines[..(start + 1)].Concat(kept).Concat(lines[end..])) + "\n");
        }
    }

    private static bool IsPath(string line) =>
        line.StartsWith("Exec=", StringComparison.Ordinal) || line.StartsWith("TryExec=", StringComparison.Ordinal);

    // TryExec makes the entry do nothing once the file is gone.
    private string Entry() => program.Any(char.IsControl)
        ? throw new IOException("The path of the app cannot be written in an entry.")
        : $"""
            [Desktop Entry]
            Type=Application
            Name=GameSphere
            Exec={Escape(Command())} --background
            TryExec={Escape(program)}
            Terminal=false

            """.ReplaceLineEndings("\n");

    // The desktop looks for the program of Exec before it turns %% back into %, so a path with % would never be found.
    // It then goes as an argument of the shell, which runs it as it is: nothing of it is read by the shell.
    private string Command() => program.Contains('%', StringComparison.Ordinal)
        ? $"/bin/sh -c {Quote("exec \"$0\" \"$@\"")} {Quote(program)}"
        : Quote(program);

    // One argument of Exec, with the characters that the specification reserves inside the quotes.
    private static string Quote(string path)
    {
        var quoted = new StringBuilder("\"");
        foreach (var character in path)
        {
            if (character is '"' or '`' or '$' or '\\')
            {
                quoted.Append('\\');
            }

            quoted.Append(character);
            // A single one would be a field code.
            if (character == '%')
            {
                quoted.Append('%');
            }
        }

        return quoted.Append('"').ToString();
    }

    // Every value of an entry has its backslashes doubled.
    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal);
}
