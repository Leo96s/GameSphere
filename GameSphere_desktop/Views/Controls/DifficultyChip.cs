using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Views.Controls;

/// <summary>The difficulty of an achievement. The colour never goes alone: the name is always written.</summary>
public sealed class DifficultyChip : Border
{
    public static readonly StyledProperty<AchievementDifficulty?> DifficultyProperty =
        AvaloniaProperty.Register<DifficultyChip, AchievementDifficulty?>(nameof(Difficulty));

    private readonly TextBlock _name = new() { FontSize = 12, LineHeight = 18, TextWrapping = TextWrapping.NoWrap };

    public DifficultyChip()
    {
        Child = _name;
        Padding = new Thickness(8, 0);
        CornerRadius = new CornerRadius(999);
        BorderThickness = new Thickness(2);
        BorderBrush = Brushes.Transparent;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public AchievementDifficulty? Difficulty
    {
        get => GetValue(DifficultyProperty);
        set => SetValue(DifficultyProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DifficultyProperty)
        {
            Show();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Texts.Shared.PropertyChanged += Translate;
        if (this.TryFindResource("FontSemiBold", out var found) && found is FontFamily family)
        {
            _name.FontFamily = family;
        }

        Show();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Texts.Shared.PropertyChanged -= Translate;
    }

    private static (string Background, string Ink, TextKey Name) Look(AchievementDifficulty difficulty) => difficulty switch
    {
        AchievementDifficulty.Easy => ("#576067", "#FFFFFF", TextKey.DifficultyEasy),
        AchievementDifficulty.Medium => ("#2B6E2F", "#FFFFFF", TextKey.DifficultyMedium),
        AchievementDifficulty.Hard => ("#1F46D8", "#FFFFFF", TextKey.DifficultyHard),
        AchievementDifficulty.Epic => ("#6D2FB5", "#FFFFFF", TextKey.DifficultyEpic),
        AchievementDifficulty.Legendary => ("#D4941A", "#221600", TextKey.DifficultyLegendary),
        AchievementDifficulty.Unique => ("#B3261E", "#FFFFFF", TextKey.DifficultyUnique),
        _ => ("#0B0C0E", "#FFFFFF", TextKey.DifficultyGodGamer),
    };

    private void Translate(object? sender, PropertyChangedEventArgs change) => Show();

    private void Show()
    {
        IsVisible = Difficulty is not null;
        if (Difficulty is not { } difficulty)
        {
            return;
        }

        var (background, ink, name) = Look(difficulty);
        Background = difficulty == AchievementDifficulty.Legendary ? Shine(background) : new SolidColorBrush(Color.Parse(background));
        _name.Foreground = new SolidColorBrush(Color.Parse(ink));
        _name.Text = Texts.Shared[name];
        BorderBrush = difficulty == AchievementDifficulty.GodGamer ? Rainbow() : Brushes.Transparent;
    }

    // The site moves it. Here it stays still, because a moving one would redraw the window all the time beside a game.
    private static LinearGradientBrush Shine(string gold) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse(gold), 0.3), new GradientStop(Color.Parse("#FFE9A8"), 0.5), new GradientStop(Color.Parse(gold), 0.7),
        },
    };

    private static LinearGradientBrush Rainbow()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        };
        string[] colours = ["#FF5A5F", "#FFB02E", "#3DDC84", "#3FA9FF", "#C56BFF"];
        for (var i = 0; i < colours.Length; i++)
        {
            brush.GradientStops.Add(new GradientStop(Color.Parse(colours[i]), i / (colours.Length - 1.0)));
        }

        return brush;
    }
}
