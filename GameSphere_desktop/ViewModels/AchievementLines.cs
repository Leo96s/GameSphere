using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>One line of the achievements of a game. They are all in one list, so that only those on the screen are made.</summary>
public abstract record AchievementLine;

public sealed record AchievementHeading(string Text, string? Count = null) : AchievementLine;

/// <summary>A sentence where the achievements would be.</summary>
public sealed record AchievementSentence(string Text) : AchievementLine;

public sealed record AchievementShowAll(Command Command) : AchievementLine;

public sealed record AchievementRow : AchievementLine
{
    public required AchievementState State { get; init; }

    public required bool IsSteam { get; init; }

    /// <summary>One of the closest to be done, at the top.</summary>
    public bool IsNear { get; init; }

    public required string Name { get; init; }

    /// <summary>What to do, for those of Steam.</summary>
    public string? Task { get; init; }

    public string? Rarity { get; init; }

    /// <summary>Said of those that the app of a PC detected.</summary>
    public string? Detected { get; init; }

    public bool IsDetected => Detected is not null;

    public required AchievementDifficulty Difficulty { get; init; }

    public required string DifficultyName { get; init; }

    public required string Xp { get; init; }

    /// <summary>When it was won, or that it was not.</summary>
    public required string StateText { get; init; }

    public string? Progress { get; init; }

    public double Ratio { get; init; }

    public bool IsHidden { get; init; }

    public required CoverViewModel Icon { get; init; }

    public bool IsDone => State == AchievementState.Done;

    public bool IsNotDone => !IsDone;

    public bool HasTask => Task is not null;

    public bool HasRarity => Rarity is not null;

    public bool HasProgress => Progress is not null;

    public bool ShowsTrophy => IsSteam && !IsHidden;

    public bool ShowsLock => IsSteam && IsHidden;

    public string Description => string.Join(", ", new[] { Name, Task, Detected, Rarity, DifficultyName, Xp, Progress, StateText }.Where(part => part is not null));
}

public sealed record SaveRow(string Version, string Date, string FileName, string Size, string Reader, bool IsNewest);

public sealed record HoursRow(string Name, string Hours, bool Counts, string Date, SitePlayTimeSource Source);

public sealed record AddOnRow(string Name, string Hours);
