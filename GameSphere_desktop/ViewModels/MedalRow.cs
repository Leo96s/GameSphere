using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>The goals of one tier of a medal.</summary>
public sealed record MedalStep(string Text, bool IsReached, string Description);

/// <summary>One goal of a general achievement.</summary>
public sealed record MedalGoalRow(string Target, AchievementDifficulty? Difficulty, string Xp, bool IsEarned, string State)
{
    public bool IsNotEarned => !IsEarned;
}

/// <summary>
/// A medal or a general achievement. The same one is kept while the answers of the site change, so that what is open and
/// the focus stay.
/// </summary>
public sealed class MedalRow(string id) : ObservableObject
{
    private bool _isOpen;

    public string Id { get; } = id;

    public string Name { get; private set; } = string.Empty;

    /// <summary>The tier and the value.</summary>
    public string Line { get; private set; } = string.Empty;

    public double Ratio { get; private set; }

    public bool IsComplete { get; private set; }

    public string NextText { get; private set; } = string.Empty;

    public string Motif { get; private set; } = string.Empty;

    public int Tier { get; private set; }

    public string GoalText { get; private set; } = string.Empty;

    public string? Xp { get; private set; }

    public bool HasXp => Xp is not null;

    /// <summary>A medal shows its tiers. A general achievement lists its goals, when asked.</summary>
    public IReadOnlyList<MedalStep> Steps { get; private set; } = [];

    public IReadOnlyList<MedalGoalRow> Details { get; private set; } = [];

    public bool HasDetails => Details.Count > 0;

    public string DetailsText { get; private set; } = string.Empty;

    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    internal void Show(Texts texts, SiteMedal medal) => Show(
        texts, Medals.Name(texts, medal.Id), medal.Id, Medals.Value(texts, medal.Id, medal.Value), medal.Value, medal.Tier,
        Medals.GoalsOf(medal), xp: null);

    internal void Show(Texts texts, SiteGeneralAchievement found) => Show(
        texts, Medals.GeneralName(texts, found.Id), Medals.GeneralMotif(found.Id),
        Medals.GeneralValue(texts, found.Id, found.Value), found.Value, found.Tier,
        [.. found.Goals.Select(goal => new MedalGoal(goal.Target, goal.Tier, goal.Xp))],
        texts.With(TextKey.MedalXp, Medals.Number(texts, found.EarnedXp), Medals.Number(texts, found.TotalXp)));

    private void Show(
        Texts texts, string name, string motif, string valueText, long value, int tier, IReadOnlyList<MedalGoal> goals, string? xp)
    {
        var next = goals.FirstOrDefault(goal => value < goal.Target);
        var target = (next ?? goals.LastOrDefault())?.Target ?? 0;
        (Name, Motif, Tier, Xp) = (name, motif, tier, xp);
        Line = $"{Medals.TierName(texts, tier)}. {valueText}";
        IsComplete = next is null && goals.Count > 0;
        Ratio = target > 0 ? Math.Min(1, (double)value / target) : 0;
        // With two goals in one tier, only the second one gives it.
        NextText = goals.Count == 0 ? string.Empty
            : next is null ? texts[TextKey.MedalComplete]
            : texts.With(
                next == goals.Last(goal => goal.Tier == next.Tier) ? TextKey.MedalNext : TextKey.MedalNextStep,
                Medals.TierInSentence(texts, next.Tier), Medals.Number(texts, next.Target));
        // The goal that gave the tier, the last one when it has two. Without a tier, the one that gives the first.
        var shown = goals.LastOrDefault(goal => goal.Tier == (tier > 0 ? tier : goals[0].Tier));
        GoalText = shown is null ? string.Empty : Medals.Number(texts, shown.Target);

        var isGeneral = xp is not null;
        Steps = Kept(Steps, isGeneral ? [] :
        [
            .. goals.GroupBy(goal => goal.Tier).Select(step =>
            {
                var isReached = value >= step.Last().Target;
                var text = Medals.TierName(texts, step.Key) + " "
                    + string.Join($" {texts[TextKey.MedalAnd]} ", step.Select(goal => Medals.Number(texts, goal.Target)));
                return new MedalStep(text, isReached, $"{text}, {State(texts, isReached)}");
            }),
        ]);
        Details = Kept(Details, !isGeneral ? [] :
        [
            .. goals.Select(goal =>
            {
                var isEarned = value >= goal.Target;
                return new MedalGoalRow(
                    Medals.Number(texts, goal.Target), Medals.DifficultyOf(goal.Xp ?? 0),
                    (isEarned ? "+" : "") + Medals.Number(texts, goal.Xp ?? 0) + " XP", isEarned, State(texts, isEarned));
            }),
        ]);
        DetailsText = goals.Count == 1
            ? texts[TextKey.MedalSeeSingleGoal]
            : texts.With(TextKey.MedalSeeGoals, Medals.Number(texts, goals.Count));
        // Without the flag, which the person changes.
        foreach (var property in (string[])
            [
                nameof(Name), nameof(Line), nameof(Ratio), nameof(IsComplete), nameof(NextText), nameof(Motif), nameof(Tier),
                nameof(GoalText), nameof(Xp), nameof(HasXp), nameof(Steps), nameof(Details), nameof(HasDetails), nameof(DetailsText),
            ])
        {
            Raise(property);
        }
    }

    // The same list while nothing in it changed: a new one makes the window build every line again, which is slow with all medals.
    private static IReadOnlyList<T> Kept<T>(IReadOnlyList<T> before, IReadOnlyList<T> now) => before.SequenceEqual(now) ? before : now;

    private static string State(Texts texts, bool isEarned) =>
        texts[isEarned ? TextKey.MedalGoalEarned : TextKey.MedalGoalNotEarned];
}
