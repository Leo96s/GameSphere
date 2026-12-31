using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One line of the achievements of a game. They are all in one list, so that only those on the screen are made.</summary>
public abstract record AchievementLine;

public sealed record AchievementHeading(string Text, string? Count = null) : AchievementLine;

/// <summary>A sentence where the achievements would be.</summary>
public sealed record AchievementSentence(string Text) : AchievementLine;

/// <param name="NextId">The first that the button brings, which takes the focus.</param>
public sealed record AchievementShowAll(Command Command, string Text, int NextId) : AchievementLine;

/// <summary>Those of Steam that are secret and still to be won, all in one line.</summary>
public sealed record AchievementHidden(string Text, string Body) : AchievementLine;

public sealed record AchievementRow : AchievementLine
{
    public required int Id { get; init; }

    public required AchievementState State { get; init; }

    public required string Name { get; init; }

    /// <summary>What to do.</summary>
    public string? Task { get; init; }

    public string? Rarity { get; init; }

    /// <summary>Said of those that the app of a PC detected.</summary>
    public string? Detected { get; init; }

    public bool IsDetected => Detected is not null;

    /// <summary>Said when the line is not in the page of its game.</summary>
    public string? GameTitle { get; init; }

    public required AchievementDifficulty Difficulty { get; init; }

    public required string DifficultyName { get; init; }

    public required string Xp { get; init; }

    /// <summary>When it was won.</summary>
    public string? EarnedText { get; init; }

    /// <summary>Said, and not shown: whether it was won.</summary>
    public required string StateText { get; init; }

    public string? Progress { get; init; }

    public double Ratio { get; init; }

    /// <summary>The glyph that shows when there is no image.</summary>
    public required string Symbol { get; init; }

    public required CoverViewModel Icon { get; init; }

    public bool IsDone => State == AchievementState.Done;

    public bool IsNotDone => !IsDone;

    public bool HasTask => !string.IsNullOrEmpty(Task);

    public bool HasRarity => Rarity is not null;

    public bool HasProgress => Progress is not null;

    public bool HasGameTitle => GameTitle is not null;

    public bool HasEarnedText => EarnedText is not null;

    public string Description => string.Join(
        ", ", new[] { Name, Task, GameTitle, Detected, DifficultyName, Xp, Rarity, Progress, StateText }.Where(part => part is not null));

    /// <param name="zone">Of this PC, for the date.</param>
    internal static AchievementRow Of(Texts texts, TimeZoneInfo zone, SiteAchievement item, CoverViewModel icon)
    {
        var done = item.State == AchievementState.Done;
        var steam = item.Steam;
        var portuguese = texts.Language == Language.Portuguese;
        string? Said(SiteText? text) => text is null ? null : portuguese ? text.Pt : text.En;

        var (name, task) = AchievementLooks.Of(texts, item.Metric, item.Target, item.Position, item.Positions);
        if (steam is not null)
        {
            (name, task) = (Said(steam.Name) ?? texts[TextKey.HiddenAchievement], Said(steam.Description)!);
        }

        string? earned = null;
        if (done && item.EarnedAt is { } at)
        {
            var local = TimeZoneInfo.ConvertTime(at, zone);
            earned = texts.With(TextKey.AchUnlockedAt, texts.Date(local), local.ToString("HH:mm", texts.Culture));
        }

        string Number(long value) => value.ToString("N0", texts.Culture);
        return new AchievementRow
        {
            Id = item.Id,
            State = item.State,
            Name = name,
            Task = task,
            Detected = item.Source == "app" ? texts[TextKey.DetectedByApp] : null,
            Rarity = steam is null ? null
                : steam.Percent is > 0 and < 0.1 ? texts.With(TextKey.RarityBelow, 0.1.ToString("0.#", texts.Culture))
                : texts.With(TextKey.Rarity, steam.Percent.ToString("0.#", texts.Culture)),
            Difficulty = item.Difficulty,
            DifficultyName = texts[AchievementLooks.NameOf(item.Difficulty)],
            Xp = (done ? "+" : "") + texts.With(TextKey.XpAmount, Number(item.Xp)),
            EarnedText = earned,
            StateText = done ? earned ?? texts[TextKey.EarnedState]
                : item.State == AchievementState.InProgress ? $"{texts[TextKey.AchTodoGroup]}, {texts[TextKey.InProgressState]}"
                : texts[TextKey.AchTodoGroup],
            Progress = steam is null && item.State == AchievementState.InProgress
                ? $"{Number(item.Progress)} / {Number(item.Target)}"
                : null,
            Ratio = item.Target > 0 ? Math.Min(1, (double)item.Progress / item.Target) : 0,
            Symbol = AchievementLooks.SymbolOf(item.Metric),
            Icon = icon,
        };
    }
}

public sealed record SaveRow(string Version, string Date, string FileName, string Size, string Reader, bool IsNewest);

public sealed record HoursRow(string Name, string Hours, bool Counts, string Date, SitePlayTimeSource Source);

public sealed record AddOnRow(string Name, string Hours);
