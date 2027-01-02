using System.Text.Json.Serialization;

namespace GameSphere_desktop.Sync;

/// <summary>What of a game the person can change without the site.</summary>
[JsonConverter(typeof(NamedEnum<ChangeField>))]
public enum ChangeField
{
    Status,
    Colour,
    Review,
    Hours,
    HoursSource,
}

/// <summary>A change made by hand that the site does not have yet. There is one for each game and field.</summary>
/// <param name="GameId">The game of the site, which may have nothing in this PC.</param>
/// <param name="MadeAt">By the clock of this PC.</param>
public sealed record PendingChange(Guid Id, int GameId, string Title, ChangeField Field, DateTimeOffset MadeAt)
{
    /// <summary>The name of the status, of the colour or of the source of the hours.</summary>
    public string? Value { get; init; }

    /// <summary>Null in a review that was deleted.</summary>
    public int? Score { get; init; }

    public string? Text { get; init; }

    public int? Minutes { get; init; }

    /// <summary>What the clock of this PC needed when the change was made. Null when it was not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CorrectionTicks { get; init; }

    [JsonIgnore]
    public TimeSpan? Correction
    {
        get => CorrectionTicks is { } ticks ? new TimeSpan(ticks) : null;
        init => CorrectionTicks = value?.Ticks;
    }

    /// <summary>From an earlier link, so only the person can send it.</summary>
    public bool IsHeld { get; init; }

    public static PendingChange Status(int gameId, string title, SiteGameStatus status, DateTimeOffset at) =>
        New(gameId, title, ChangeField.Status, at) with { Value = status.ToString() };

    public static PendingChange Colour(int gameId, string title, SiteCardColor colour, DateTimeOffset at) =>
        New(gameId, title, ChangeField.Colour, at) with { Value = colour.ToString() };

    /// <param name="score">Null to delete the review.</param>
    public static PendingChange Review(int gameId, string title, int? score, string? text, DateTimeOffset at) =>
        New(gameId, title, ChangeField.Review, at) with { Score = score, Text = text };

    public static PendingChange Hours(int gameId, string title, int minutes, DateTimeOffset at) =>
        New(gameId, title, ChangeField.Hours, at) with { Minutes = minutes };

    public static PendingChange Source(int gameId, string title, SitePlayTimeSource source, DateTimeOffset at) =>
        New(gameId, title, ChangeField.HoursSource, at) with { Value = source.ToString() };

    private static PendingChange New(int gameId, string title, ChangeField field, DateTimeOffset at) =>
        new(Guid.NewGuid(), gameId, title, field, at.ToUniversalTime());

    /// <summary>Whether the file has all that sending it needs.</summary>
    internal bool IsUsable() => Id != Guid.Empty && GameId > 0 && Title is not null && Field switch
    {
        ChangeField.Status => Enum.TryParse<SiteGameStatus>(Value, out var status) && Enum.IsDefined(status),
        ChangeField.Colour => Enum.TryParse<SiteCardColor>(Value, out var colour) && Enum.IsDefined(colour),
        ChangeField.HoursSource => Enum.TryParse<SitePlayTimeSource>(Value, out var source) && Enum.IsDefined(source),
        ChangeField.Review => Score is null || Text is not null,
        ChangeField.Hours => Minutes >= 0,
        _ => false,
    };

    /// <summary>The same column of the server, so the older of them has to arrive first.</summary>
    internal bool SharesTimeWith(ChangeField other) =>
        Field == other || (Field is ChangeField.Hours or ChangeField.HoursSource && other is ChangeField.Hours or ChangeField.HoursSource);

    /// <summary>The game as the site will have it.</summary>
    internal SiteGame On(SiteGame game)
    {
        var hours = game.PlayTime;
        switch (Field)
        {
            case ChangeField.Status:
                return game with { Status = Enum.Parse<SiteGameStatus>(Value!) };
            case ChangeField.Colour:
                return game with { CardColor = Enum.Parse<SiteCardColor>(Value!) };
            case ChangeField.Review:
                return game with { Review = Score is { } score ? new SiteReview(score, Text!, MadeAt) : null };
            case ChangeField.Hours:
                var record = new SitePlayTimeRecord(SitePlayTimeSource.Manual, Minutes!.Value, MadeAt);
                return game with
                {
                    PlayTime = new SiteGameHours(
                        Minutes, SitePlayTimeSource.Manual,
                        [.. hours.Sources.Where(found => found.Source != SitePlayTimeSource.Manual), record]),
                };
            default:
                var chosen = Enum.Parse<SitePlayTimeSource>(Value!);
                return hours.Sources.FirstOrDefault(found => found.Source == chosen) is { } source
                    ? game with { PlayTime = hours with { SelectedSource = chosen, Minutes = source.Minutes } }
                    : game;
        }
    }
}

/// <summary>A change that did not reach the site, to be told until the person closes it.</summary>
/// <param name="Code">Why the site refused it; <see cref="Outdated"/> when a newer one was made elsewhere.</param>
public sealed record LostChange(int GameId, string Title, ChangeField Field, string? Code)
{
    public const string Outdated = "change_outdated";
}
