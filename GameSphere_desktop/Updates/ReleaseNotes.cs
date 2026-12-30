using GameSphere_desktop.Localization;

namespace GameSphere_desktop.Updates;

/// <summary>
/// What changed in a version, written by us in <c>CHANGES.txt</c> and packed with it: up to three plain lines under
/// <c>[pt]</c> and under <c>[en]</c>. Anything else, such as Markdown, HTML or a link, means that nothing is shown.
/// </summary>
public static class ReleaseNotes
{
    private const int MostText = 1500;
    private const int MostLine = 200;
    private const int MostLines = 3;
    private static readonly string[] Refused = ["<", ">", "[", "]", "`", "*", "_", "#", "|", "://", "www."];

    /// <summary>The notes of this version.</summary>
    public static string? Own
    {
        get
        {
            using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("CHANGES.txt");
            return stream is null ? null : new StreamReader(stream).ReadToEnd();
        }
    }

    public static IReadOnlyList<string> Read(string? text, Language language)
    {
        if (text is null || text.Length > MostText)
        {
            return [];
        }

        var parts = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var line in text.TrimStart('\uFEFF').Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            if (line is "[pt]" or "[en]")
            {
                if (!parts.TryAdd(line, current = []))
                {
                    return [];
                }
            }
            else if (current is null || current.Count == MostLines || !IsPlain(line))
            {
                return [];
            }
            else
            {
                current.Add(line);
            }
        }

        return parts.GetValueOrDefault(language == Language.Portuguese ? "[pt]" : "[en]") ?? [];
    }

    private static bool IsPlain(string line) => line.Length <= MostLine && line[0] is not ('-' or '+')
        && !line.Any(char.IsControl) && !Refused.Any(mark => line.Contains(mark, StringComparison.OrdinalIgnoreCase));
}
