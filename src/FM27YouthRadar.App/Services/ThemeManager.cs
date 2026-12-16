using FM27YouthRadar.Core.Localization;
using System.Windows;
using System.Windows.Media;

namespace FM27YouthRadar.App.Services;

/// <summary>A theme you can pick in Indstillinger: a main colour (accent) and a second colour.</summary>
public sealed class ThemeOption(string key, string name, string description, Color accent, Color accent2)
{
    public string Key { get; } = key;
    public string Name => L.T(name);
    public string Description => L.T(description);
    public Color Accent { get; set; } = accent;
    public Color Accent2 { get; set; } = accent2;
    public Brush Swatch
    {
        get
        {
            var b = new LinearGradientBrush(Accent, Accent2, 45);
            b.Freeze();
            return b;
        }
    }
}

/// <summary>
/// The app's colours. Every colour that follows the theme is an app-level resource (AccentBrush, AccentGradient,
/// BgBrush...) that the XAML uses with DynamicResource, so Apply() recolours the whole app live.
/// The standard theme ("Min klub") takes its colours from the logo of the club chosen as "my club";
/// colours that would be unreadable on the dark background (navy, black, white) are lightened or swapped.
/// </summary>
public static class ThemeManager
{
    public const string ClubKey = "club";

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly IReadOnlyList<ThemeOption> Presets = new[]
    {
        new ThemeOption("ws", "WonderScout", "Brand-orange og varm gul", C("#FF681F"), C("#FFB547")),
        new ThemeOption("night", "Nattekamp", "Mint og blå, appens klassiske look", C("#1DE9B6"), C("#3B82F6")),
        new ThemeOption("ucl", "Champions Night", "Kongeblå og guld", C("#60A5FA"), C("#FACC15")),
        new ThemeOption("derby", "Derby", "Rød og orange, fuld knald på", C("#FB7185"), C("#F59E0B")),
        new ThemeOption("royal", "Royal", "Lilla og pink", C("#A78BFA"), C("#F472B6")),
        new ThemeOption("gold", "Guld", "Guld og kobber", C("#FBBF24"), C("#F97316")),
        new ThemeOption("ice", "Is", "Isblå og lavendel", C("#67E8F9"), C("#818CF8")),
        new ThemeOption("pitch", "Græstæppe", "Lime og grøn, som en nyslået bane", C("#A3E635"), C("#22C55E")),
    };

    public static Color Accent { get; private set; } = C("#1DE9B6");
    public static Color Accent2 { get; private set; } = C("#3B82F6");

    /// <summary>Raised after the colours changed (the window re-tints its background light).</summary>
    public static event Action? Changed;

    /// <summary>The club's two colours made readable on the dark background; null if the logo isn't loaded.</summary>
    public static (Color A, Color B)? ClubPalette(int? clubUid)
    {
        if (clubUid is not int uid || ClubColors.For(uid) is not { } pair) return null;
        return Fit(pair.Primary, pair.Secondary);
    }

    /// <summary>Colours for a theme key; the club theme falls back to Nattekamp until its logo is known.</summary>
    public static (Color A, Color B) Resolve(string? key, int? clubUid)
    {
        if (key == ClubKey || string.IsNullOrEmpty(key))
            return ClubPalette(clubUid) ?? (Presets[0].Accent, Presets[0].Accent2);
        var p = Presets.FirstOrDefault(x => x.Key == key) ?? Presets[0];
        return (p.Accent, p.Accent2);
    }

    public static void Apply(Color a, Color b)
    {
        Accent = a; Accent2 = b;
        var r = Application.Current.Resources;
        r["AccentColor"] = a;
        r["Accent2Color"] = b;
        r["AccentBrush"] = Solid(a);
        r["Accent2Brush"] = Solid(b);
        r["AccentSoftBrush"] = Solid(Alpha(a, 0x1F));
        r["AccentHoverBrush"] = Solid(Alpha(a, 0x33));
        r["AccentEdgeBrush"] = Solid(Alpha(a, 0x55));
        r["SelectedBrush"] = Solid(Alpha(a, 0x22));
        r["OnAccentBrush"] = Solid(Luminance(a) > 0.42 ? Shade(a, 0.10, 0.9) : Colors.White);
        r["AccentGradient"] = Linear(new(0, 0), new(1, 0), (a, 0), (b, 1));
        // compact, flat look: solid fills, hairlines, the accent only where it means something
        r["PrimaryButtonBrush"] = Solid(a);
        r["NavSelectedBrush"] = Solid(Alpha(a, 0x1C));
        r["RowSelectedBrush"] = Solid(Alpha(a, 0x1A));
        r["CardEdgeBrush"] = Solid(Color.FromArgb(0x16, 255, 255, 255));
        r["AccentTopEdgeBrush"] = Solid(Alpha(a, 0x00));
        // the background: almost black, with just a hint of the second colour
        r["BgBrush"] = Solid(FromHsl(Hue(b), 0.22, 0.045));
        r["SidebarBrush"] = Solid(Color.FromArgb(0x07, 255, 255, 255));
        r["RadarBeam"] = RadarBeam(a);
        r["TitleBrush"] = Solid(Color.FromRgb(0xF4, 0xF6, 0xFA));
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ making club colours readable

    private static bool IsNeutral(Color c) => Saturation(c) < 0.2 || Lightness(c) < 0.1 || Lightness(c) > 0.93;

    private static (Color A, Color B) Fit(Color p, Color s)
    {
        if (IsNeutral(p) && !IsNeutral(s)) (p, s) = (s, p);
        if (IsNeutral(p))   // black and white clubs: an elegant silver theme
            return (C("#E2E8F0"), C("#94A3B8"));
        var a = FromHsl(Hue(p), Math.Max(0.6, Saturation(p)), Math.Clamp(Lightness(p), 0.56, 0.7));
        Color b;
        if (IsNeutral(s) || HueDistance(Hue(p), Hue(s)) < 22)
            b = FromHsl((Hue(p) + 40) % 360, Math.Max(0.55, Saturation(p)), 0.6);   // a neighbour colour
        else
            b = FromHsl(Hue(s), Math.Max(0.55, Saturation(s)), Math.Clamp(Lightness(s), 0.55, 0.68));
        return (a, b);
    }

    private static double HueDistance(double x, double y) { double d = Math.Abs(x - y) % 360; return d > 180 ? 360 - d : d; }

    // ------------------------------------------------------------------ colour helpers

    private static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static Color Shade(Color c, double lightness, double minSat = 0) =>
        FromHsl(Hue(c), Math.Max(minSat * Saturation(c), Saturation(c) * 0.9), lightness);

    private static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static LinearGradientBrush Linear(Point start, Point end, params (Color c, double o)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(c, o));
        b.Freeze();
        return b;
    }

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static (double H, double S, double L) Hsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h *= 60;
        }
        return (h, s, l);
    }
    private static double Hue(Color c) => Hsl(c).H;
    private static double Saturation(Color c) => Hsl(c).S;
    private static double Lightness(Color c) => Hsl(c).L;

    private static Color FromHsl(double h, double s, double l)
    {
        s = Math.Clamp(s, 0, 1); l = Math.Clamp(l, 0, 1);
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double T(double t)
        {
            t = (t % 1 + 1) % 1;
            if (t < 1 / 6.0) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2 / 3.0) return p + (q - p) * (2 / 3.0 - t) * 6;
            return p;
        }
        double hh = h / 360;
        return Color.FromRgb((byte)Math.Round(T(hh + 1 / 3.0) * 255), (byte)Math.Round(T(hh) * 255), (byte)Math.Round(T(hh - 1 / 3.0) * 255));
    }

    /// <summary>The sweeping radar beam on the logo while a scan runs, in the accent colour.</summary>
    private static DrawingBrush RadarBeam(Color a)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, Geometry.Parse("M0,0 L100,0 100,100 0,100 Z")));
        var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0.55, 1) };
        fill.GradientStops.Add(new GradientStop(Alpha(a, 0), 0.25));
        fill.GradientStops.Add(new GradientStop(Alpha(a, 0xA0), 1));
        group.Children.Add(new GeometryDrawing(fill, null, Geometry.Parse("M50,50 L50,2 A48,48 0 0 1 98,50 Z")));
        group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Alpha(a, 0xE0)), 2), Geometry.Parse("M50,50 L98,50")));
        var brush = new DrawingBrush(group) { Stretch = Stretch.Uniform };
        brush.Freeze();
        return brush;
    }
}
