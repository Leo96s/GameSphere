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

    /// <summary>The time of one session or of what waits, such as 1 h 31 min.</summary>
    public string Duration(int minutes) => minutes < 60 ? $"{minutes} min"
        : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";

    public string Size(long bytes)
    {
        var mb = bytes / 1048576.0;
        return mb < 1 ? (mb * 1024).ToString("N0", Culture) + " KB"
            : mb < 10 ? mb.ToString("#,0.#", Culture) + " MB"
            : mb <= 1024 ? mb.ToString("N0", Culture) + " MB"
            : (mb / 1024).ToString("#,0.##", Culture) + " GB";
    }

    public string Date(DateTimeOffset time) => time.ToString(Language == Language.Portuguese ? "dd/MM/yyyy" : "d MMM yyyy", Culture);

    /// <summary>Today, yesterday or the date, with the time. Both values are in the time of this PC.</summary>
    public string Moment(DateTimeOffset time, DateTimeOffset now) => (time.Date == now.Date ? this[TextKey.Today]
        : time.Date == now.Date.AddDays(-1) ? this[TextKey.Yesterday]
        : Date(time)) + ", " + time.ToString("HH:mm", Culture);

    /// <summary>As <see cref="Moment"/>, inside a sentence and without the year.</summary>
    public string MomentInline(DateTimeOffset time, DateTimeOffset now) => (time.Date == now.Date ? this[TextKey.TodayInline]
        : time.Date == now.Date.AddDays(-1) ? this[TextKey.YesterdayInline]
        : time.ToString(Language == Language.Portuguese ? "dd/MM" : "d MMM", Culture)) + ", " + time.ToString("HH:mm", Culture);

    /// <summary>Today, yesterday, how many days ago, or the date when it is more than a month old.</summary>
    public string Age(DateTimeOffset time, DateTimeOffset now) => (now.Date - time.Date).Days switch
    {
        <= 0 => this[TextKey.TodayInline],
        1 => this[TextKey.YesterdayInline],
        <= 30 and var days => With(TextKey.DaysAgo, days),
        _ => Date(time),
    };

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
