using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Views.Controls;

/// <summary>The colour next to the name of a difficulty on the panel of the achievements. It never goes alone.</summary>
public sealed class DifficultyDot : Control
{
    public static readonly StyledProperty<AchievementDifficulty> DifficultyProperty =
        AvaloniaProperty.Register<DifficultyDot, AchievementDifficulty>(nameof(Difficulty));

    static DifficultyDot() => AffectsRender<DifficultyDot>(DifficultyProperty);

    public AchievementDifficulty Difficulty
    {
        get => GetValue(DifficultyProperty);
        set => SetValue(DifficultyProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var colour = Color.Parse(Difficulty switch
        {
            AchievementDifficulty.Easy => "#6A737A",
            AchievementDifficulty.Medium => "#23843A",
            AchievementDifficulty.Hard => "#4766F0",
            AchievementDifficulty.Epic => "#974AE0",
            AchievementDifficulty.Legendary => "#D4941A",
            AchievementDifficulty.Unique => "#DC2A24",
            _ => "#0B0C0E",
        });
        // The darkest one would not be seen on the panel without its edge.
        var edge = Difficulty == AchievementDifficulty.GodGamer ? new Pen(new SolidColorBrush(Color.Parse("#DFE7EE"))) : null;
        context.DrawRectangle(new SolidColorBrush(colour), edge, new RoundedRect(new Rect(Bounds.Size).Deflate(0.5), 2));
    }
}
