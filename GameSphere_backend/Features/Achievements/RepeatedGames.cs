namespace GameSphere_backend.Features.Achievements;

/// <summary>Finds the entries of a library that are the same game, so that it counts once.</summary>
public static class RepeatedGames
{
    /// <summary>
    /// The same game is that of the same key, or of the same Steam game, also in a chain: two entries of one Steam game
    /// join all the entries of their keys. A title written by hand is the catalogue game of that title, when only one has it.
    /// </summary>
    public static IEnumerable<IGrouping<string, T>> Group<T>(
        IReadOnlyList<T> entries, Func<T, int?> catalogGameId, Func<T, string> title, Func<T, int?> steamAppId, HourAchievements hourAchievements)
    {
        var catalogIds = entries
            .Where(entry => catalogGameId(entry) is not null)
            .GroupBy(entry => GameKeys.Simplify(title(entry)))
            .Where(titled => titled.Select(catalogGameId).Distinct().Count() == 1)
            .ToDictionary(titled => titled.Key, titled => catalogGameId(titled.First()));
        var keyed = entries
            .Select(entry => (Entry: entry, Key: hourAchievements.KeyOf(
                catalogGameId(entry) ?? catalogIds.GetValueOrDefault(GameKeys.Simplify(title(entry))), title(entry))))
            .ToList();

        // Union-find over the keys.
        var parents = new Dictionary<string, string>();
        string Root(string key)
        {
            while (parents.TryGetValue(key, out var parent))
            {
                if (parents.TryGetValue(parent, out var above))
                {
                    parents[key] = above;
                }

                key = parent;
            }

            return key;
        }

        var steamGames = new Dictionary<int, string>();
        foreach (var (entry, key) in keyed)
        {
            if (steamAppId(entry) is { } appId && !steamGames.TryAdd(appId, key))
            {
                var (root, other) = (Root(key), Root(steamGames[appId]));
                if (root != other)
                {
                    parents[root] = other;
                }
            }
        }

        return keyed.GroupBy(item => Root(item.Key), item => item.Entry);
    }
}
