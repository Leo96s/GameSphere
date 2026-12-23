using System.ComponentModel;
using System.Globalization;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Localization;

public enum Language
{
    Portuguese,
    English,
}

/// <summary>The texts in the language in use, which can change while the app runs.</summary>
public sealed class Texts(Language language) : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs Everything = new(string.Empty);
    private Language _language = language;

    /// <summary>The one that the views read.</summary>
    public static Texts Shared { get; } = new(Language.English);

    /// <summary>The language changed, and every text with it.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    public Language Language
    {
        get => _language;
        set
        {
            if (_language != value)
            {
                _language = value;
                PropertyChanged?.Invoke(this, Everything);
            }
        }
    }

    public CultureInfo Culture => CultureInfo.GetCultureInfo(_language == Language.Portuguese ? "pt-PT" : "en-GB");

    public string this[TextKey key] => All(_language)[key];

    /// <summary>Portuguese for any culture that starts with <c>pt</c>, English for the others.</summary>
    public static Language Choose(string culture) =>
        culture.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? Language.Portuguese : Language.English;

    /// <summary>The short name kept in the settings.</summary>
    public static string NameOf(Language language) => language == Language.Portuguese ? "pt" : "en";

    /// <summary>The texts that a language does not have.</summary>
    public static IReadOnlyList<(Language Language, TextKey Key)> Missing() =>
    [
        .. from language in Enum.GetValues<Language>()
           from key in Enum.GetValues<TextKey>()
           where string.IsNullOrWhiteSpace(All(language).GetValueOrDefault(key))
           select (language, key),
    ];

    public string With(TextKey key, params object[] values) => string.Format(Culture, this[key], values);

    /// <summary>A text that has one form for one thing and another for more.</summary>
    public string Count(int count, TextKey one, TextKey many) => With(count == 1 ? one : many, count.ToString("N0", Culture));

    public string Games(int count) => Count(count, TextKey.GamesOne, TextKey.GamesMany);

    /// <summary>Less than an hour is in minutes, so that a short time does not become 0 h.</summary>
    public string Hours(int minutes) => minutes < 60 ? $"{minutes} min" : (minutes / 60.0).ToString("#,0.#", Culture) + " h";

    public string Store(GameStore store) => store switch
    {
        GameStore.Gog => "GOG",
        GameStore.Ea => "EA",
        GameStore.Folder => this[TextKey.StoreFolder],
        _ => store.ToString(),
    };

    private static Dictionary<TextKey, string> All(Language language) =>
        language == Language.Portuguese ? PortugueseTexts.All : EnglishTexts.All;
}
