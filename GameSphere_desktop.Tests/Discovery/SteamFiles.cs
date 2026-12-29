using System.Text;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Builds the files Steam writes, with made up contents.</summary>
internal static class SteamFiles
{
    private const long FirstAccount = 76561197960265728;

    public static string Manifest(int id, string name, string folder, string flags = "4")
        => $$"""
            "AppState"
            {
                "appid"      "{{id}}"
                "name"       "{{Escape(name)}}"
                "StateFlags" "{{flags}}"
                "installdir" "{{Escape(folder)}}"
            }
            """;

    public static string Libraries(params string[] paths)
        => "\"libraryfolders\"\n{\n" + string.Concat(paths.Select((path, index) =>
            $"\"{index}\"\n{{\n\"path\" \"{Escape(path)}\"\n\"apps\" {{ \"1\" \"2\" }}\n}}\n")) + "}\n";

    public static string LoginUsers(params (int Account, bool MostRecent)[] accounts)
        => "\"users\"\n{\n" + string.Concat(accounts.Select(account =>
            $"\"{FirstAccount + account.Account}\"\n{{\n\"AccountName\" \"someone\"\n\"MostRecent\" \"{(account.MostRecent ? 1 : 0)}\"\n}}\n")) + "}\n";

    public static string LocalConfig(params (int Id, string Playtime)[] apps)
        => "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" {\n"
            + string.Concat(apps.Select(app => $"\"{app.Id}\" {{ \"LastPlayed\" \"1700000000\" \"Playtime\" \"{app.Playtime}\" }}\n"))
            + "} } } } }\n";

    /// <summary>As <see cref="LocalConfig"/>, with each number written as given: Steam may write it with a sign.</summary>
    public static string AppTimes(params (long Key, int Minutes)[] apps)
        => "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" {\n"
            + string.Concat(apps.Select(app => $"\"{app.Key}\" {{ \"Playtime\" \"{app.Minutes}\" }}\n"))
            + "} } } } }\n";

    public static byte[] Shortcuts(params (string Name, string Program)[] shortcuts)
        => ShortcutsWithIds([.. shortcuts.Select((shortcut, i) => ((int?)(-123456 - i), shortcut.Name, shortcut.Program))]);

    public static byte[] ShortcutsWithIds(params (int? Id, string Name, string Program)[] shortcuts)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)0);
        Text(writer, "shortcuts");
        for (var i = 0; i < shortcuts.Length; i++)
        {
            writer.Write((byte)0);
            Text(writer, i.ToString());
            if (shortcuts[i].Id is { } id)
            {
                writer.Write((byte)2);
                Text(writer, "appid");
                writer.Write(id);
            }

            writer.Write((byte)1);
            Text(writer, "AppName");
            Text(writer, shortcuts[i].Name);
            writer.Write((byte)1);
            Text(writer, "Exe");
            Text(writer, shortcuts[i].Program);
            writer.Write((byte)0);
            Text(writer, "tags");
            writer.Write((byte)8);
            writer.Write((byte)8);
        }

        writer.Write((byte)8);
        writer.Write((byte)8);
        return stream.ToArray();
    }

    /// <summary>Version 28 writes the names in place; version 29 writes them once, at the end.</summary>
    public static byte[] AppInfo(int version, params (int Id, string Type)[] apps)
    {
        string[] names = ["appinfo", "appid", "common", "name", "type"];
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(version switch { 28 => 0x07564428u, 29 => 0x07564429u, _ => 0x07564427u });
        writer.Write(1u);
        if (version == 29)
        {
            writer.Write(0L);
        }

        foreach (var (id, type) in apps)
        {
            var entry = Entry(id, type);
            writer.Write((uint)id);
            writer.Write((uint)entry.Length);
            writer.Write(entry);
        }

        writer.Write(0u);
        if (version == 29)
        {
            var table = stream.Position;
            writer.Write((uint)names.Length);
            foreach (var name in names)
            {
                Text(writer, name);
            }

            stream.Position = 8;
            writer.Write(table);
        }

        return stream.ToArray();

        byte[] Entry(int id, string type)
        {
            using var body = new MemoryStream();
            using var output = new BinaryWriter(body);
            output.Write(new byte[60]);
            Name(0, "appinfo");
            Name(2, "appid");
            output.Write(id);
            Name(0, "common");
            Name(1, "name");
            Text(output, "Some name");
            Name(1, "type");
            Text(output, type);
            output.Write((byte)8);
            output.Write((byte)8);
            output.Write((byte)8);
            return body.ToArray();

            void Name(byte kind, string name)
            {
                output.Write(kind);
                if (version == 29)
                {
                    output.Write((uint)Array.IndexOf(names, name));
                }
                else
                {
                    Text(output, name);
                }
            }
        }
    }

    private static void Text(BinaryWriter writer, string text)
    {
        writer.Write(Encoding.UTF8.GetBytes(text));
        writer.Write((byte)0);
    }

    private static string Escape(string text) => text.Replace(@"\", @"\\").Replace("\"", "\\\"");
}
