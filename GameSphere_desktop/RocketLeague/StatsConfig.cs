using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GameSphere_desktop.RocketLeague;

/// <summary>The one line of a file of the game that was changed, to put it back.</summary>
/// <param name="Previous">The value before, or null when the line was added.</param>
public sealed record ConfigChange(string Path, string? Previous);

/// <summary>
/// Turns the messages of the game on in its file. Only the rate is changed, and the rest of the file stays as it was,
/// byte by byte.
/// </summary>
public static partial class StatsConfig
{
    public const int DefaultPort = 49123;
    private const int MaxSize = 64 * 1024;
    // Every byte stays as it is.
    private static readonly Encoding Bytes = Encoding.Latin1;

    /// <summary>The game reads this file: it has the setting, or the section where it goes.</summary>
    public static bool Counts(string path)
    {
        var text = Read(path);
        return RateLine(text).Success || Section().IsMatch(text);
    }

    /// <summary>What turning it on would change, without changing anything.</summary>
    /// <returns>Null when there is nothing to change: the person already has it on, or the file does not count.</returns>
    /// <exception cref="IOException">A link, read only or too large.</exception>
    public static ConfigChange? Plan(string path)
    {
        var text = Read(path);
        if (new FileInfo(path).IsReadOnly)
        {
            throw new IOException("The file is read only.");
        }

        return RateLine(text) is { Success: true } line
            ? IsOn(line.Groups["value"].Value) ? null : new ConfigChange(path, line.Groups["value"].Value)
            : Section().IsMatch(text) ? new ConfigChange(path, null) : null;
    }

    public static ConfigChange? Enable(string path, string backups)
    {
        if (Plan(path) is not { } change)
        {
            return null;
        }

        var text = Read(path);
        Directory.CreateDirectory(backups);
        // Only the latest of each file: the name says where it came from.
        var from = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16];
        File.Copy(path, System.IO.Path.Combine(backups, $"{from}-{System.IO.Path.GetFileName(path)}"), overwrite: true);
        if (RateLine(text) is { Success: true } line)
        {
            Write(path, text, line.Groups["value"].Index, line.Groups["value"].Length, "1");
        }
        else
        {
            var header = Section().Match(text);
            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var end = text.IndexOf('\n', header.Index);
            // A section on the last line, without an end of line.
            var (at, added) = end < 0 ? (text.Length, newline + "PacketSendRate=1") : (end + 1, "PacketSendRate=1" + newline);
            Write(path, text, at, 0, added);
        }

        return change;
    }

    /// <summary>Puts back the value of before, or takes out the added line, unless the line was changed since.</summary>
    public static void Restore(ConfigChange change)
    {
        var text = Read(change.Path);
        if (RateLine(text) is not { Success: true } line || line.Groups["value"].Value != "1")
        {
            return;
        }

        if (change.Previous is { } previous)
        {
            Write(change.Path, text, line.Groups["value"].Index, line.Groups["value"].Length, previous);
            return;
        }

        var end = text.IndexOf('\n', line.Index);
        var (from, to) = end >= 0 ? (line.Index, end + 1) : (text.LastIndexOf('\n', line.Index) is var before && before > 0
            && text[before - 1] == '\r' ? before - 1 : Math.Max(0, before), text.Length);
        Write(change.Path, text, from, to - from, "");
    }

    public static bool IsStillOn(string path) => RateLine(Read(path)) is { Success: true } line && IsOn(line.Groups["value"].Value);

    /// <param name="fallback">What stays when the file does not say.</param>
    public static int PortOf(string path, int fallback = DefaultPort) =>
        PortLine().Match(Read(path)) is { Success: true } line && int.TryParse(line.Groups["value"].Value, out var port)
            && port is > 0 and <= 65535
            ? port
            : fallback;

    // The one of the section, when the file has it.
    private static Match RateLine(string text)
    {
        if (Section().Match(text) is not { Success: true } header)
        {
            return Rate().Match(text);
        }

        var next = Header().Match(text, header.Index + header.Length);
        return Rate().Match(text, header.Index, (next.Success ? next.Index : text.Length) - header.Index);
    }

    private static bool IsOn(string value) =>
        double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var rate) && rate > 0;

    private static string Read(string path)
    {
        var file = new FileInfo(path);
        return file.LinkTarget is null && file.Exists && file.Length <= MaxSize
            ? Bytes.GetString(File.ReadAllBytes(path))
            : throw new IOException("The file cannot be changed.");
    }

    // Either the old file or the new one, with the permissions of before.
    private static void Write(string path, string text, int index, int length, string replacement)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporary, Bytes.GetBytes(string.Concat(text.AsSpan(0, index), replacement, text.AsSpan(index + length))));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(path));
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    [GeneratedRegex(@"^[ \t]*PacketSendRate[ \t]*=[ \t]*(?<value>[0-9.]+)", RegexOptions.Multiline)]
    private static partial Regex Rate();

    [GeneratedRegex(@"^[ \t]*\[TAGame\.MatchStatsExporter_TA\]", RegexOptions.Multiline)]
    private static partial Regex Section();

    [GeneratedRegex(@"^[ \t]*\[", RegexOptions.Multiline)]
    private static partial Regex Header();

    [GeneratedRegex(@"^[ \t]*Port[ \t]*=[ \t]*(?<value>[0-9]+)", RegexOptions.Multiline)]
    private static partial Regex PortLine();
}
