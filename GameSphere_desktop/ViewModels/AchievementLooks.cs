using System.Text.Json;
using Avalonia.Media;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>
/// The symbol, name, sentence and colour of each achievement, from <c>achievement-looks.json</c>, which is the same file
/// as that of the site. Nothing here shows the key of a metric.
/// </summary>
public static class AchievementLooks
{
    private const string Star = "star";
    private const string Generic = "generic";

    private static readonly Lazy<Data> Looks = new(Load);
    private static readonly Dictionary<string, Geometry> Geometries = [];

    /// <summary>The name of the glyph of a metric.</summary>
    public static string SymbolOf(string metric)
    {
        var looks = Looks.Value;
        if (looks.Metrics.TryGetValue(metric, out var own))
        {
            return own.Symbol;
        }

        var parts = metric.Split(':');
        if (parts.Length is 2 or 3 && parts[0] == "auto")
        {
            // The kind says more than the concept, unless it only says that it is of no family.
            for (var i = parts.Length - 1; i > 0; i--)
            {
                if (looks.Parts.TryGetValue(parts[i], out var family) && family != Generic
                    && looks.Families.TryGetValue(family, out var symbol))
                {
                    return symbol;
                }
            }
        }

        return looks.Families.GetValueOrDefault(Generic, Star);
    }

    /// <summary>Made once for each glyph, only in the thread of the window.</summary>
    public static Geometry Glyph(string name)
    {
        if (!Geometries.TryGetValue(name, out var geometry))
        {
            var glyphs = Looks.Value.Glyphs;
            // The paths come from SVG, which fills as F1.
            Geometries[name] = geometry = Geometry.Parse("F1 " + (glyphs.GetValueOrDefault(name) ?? glyphs[Star]));
        }

        return geometry;
    }

    /// <param name="position">Of the goal among those of its measure in the game, from 1. Zero when not said.</param>
    public static (string Name, string Task) Of(Texts texts, string metric, long target, int position, int positions)
    {
        var number = target.ToString("N0", texts.Culture);
        string name, task;
        if (Looks.Value.Metrics.TryGetValue(metric, out var own))
        {
            var said = texts.Language == Language.Portuguese ? own.Pt : own.En;
            (name, task) = (said[0], target == 1 ? said[1] : said[2].Replace("{n}", number, StringComparison.Ordinal));
        }
        else if (MetricNames.Find(metric, texts.Language) is { } known)
        {
            (name, task) = (known, texts.With(TextKey.AchGeneralTask, number, known));
        }
        else
        {
            (name, task) = (texts[TextKey.AchUnknownName], texts.With(TextKey.AchUnknownTask, number));
        }

        return (positions > 1 && position >= 1 && position <= positions && position < 4000 ? $"{name} {Roman(position)}" : name, task);
    }

    /// <summary>The flat ground of the icon of one that was won.</summary>
    public static Color ColourOf(AchievementDifficulty difficulty) => Color.Parse(difficulty switch
    {
        AchievementDifficulty.Easy => "#51606E",
        AchievementDifficulty.Medium => "#2F7350",
        AchievementDifficulty.Hard => "#2F5FA8",
        AchievementDifficulty.Epic => "#6B46A3",
        AchievementDifficulty.Legendary => "#A97A1F",
        AchievementDifficulty.Unique => "#A3352F",
        _ => "#0E1319",
    });

    /// <summary>The thin line around one that was won, only for the three highest.</summary>
    public static Color? OutlineOf(AchievementDifficulty difficulty) => difficulty switch
    {
        AchievementDifficulty.Legendary => Color.Parse("#D9A83C"),
        AchievementDifficulty.Unique => Color.Parse("#D4524A"),
        AchievementDifficulty.GodGamer => Color.Parse("#DFE7EE"),
        _ => null,
    };

    public static TextKey NameOf(AchievementDifficulty difficulty) => difficulty switch
    {
        AchievementDifficulty.Easy => TextKey.DifficultyEasy,
        AchievementDifficulty.Medium => TextKey.DifficultyMedium,
        AchievementDifficulty.Hard => TextKey.DifficultyHard,
        AchievementDifficulty.Epic => TextKey.DifficultyEpic,
        AchievementDifficulty.Legendary => TextKey.DifficultyLegendary,
        AchievementDifficulty.Unique => TextKey.DifficultyUnique,
        _ => TextKey.DifficultyGodGamer,
    };

    private static string Roman(int value)
    {
        var text = new System.Text.StringBuilder();
        foreach (var (size, sign) in new[]
        {
            (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"),
            (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
        })
        {
            for (; value >= size; value -= size)
            {
                text.Append(sign);
            }
        }

        return text.ToString();
    }

    private static Data Load()
    {
        using var file = typeof(AchievementLooks).Assembly.GetManifestResourceStream("achievement-looks.json")!;
        return JsonSerializer.Deserialize<Data>(file, JsonSerializerOptions.Web)!;
    }

    private sealed record Data(
        Dictionary<string, string> Glyphs, Dictionary<string, string> Families, Dictionary<string, Entry> Metrics,
        Dictionary<string, string> Parts);

    private sealed record Entry(string Symbol, string[] Pt, string[] En);
}
