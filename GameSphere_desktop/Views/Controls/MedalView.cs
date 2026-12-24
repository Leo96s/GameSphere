using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

namespace GameSphere_desktop.Views.Controls;

/// <summary>
/// The chip of a medal, with the drawings of the site. A higher tier has more legs and grooves, then stars, so the colour is
/// not the only sign. It is a decoration: the text next to it says the same.
/// </summary>
public sealed class MedalView : Control
{
    public static readonly StyledProperty<string> MotifProperty = AvaloniaProperty.Register<MedalView, string>(nameof(Motif), "");
    public static readonly StyledProperty<int> TierProperty = AvaloniaProperty.Register<MedalView, int>(nameof(Tier));
    public static readonly StyledProperty<string> GoalTextProperty = AvaloniaProperty.Register<MedalView, string>(nameof(GoalText), "");

    private const int GodGamer = 9;
    private const int LastGrooved = 5;
    private const string Face = "M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v88a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z";
    private const string Depth = "M16 16a6 6 0 0 1 6-6h18a10 10 0 0 0 20 0h18a6 6 0 0 1 6 6v94a6 6 0 0 1-6 6H22a6 6 0 0 1-6-6z";
    private const string Lit = "M18 102V17a5 5 0 0 1 5-5h16M61.5 12H77";
    private const string Star = "M0-5.5 1.4-1.8 5.2-1.7 2.2.7 3.2 4.5 0 2.3-3.2 4.5-2.2.7-5.2-1.7-1.4-1.8z";
    private const string Unknown = "M50 29l13 13-13 13-13-13z";
    private const string Watch = "M67 43a17 17 0 1 1-34 0a17 17 0 1 1 34 0M50 26v-4M45 22h10";

    private static readonly Dictionary<string, string> Motifs = new()
    {
        ["games"] = "M37 34h12l4 4v14H37zM45 30h12l4 4v14",
        ["hours"] = "M60 42a10 10 0 1 1-20 0a10 10 0 1 1 20 0M50 36v6l4 3",
        ["achievements"] = "M37 45h6v7h-6zM47 38h6v14h-6zM57 31h6v21h-6z",
        ["hard"] = "M45 35l6-6 14 14-6 6zM49.5 39.5l-12 12a2.1 2.1 0 0 0 3 3l12-12",
        ["adventure"] = "M36 52l10-18 6 10 4-6 8 14z",
        ["action"] = "M38 52l18-20M56 32l5-1-1 5M42 44l6 7",
        ["simulation"] = "M50 53V38M50 44c-9 0-11-5-11-10 8 0 11 4 11 10zM50 40c0-6 3-9 10-9 0 6-3 9-10 9z",
        ["platformer"] = "M35 51h10v-7h10v-7h10",
        ["rpg"] = "M50 30l10 4v8c0 6-4 9-10 12-6-3-10-6-10-12v-8z",
        ["puzzle"] = "M38 32h9v4a3 3 0 0 0 6 0v-4h9v20H38z",
        ["survival"] = "M50 30c1 7 9 9 9 16a9 8 0 0 1-18 0c0-4 3-5 4-9 2 2 3 3 3 5 2-3 3-7 2-12z",
        ["finished"] = "M39 54V30M39 31h22l-5 7 5 7H39",
        ["years"] = "M37 33h26v20H37zM37 40h26M43 29v7M57 29v7",
        ["singleGame"] = "M61 42a11 11 0 1 1-4-8M57 27v8h-8",
        ["games10h"] = "M46 45V32a4 4 0 0 1 8 0v13a7 7 0 1 1-8 0zM50 38v12",
        ["games50h"] = "M38 39l12-9 12 9M38 47l12-9 12 9M38 55l12-9 12 9",
        ["games100h"] = "M50 29l4 8 9 1-7 7 2 9-8-5-8 5 2-9-7-7 9-1z",
        ["endlessHours"] = "M50 42c-4-5-6-7-9-7a7 7 0 0 0 0 14c3 0 5-2 9-7s6-7 9-7a7 7 0 0 1 0 14c-3 0-5-2-9-7z",
        ["story"] = "M50 35c-4-3-9-3-13-2v19c4-1 9-1 13 2 4-3 9-3 13-2V33c-4-1-9-1-13 2v19",
        ["complete"] = "M36 34l3 3 5-6M36 48l3 3 5-6M49 35h15M49 49h15",
        ["before2000"] = "M37 30h21l5 5v19H37zM43 30v8h13v-8M42 54v-9h16v9",
        ["years2000"] = "M62 42a12 12 0 1 1-24 0a12 12 0 1 1 24 0M53 42a3 3 0 1 1-6 0a3 3 0 1 1 6 0",
        ["years2010"] = "M41 35h18a9 9 0 0 1 6 16c-4 3-6-3-9-3H44c-3 0-5 6-9 3a9 9 0 0 1 6-16zM43 39v6M40 42h6M57 42h.1",
        ["years2020"] = "M42 53a8 8 0 0 1-1-16 11 11 0 0 1 21 2 7 7 0 0 1-2 14z",
        ["epic"] = "M37 50l-2-18 9 8 6-11 6 11 9-8-2 18zM37 55h26",
        ["fullCard"] = "M39 29h16l7 7v19H39zM44 43l5 5 8-9",
        ["level"] = "M39 41l11-11 11 11M39 53l11-11 11 11",
        ["saves"] = "M50 30v16M43 39l7 7 7-7M37 45v9h26v-9",
        ["shooter"] = "M58 42a8 8 0 1 1-16 0a8 8 0 1 1 16 0M50 29v9M50 46v9M37 42h9M54 42h9",
        ["strategy"] = "M38 55h24M42 55l2-14h12l2 14M40 41V30h5v4h3v-4h4v4h3v-4h5v11z",
        ["indie"] = "M45 47c0-4-5-6-5-10a10 9 0 0 1 20 0c0 4-5 6-5 10zM45 51h10M47 55h6",
        ["racing"] = "M62 42a12 12 0 1 1-24 0a12 12 0 1 1 24 0M38 41h24M50 41v13M46 41a4 4 0 0 0 8 0",
        ["sport"] = "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M50 36l6 4-2 7h-8l-2-7zM50 36v-7M56 40l6-2M54 47l4 6M46 47l-4 6M44 40l-6-2",
        ["fighting"] = "M44 48c0-3-7-3-7-9 0-4 4-5 6-2v-1c0-4 4-6 9-6 7 0 11 4 11 10 0 4-2 6-4 8zM43 37c0 5 3 7 9 6M44 48v7h15v-7",
        ["hackAndSlash"] = "M39 30l20 20M61 30L41 50M54 55l10-10M36 45l10 10M59 50l5 5M41 50l-5 5",
        ["cards"] = "M45 30h17v24H45zM45 33l-8 3 6 19 8-2M53.5 36l4 6-4 6-4-6z",
        ["narrative"] = "M37 31h26v18H49l-8 6v-6h-4zM43 37h14M43 43h9",
        ["arcade"] = "M37 55v-8h26v8zM48 47V38M53 33a5 5 0 1 1-10 0a5 5 0 1 1 10 0M55 43h4",
        ["openWorld"] = "M36 33l9-4 10 4 9-4v22l-9 4-10-4-9 4zM45 29v22M55 33v22",
        ["fantasy"] = "M36 55l17-17M59 29c1 5 2 6 6 7-4 1-5 2-6 7-1-5-2-6-6-7 4-1 5-2 6-7zM42 30v8M38 34h8M61 49v6M58 52h6",
        ["scienceFiction"] = "M50 29c6 4 8 10 8 19H42c0-9 2-15 8-19zM42 41l-5 7v7l5-7M58 41l5 7v7l-5-7M47 52v3M53 52v3M53 39a3 3 0 1 1-6 0a3 3 0 1 1 6 0",
        ["horror"] = "M39 55V40a11 11 0 0 1 22 0v15l-4-3-3 3-4-3-4 3-3-3zM45 39v3M55 39v3",
        ["sandbox"] = "M36 42h17l-2 13H38zM36 42c0-10 17-10 17 0M61 30v14M58 30h6M57 44h8v6a4 4 0 0 1-8 0z",
        ["historical"] = "M38 34l12-5 12 5zM43 39v11M50 39v11M57 39v11M38 55h24M40 50h20",
        ["stealth"] = "M36 36c6-4 22-4 28 0 0 9-4 14-9 12l-5-4-5 4c-5 2-9-3-9-12zM42 40h5M53 40h5",
        ["warfare"] = "M40 44h20a5.5 5.5 0 0 1 0 11H40a5.5 5.5 0 0 1 0-11zM42 44v-9h13v9M55 39h10M41 49.5h.1M50 49.5h.1M59 49.5h.1",
        ["drama"] = "M36 30h28M39 30v25c6-4 9-13 9-25M61 30v25c-6-4-9-13-9-25",
        ["comedy"] = "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M42 43h16a8 8 0 0 1-16 0zM43 37l3-2 3 2M51 37l3-2 3 2",
        ["mystery"] = "M56 39a10 10 0 1 1-20 0a10 10 0 1 1 20 0M53 46l10 9M43 36a4 4 0 0 1 4-3",
        ["business"] = "M37 37h26v18H37zM44 37v-6h12v6M37 45h26M50 43v5",
        ["solo"] = "M56 35a6 6 0 1 1-12 0a6 6 0 1 1 12 0M39 55v-2a11 10 0 0 1 22 0v2",
        ["multiplayer"] = "M48 36a5 5 0 1 1-10 0a5 5 0 1 1 10 0M62 36a5 5 0 1 1-10 0a5 5 0 1 1 10 0M36 54v-2a7 7 0 0 1 14 0v2M50 54v-2a7 7 0 0 1 14 0v2",
        ["coop"] = "M55 42a9 9 0 1 1-18 0a9 9 0 1 1 18 0M63 42a9 9 0 1 1-18 0a9 9 0 1 1 18 0",
        ["splitScreen"] = "M36 31h28v19H36zM50 31v19M43 55h14",
        ["mmo"] = "M53.5 33a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M44 45a6 5 0 0 1 12 0M43.5 45.5a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M63.5 45.5a3.5 3.5 0 1 1-7 0a3.5 3.5 0 1 1 7 0M35 55a5 4 0 0 1 10 0M55 55a5 4 0 0 1 10 0",
        ["battleRoyale"] = "M37 41a13 12 0 0 1 26 0zM37 41l10 10M63 41L53 51M50 41v10M46 51h8v4h-8z",
        ["firstPerson"] = "M35 42c4-7 9-10 15-10s11 3 15 10c-4 7-9 10-15 10s-11-3-15-10zM55 42a5 5 0 1 1-10 0a5 5 0 1 1 10 0",
        ["thirdPerson"] = "M36 35h19v15H36zM55 40l9-5v15l-9-5M41 50l-3 5M50 50l3 5",
        ["topDown"] = "M50 29l12 7v13l-12 7-12-7V36zM38 36l12 7 12-7M50 43v13",
        ["sideView"] = "M37 40h26M43 34l-6 6 6 6M57 34l6 6-6 6M37 53h26",
        ["virtualReality"] = "M36 36h28v17h-8l-3-5h-6l-3 5h-8zM40 36c2-9 18-9 20 0M42 42h.1M58 42h.1",
        ["seriesFan"] = "M37 31h8v24h-8zM45 31h8v24h-8zM53 33l6-1 5 22-6 1zM37 37h16M37 49h16",
        ["seriesCollector"] = "M37 30h11v11H37zM52 30h11v11H52zM37 44h11v11H37zM52 44h11v11H52z",
        ["studios"] = "M37 55V39l9 6v-6l9 6V30h8v25zM43 50h3M52 50h3",
        ["favouriteStudio"] = "M35 42l15-13 15 13M40 39v16h20V39M50 51c-9-5-5-11 0-7 5-4 9 2 0 7z",
        ["countries"] = "M63 42a13 13 0 1 1-26 0a13 13 0 1 1 26 0M37 42h26M50 29c-8 7-8 19 0 26M50 29c8 7 8 19 0 26",
        ["rated80"] = "M37 42h6v13h-6zM43 43l6-13c4 0 6 2 5 7l-1 4h8c3 0 3 3 2 5l-3 7c-1 2-2 2-4 2H43",
        ["rated90"] = "M43 30h14v8a7 7 0 0 1-14 0zM43 33h-6c0 6 3 8 8 8M57 33h6c0 6-3 8-8 8M50 45v6M43 55h14l-2-4H45z",
    };

    // Face, light, edge and ink of each tier, from bronze to god gamer.
    private static readonly string[][] Colours =
    [
        ["#C4824F", "#E8B48C", "#80492A", "#271405"],
        ["#B9C3C8", "#F1F5F7", "#76828A", "#1A2024"],
        ["#DBA92A", "#F8DF8A", "#8D6A0E", "#2A1F00"],
        ["#8FD6C2", "#D6F5EC", "#2F7A67", "#06251D"],
        ["#AEDBFF", "#ECF7FF", "#3A72AE", "#08213B"],
        ["#974AE0", "#D3AEF7", "#52208F", "#FFFFFF"],
        ["#FFB800", "#FFF6D8", "#7A3F00", "#221600"],
        ["#DC2A24", "#FF928C", "#7D100C", "#FFFFFF"],
        ["#0B0C0E", "#4A5157", "#596066", "#FFFFFF"],
    ];

    private static readonly Dictionary<string, Geometry> Parsed = [];

    static MedalView()
    {
        AffectsRender<MedalView>(MotifProperty, TierProperty, GoalTextProperty);
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<MedalView>(AccessibilityView.Raw);
    }

    public MedalView() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>The medals that have a drawing.</summary>
    public static IEnumerable<string> Known => Motifs.Keys;

    /// <summary>The id of a medal. The hours of a genre are those of the genre inside a stopwatch.</summary>
    public string Motif
    {
        get => GetValue(MotifProperty);
        set => SetValue(MotifProperty, value);
    }

    /// <summary>0 without a medal, then up to 9.</summary>
    public int Tier
    {
        get => GetValue(TierProperty);
        set => SetValue(TierProperty, value);
    }

    public string GoalText
    {
        get => GetValue(GoalTextProperty);
        set => SetValue(GoalTextProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        // A tier that the app does not know yet shows as the highest one.
        var tier = Math.Clamp(Tier, 0, GodGamer);
        var isNone = tier == 0;
        var face = isNone ? Find("Sunken") : Colour(tier, 0);
        var edge = isNone ? Find("Edge") : Colour(tier, 2);
        var ink = isNone ? Find("Muted") : Colour(tier, 3);
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 100, Bounds.Width / 100));

        var legs = Math.Clamp(tier + 1, 2, LastGrooved + 1);
        var step = legs > 5 ? 17 : 19;
        var legFill = isNone ? face : Find("Pin");
        for (var i = 0; i < legs; i++)
        {
            var y = 55 - ((legs - 1) * step / 2.0) + (i * step);
            context.DrawRectangle(legFill, new Pen(edge, 1.5), new Rect(2, y, 16, 10), 2, 2);
            context.DrawRectangle(legFill, new Pen(edge, 1.5), new Rect(82, y, 16, 10), 2, 2);
        }

        if (!isNone)
        {
            context.DrawGeometry(edge, null, Parse(Depth, 5));
        }

        var outline = isNone ? new Pen(edge, 2, new DashStyle([2.5, 2], 0))
            : tier == GodGamer ? new Pen(Rainbow(), 3)
            : tier > LastGrooved ? new Pen(edge, 1.5)
            : null;
        context.DrawGeometry(face, outline, Parse(Face));
        if (!isNone)
        {
            context.DrawGeometry(null, new Pen(Colour(tier, 1), 2.5, lineCap: PenLineCap.Round), Parse(Lit));
        }

        DrawMotif(context, ink);
        DrawGoal(context, ink);

        var grooves = tier > LastGrooved ? 0 : tier;
        for (var i = 0; i < grooves; i++)
        {
            var x = 52 - (grooves * 5) + (i * 10);
            context.DrawLine(new Pen(ink, 3.5), new Point(x, 98), new Point(x + 6, 98));
        }

        var stars = Math.Max(0, tier - LastGrooved);
        for (var i = 0; i < stars; i++)
        {
            using (context.PushTransform(Matrix.CreateTranslation(50 - ((stars - 1) * 6.5) + (i * 13), 99)))
            {
                context.DrawGeometry(ink, null, Parse(Star));
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(104, 129);

    private static IBrush Colour(int tier, int part) => new SolidColorBrush(Color.Parse(Colours[tier - 1][part]));

    private static IBrush Rainbow()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        string[] colours = ["#FF5A5F", "#FFB02E", "#3DDC84", "#3FA9FF", "#C56BFF"];
        for (var i = 0; i < colours.Length; i++)
        {
            brush.GradientStops.Add(new GradientStop(Color.Parse(colours[i]), i / (colours.Length - 1.0)));
        }

        return brush;
    }

    private static Geometry Parse(string path) => Parsed.TryGetValue(path, out var found) ? found : Parsed[path] = Geometry.Parse(path);

    private static Geometry Parse(string path, double down)
    {
        var geometry = Geometry.Parse(path);
        geometry.Transform = new TranslateTransform(0, down);
        return geometry;
    }

    private IBrush Find(string name) => this.TryFindResource(name, ActualThemeVariant, out var found) && found is IBrush brush
        ? brush
        : Brushes.Gray;

    private void DrawMotif(DrawingContext context, IBrush ink)
    {
        var isHours = Motif.EndsWith("Hours", StringComparison.Ordinal) && !Motifs.ContainsKey(Motif);
        var motif = Parse(Motifs.GetValueOrDefault(isHours ? Motif[..^5] : Motif, Unknown));
        var pen = new Pen(ink, 2.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        if (!isHours)
        {
            context.DrawGeometry(null, pen, motif);
            return;
        }

        context.DrawGeometry(null, pen, Parse(Watch));
        using (context.PushTransform(Matrix.CreateTranslation(-50, -42) * Matrix.CreateScale(0.6, 0.6) * Matrix.CreateTranslation(50, 43)))
        {
            context.DrawGeometry(null, new Pen(ink, 3.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), motif);
        }
    }

    private void DrawGoal(DrawingContext context, IBrush ink)
    {
        // Counted without separators, which change with the language.
        var digits = GoalText.Count(char.IsDigit);
        var size = digits > 5 ? 15 : digits > 4 ? 16 : digits > 3 ? 17 : 22;
        var family = this.TryFindResource("FontBlack", out var found) && found is FontFamily black ? black : FontFamily.Default;
        var text = new FormattedText(
            GoalText, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(family), size, ink);
        context.DrawText(text, new Point(50 - (text.Width / 2), 85 - text.Baseline));
    }
}
