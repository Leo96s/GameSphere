using System.Text;

namespace GameSphere_desktop.Discovery;

/// <summary>Reads what kind of thing each app is (game, tool, music) from Steam's appinfo.vdf.</summary>
internal static class SteamAppInfo
{
    private const long MaxFileBytes = 512L * 1024 * 1024;
    private const uint Version28 = 0x07564428;
    private const uint Version29 = 0x07564429;
    private const int UnusedBytes = 60;

    /// <summary>Only the apps asked for are read; the others are skipped by their size.</summary>
    public static Dictionary<int, string> ReadTypes(string path, IReadOnlySet<int> wanted, IErrorLog log, CancellationToken cancellationToken)
    {
        var types = new Dictionary<int, string>();
        using var stream = StoreFile.Open(path, MaxFileBytes);
        using var reader = new BinaryReader(stream);

        var version = reader.ReadUInt32();
        if (version is not (Version28 or Version29))
        {
            throw new InvalidDataException("Unknown appinfo version.");
        }

        reader.ReadUInt32();
        var names = version == Version29 ? ReadNames(reader) : null;

        try
        {
            ReadApps(reader, wanted, names, types, log, cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            // What was read before the damage is still good.
            log.Write("Discovery appinfo.vdf", error);
        }

        return types;
    }

    private static void ReadApps(
        BinaryReader reader, IReadOnlySet<int> wanted, IReadOnlyList<string>? names, Dictionary<int, string> types, IErrorLog log, CancellationToken cancellationToken)
    {
        var stream = reader.BaseStream;
        while (types.Count < wanted.Count && reader.ReadUInt32() is var id and not 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var size = reader.ReadUInt32();
            var next = stream.Position + size;
            if (next > stream.Length)
            {
                throw new InvalidDataException("Appinfo cut short.");
            }

            if (id <= int.MaxValue && wanted.Contains((int)id) && ReadType(reader, size, names, log) is { } type)
            {
                types[(int)id] = type;
            }

            stream.Position = next;
        }
    }

    private static string? ReadType(BinaryReader reader, uint size, IReadOnlyList<string>? names, IErrorLog log)
    {
        try
        {
            if (size is <= UnusedBytes or > StoreFile.MaxBytes)
            {
                throw new InvalidDataException("Appinfo entry with an impossible size.");
            }

            var entry = reader.ReadBytes((int)size);
            return VdfBinary.Read(entry.AsSpan(UnusedBytes), names).At("appinfo", "common", "type").FirstOrDefault()?.Value;
        }
        catch (InvalidDataException error)
        {
            log.Write("Discovery appinfo.vdf entry", error);
            return null;
        }
    }

    private static string[] ReadNames(BinaryReader reader)
    {
        var stream = reader.BaseStream;
        var table = reader.ReadInt64();
        var start = stream.Position;
        if (table < start || stream.Length - table > StoreFile.MaxBytes)
        {
            throw new InvalidDataException("Appinfo without a usable name table.");
        }

        stream.Position = table;
        var count = reader.ReadUInt32();
        var texts = Encoding.UTF8.GetString(reader.ReadBytes((int)(stream.Length - stream.Position))).Split('\0');
        stream.Position = start;
        return count < texts.Length ? texts[..(int)count] : throw new InvalidDataException("Appinfo name table cut short.");
    }
}
