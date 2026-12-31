using System.Globalization;

namespace GameSphere_desktop.Discovery;

/// <summary>Games installed by Steam, in every library, and the ones added to it by hand.</summary>
public sealed class SteamSource(IErrorLog log) : GameSource(log)
{
    private const int FullyInstalled = 4;

    private static readonly string[] KnownInstalls =
    [
        ".local/share/Steam",
        ".steam/steam",
        ".var/app/com.valvesoftware.Steam/.local/share/Steam",
        "Program Files (x86)/Steam",
        "Program Files/Steam",
    ];

    private static readonly string[] GameTypes = ["game", "demo", "beta"];
    private static readonly string[] ProgramNames = ["Proton", "Steam Linux Runtime", "Steamworks Common"];

    private protected override IEnumerable<FoundGame?> Search(SearchScope scope)
    {
        // Time played and app types come from every install, because one install can use the libraries of another.
        var installs = scope.Places.Append(scope.Place).Distinct().SelectMany(place => FindInstalls(place, scope)).ToList();
        installs = [.. installs.DistinctBy(install => install.RealPath, RealPath.Comparer)];

        var apps = FindLibraries(installs, scope)
            .Where(library => library.Owner == scope.Place)
            .SelectMany(library => ReadApps(library.Folder, scope))
            .ToList();
        if (apps.Count > 0)
        {
            var types = ReadTypes(installs, apps.Select(app => app.Id).ToHashSet(), scope);
            var minutes = ReadMinutes(installs, scope);
            foreach (var app in apps)
            {
                if (IsGame(app, types))
                {
                    yield return Game(app.Name, GameStore.Steam, app.Path, app.Id, minutes.TryGetValue(app.Id, out var played) ? played : null);
                }
                else
                {
                    LeaveOut(app.Name);
                }
            }
        }

        foreach (var install in installs.Where(install => install.Place == scope.Place))
        {
            foreach (var shortcut in ReadShortcuts(install, scope))
            {
                yield return shortcut;
            }
        }
    }

    private List<Install> FindInstalls(SearchPlace place, SearchScope scope)
        => Attempt("installs", scope, () =>
        {
            if (DiskFolder.Open(place.Root, Log) is not { } root)
            {
                return [];
            }

            var chosen = place.Kind == PlaceKind.Folder && StoreLibraries.SteamLibrary(root) is { } library
                ? DiskFolder.Open(library, Log)
                : null;
            return KnownInstalls.Select(root.Folder)
                .Concat(root.Folders())
                .Append(chosen)
                .OfType<DiskFolder>()
                .Where(folder => folder.Folder("steamapps") is not null)
                .Select(folder => new Install(folder, RealPath.Of(folder.Path), place))
                .ToList();
        }) ?? [];

    /// <summary>
    /// Each library once. It belongs to the place it is in, even when it was a file in another place that named it.
    /// </summary>
    private IEnumerable<(DiskFolder Folder, SearchPlace Owner)> FindLibraries(List<Install> installs, SearchScope scope)
    {
        var roots = Attempt("places", scope, () => scope.Places
            .Where(place => Directory.Exists(place.Root))
            .Select(place => (Place: place, Root: RealPath.Of(place.Root)))
            .OrderByDescending(place => place.Root.Length)
            .ToList()) ?? [];
        var seen = new HashSet<string>(RealPath.Comparer);

        foreach (var install in installs)
        {
            foreach (var path in ReadLibraryPaths(install, scope).Prepend(install.Folder.Path))
            {
                var real = Attempt("library", scope, () => RealPath.Of(path));
                if (real is null || !seen.Add(real))
                {
                    continue;
                }

                var owner = roots.FirstOrDefault(place => RealPath.IsInside(real, place.Root));
                if (DiskFolder.Open(real, Log, owner.Root) is { } folder)
                {
                    yield return (folder, owner.Place ?? install.Place);
                }
            }
        }
    }

    private List<string> ReadLibraryPaths(Install install, SearchScope scope)
    {
        var file = install.Folder.File("steamapps/libraryfolders.vdf") ?? install.Folder.File("config/libraryfolders.vdf");
        if (file is null)
        {
            return [];
        }

        return Attempt("libraryfolders.vdf", scope, () => VdfText.Read(file).At("libraryfolders")
            .SelectMany(folders => folders.Children)
            .Where(entry => int.TryParse(entry.Name, out _))
            .Select(entry => entry.Node.Value ?? entry.Node.Text("path"))
            .Select(path => (scope with { Place = install.Place }).ResolveFolder(path))
            .OfType<string>()
            .ToList()) ?? [];
    }

    private IEnumerable<App> ReadApps(DiskFolder library, SearchScope scope)
    {
        if (library.Folder("steamapps") is not { } folder)
        {
            return [];
        }

        return folder.Files()
            .Where(IsManifest)
            .Select(path => Attempt(Path.GetFileName(path), scope, () => ReadApp(path, folder)))
            .OfType<App>();
    }

    private static bool IsManifest(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".acf", StringComparison.OrdinalIgnoreCase);
    }

    private static App? ReadApp(string path, DiskFolder steamapps)
    {
        var state = VdfText.Read(path).At("AppState").FirstOrDefault()
            ?? throw new InvalidDataException("Manifest without AppState.");
        if (!int.TryParse(state.Text("appid"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0
            || GameTitle.Clean(state.Text("name")) is not { } name
            || state.Text("installdir") is not { Length: > 0 } folderName)
        {
            throw new InvalidDataException("Manifest without its main values.");
        }

        var installed = long.TryParse(state.Text("StateFlags"), out var flags) && (flags & FullyInstalled) != 0;
        var common = steamapps.Folder("common");
        return installed && common?.Folder(folderName) is { } folder && folder.Path != common.Path
            ? new App(id, name, folder.Path)
            : null;
    }

    private Dictionary<int, string> ReadTypes(List<Install> installs, HashSet<int> ids, SearchScope scope)
    {
        var types = new Dictionary<int, string>();
        foreach (var file in installs.Select(install => install.Folder.File("appcache/appinfo.vdf")).OfType<string>())
        {
            var missing = ids.Where(id => !types.ContainsKey(id)).ToHashSet();
            var found = Attempt("appinfo.vdf", scope, () => SteamAppInfo.ReadTypes(file, missing, Log, scope.CancellationToken));
            foreach (var (id, type) in found ?? [])
            {
                types[id] = type;
            }
        }

        return types;
    }

    private static bool IsGame(App app, Dictionary<int, string> types)
        => types.TryGetValue(app.Id, out var type)
            ? GameTypes.Contains(type, StringComparer.OrdinalIgnoreCase)
            : !ProgramNames.Any(name => app.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                && !app.Name.Equals("Wallpaper Engine", StringComparison.OrdinalIgnoreCase);

    private Dictionary<int, int> ReadMinutes(List<Install> installs, SearchScope scope)
    {
        var minutes = new Dictionary<int, int>();
        foreach (var file in installs.Select(install => AccountFile(install, "localconfig.vdf", scope)).OfType<string>())
        {
            foreach (var (key, played) in ReadAppTimes(file, scope))
            {
                if (key is >= int.MinValue and <= int.MaxValue)
                {
                    minutes[(int)key] = Math.Max(played, minutes.GetValueOrDefault((int)key));
                }
            }
        }

        return minutes;
    }

    /// <summary>The minutes of each app of one account, by the number Steam writes, which for a shortcut may have a sign.</summary>
    private Dictionary<long, int> ReadAppTimes(string file, SearchScope scope)
    {
        var minutes = new Dictionary<long, int>();
        var apps = Attempt("localconfig.vdf", scope, () => VdfText.Read(file)
            .At("UserLocalConfigStore", "Software", "Valve", "Steam", "apps")
            .SelectMany(list => list.Children)
            .ToList()) ?? [];
        foreach (var (name, app) in apps)
        {
            if (long.TryParse(name, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var key)
                && PlayTime.Parse(app.Text("Playtime")) is { } played)
            {
                minutes[key] = Math.Max(played, minutes.GetValueOrDefault(key));
            }
        }

        return minutes;
    }

    private IEnumerable<FoundGame?> ReadShortcuts(Install install, SearchScope scope)
    {
        if (AccountFile(install, "shortcuts.vdf", scope) is not { } file)
        {
            return [];
        }

        var shortcuts = ReadShortcutList(file, scope);
        var times = shortcuts.Count > 0 && AccountFile(install, "localconfig.vdf", scope) is { } config
            ? ReadAppTimes(config, scope)
            : [];
        return shortcuts.Select(shortcut => Attempt("shortcut", scope, () => ReadShortcut(shortcut, times, scope)));
    }

    private List<VdfNode> ReadShortcutList(string file, SearchScope scope)
        => Attempt("shortcuts.vdf", scope, () => VdfBinary.Read(StoreFile.ReadBytes(file))
            .At("shortcuts")
            .SelectMany(list => list.Children)
            .Select(entry => entry.Node)
            .ToList()) ?? [];

    private static FoundGame? ReadShortcut(VdfNode shortcut, Dictionary<long, int> times, SearchScope scope)
    {
        if (scope.ResolveFile(ProgramPath(shortcut.Text("Exe"))) is not { } program
            || Game(shortcut.Text("AppName"), GameStore.Steam, program, needsConfirmation: true, isProgram: true) is not { } game)
        {
            return null;
        }

        return ShortcutId(shortcut) is { } id
            ? game with { Minutes = OwnTime(times, id), Shortcut = new SteamShortcut(id, RealPath.Of(program)) }
            : game;
    }

    // Steam writes it with a sign. Without it, or with 0, there is nothing to find the shortcut by.
    private static uint? ShortcutId(VdfNode shortcut)
        => int.TryParse(shortcut.Text("appid"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var signed) && signed != 0
            ? unchecked((uint)signed)
            : null;

    /// <summary>The most that Steam counted under the number of the shortcut, written with or without sign.</summary>
    private static int? OwnTime(IReadOnlyDictionary<long, int> times, uint id)
    {
        var most = Math.Max(times.GetValueOrDefault(id), times.GetValueOrDefault(unchecked((int)id)));
        return most > 0 ? most : null;
    }

    /// <summary>What the account in use of every install says about its shortcuts and the time of its apps.</summary>
    internal IReadOnlyList<SteamAccountTimes> AccountTimes(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        var (scopes, installs) = FindAllInstalls(places, cancellationToken);
        var accounts = new List<SteamAccountTimes>();
        foreach (var install in installs)
        {
            // Paths in the files of Windows are read from the disk they are on.
            var scope = scopes.First(found => found.Place == install.Place);
            if (AccountFile(install, "shortcuts.vdf", scope) is not { } file
                || AccountFile(install, "localconfig.vdf", scope) is not { } config)
            {
                continue;
            }

            var shortcuts = ReadShortcutList(file, scope)
                .Select(shortcut => Attempt("shortcut", scope, () =>
                    ShortcutId(shortcut) is { } id && scope.ResolveFile(ProgramPath(shortcut.Text("Exe"))) is { } program
                        ? new SteamShortcut(id, RealPath.Of(program))
                        : null))
                .OfType<SteamShortcut>()
                .ToList();
            if (shortcuts.Count > 0)
            {
                accounts.Add(new SteamAccountTimes(shortcuts, ReadAppTimes(config, scope)));
            }
        }

        return accounts;
    }

    private (List<SearchScope> Scopes, List<Install> Installs) FindAllInstalls(
        IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        var scopes = places
            .Select(place => DiskFolder.Open(place.Root, Log) is { } root ? new SearchScope(place, root, places, Log, cancellationToken) : null)
            .OfType<SearchScope>()
            .ToList();
        var installs = scopes.SelectMany(scope => FindInstalls(scope.Place, scope))
            .DistinctBy(install => install.RealPath, RealPath.Comparer)
            .ToList();
        return (scopes, installs);
    }

    /// <summary>The program without its quotes and without what comes after them.</summary>
    private static string? ProgramPath(string? text)
        => text is ['"', .. var rest] ? rest.Split('"')[0] : text;

    /// <summary>The 64 bit numbers of the accounts that Steam says are in use.</summary>
    public IReadOnlyList<string> AccountsInUse(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        const ulong FirstAccount = 76561197960265728;
        var (scopes, installs) = FindAllInstalls(places, cancellationToken);
        return installs.Count == 0
            ? []
            : [.. installs
                .Select(install => install.Folder.File("config/loginusers.vdf") is { } file
                    ? Attempt("loginusers.vdf", scopes[0], () => ReadAccounts(file)) ?? []
                    : [])
                .SelectMany(accounts => accounts.Where(account => account.MostRecent))
                .Select(account => (FirstAccount + uint.Parse(account.Id)).ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Distinct()];
    }

    /// <summary>
    /// Every library, and the folder of the account in use of every install, for what games keep outside their folders.
    /// </summary>
    internal (IReadOnlyList<DiskFolder> Libraries, IReadOnlyList<DiskFolder> Accounts) SaveRoots(
        IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        var (scopes, installs) = FindAllInstalls(places, cancellationToken);
        return installs.Count == 0
            ? ([], [])
            : ([.. FindLibraries(installs, scopes[0]).Select(library => library.Folder)],
                [.. installs.Select(install => AccountFolder(install, scopes[0])).OfType<DiskFolder>()]);
    }

    /// <summary>A file of the account in use. Null when there is more than one and Steam does not say which.</summary>
    private string? AccountFile(Install install, string name, SearchScope scope)
        => AccountFolder(install, scope)?.File("config/" + name);

    private DiskFolder? AccountFolder(Install install, SearchScope scope)
    {
        var folders = install.Folder.Folder("userdata")?.Folders() ?? [];
        var saved = install.Folder.File("config/loginusers.vdf") is { } file
            ? Attempt("loginusers.vdf", scope, () => ReadAccounts(file)) ?? []
            : [];

        var recent = saved.Where(account => account.MostRecent).Select(account => account.Id).ToList();
        var known = saved.Select(account => account.Id)
            .Concat(folders.Select(folder => folder.Name).Where(id => uint.TryParse(id, out var number) && number != 0));
        var candidates = (recent.Count > 0 ? recent : known).Distinct().ToList();

        return candidates.Count == 1 ? folders.FirstOrDefault(folder => folder.Name == candidates[0]) : null;
    }

    private static List<(string Id, bool MostRecent)> ReadAccounts(string file)
        => VdfText.Read(file).At("users")
            .SelectMany(users => users.Children)
            .Where(user => ulong.TryParse(user.Name, out _))
            // The folders in userdata are named after the low half of the number used here.
            .Select(user => (((uint)ulong.Parse(user.Name)).ToString(), user.Node.Text("MostRecent") == "1"))
            .ToList();

    /// <param name="Shortcuts">The shortcuts that the account has now.</param>
    /// <param name="Minutes">By the number of each app, as written.</param>
    internal sealed record SteamAccountTimes(IReadOnlyList<SteamShortcut> Shortcuts, IReadOnlyDictionary<long, int> Minutes)
    {
        public int OwnTime(uint id) => SteamSource.OwnTime(Minutes, id) ?? 0;
    }

    private sealed record Install(DiskFolder Folder, string RealPath, SearchPlace Place);

    private sealed record App(int Id, string Name, string Path);
}
