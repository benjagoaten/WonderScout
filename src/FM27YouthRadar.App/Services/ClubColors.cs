using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// Finds a club's colours from its logo (from your logo pack): the most common strong colour, plus a
/// second one that is clearly different (Brøndby: yellow + blue, Monaco: red + white).
/// Greys, near-black and near-white pixels are ignored unless the logo has nothing else.
/// Results are cached per club, so each logo is only analysed once.
/// </summary>
public static class ClubColors
{
    public sealed record Pair(Color Primary, Color Secondary);

    private static readonly ConcurrentDictionary<int, Pair?> Cache = new();
    public static readonly Color Fallback = Color.FromRgb(0x1D, 0xE9, 0xB6); // app mint

    public static Pair? For(int clubUid)
    {
        if (clubUid <= 0) return null;
        if (Cache.TryGetValue(clubUid, out var known)) return known;
        // No logo (yet): not cached, so it is found once the graphics have finished loading.
        if (GraphicsLibrary.Current.Get(PictureKind.Club, clubUid, 48) is not BitmapSource bmp) return null;
        Pair? pair;
        try { pair = Analyse(bmp); }
        catch { pair = null; }
        return Cache[clubUid] = pair;
    }

    /// <summary>Forget everything (after the graphics were reloaded).</summary>
    public static void Clear() => Cache.Clear();

    private static Pair? Analyse(BitmapSource source)
    {
        var bmp = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = bmp.PixelWidth, h = bmp.PixelHeight, stride = w * 4;
        var px = new byte[h * stride];
        bmp.CopyPixels(px, stride, 0);

        // 24 hue buckets (15° each), weighted by saturation, plus a "neutral" tally for grey logos.
        var weight = new double[24];
        var sumR = new double[24]; var sumG = new double[24]; var sumB = new double[24];
        double lightN = 0, darkN = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            if (px[i + 3] < 200) continue; // transparent background
            double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double v = max, s = max == 0 ? 0 : (max - min) / max;
            if (s < 0.22 || v < 0.18)
            {
                if (v > 0.8) lightN++; else if (v < 0.25) darkN++;
                continue;
            }
            double hue = Hue(r, g, b, max, min);
            int bin = (int)(hue / 15) % 24;
            double wgt = s * (0.5 + v);
            weight[bin] += wgt; sumR[bin] += r * wgt; sumG[bin] += g * wgt; sumB[bin] += b * wgt;
        }

        int first = Array.IndexOf(weight, weight.Max());
        if (weight[first] < 4) // hardly any colour: a black/white/grey logo
        {
            var neutral = lightN >= darkN ? Color.FromRgb(0xE5, 0xE7, 0xEB) : Color.FromRgb(0x9C, 0xA3, 0xAF);
            return new Pair(neutral, Color.FromRgb(0x4B, 0x55, 0x63));
        }
        Color primary = Avg(first);

        // second colour: strongest bucket at least 60° away from the first
        int second = -1;
        for (int k = 0; k < 24; k++)
        {
            int dist = Math.Min(Math.Abs(k - first), 24 - Math.Abs(k - first));
            if (dist >= 4 && weight[k] > 1.5 && (second < 0 || weight[k] > weight[second])) second = k;
        }
        Color secondary = second >= 0 ? Avg(second)
            : lightN > darkN ? Color.FromRgb(0xE5, 0xE7, 0xEB) : Darken(primary, 0.45);

        return new Pair(Readable(primary), secondary);

        Color Avg(int k) => Color.FromRgb(
            (byte)(255 * sumR[k] / weight[k]), (byte)(255 * sumG[k] / weight[k]), (byte)(255 * sumB[k] / weight[k]));
    }

    private static double Hue(double r, double g, double b, double max, double min)
    {
        double d = max - min;
        if (d == 0) return 0;
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    /// <summary>Very dark club colours (navy, maroon) are lifted a little so they show on the dark background.</summary>
    private static Color Readable(Color c)
    {
        double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        if (lum >= 0.35) return c;
        double f = 0.35 / Math.Max(lum, 0.05);
        return Color.FromRgb(Lift(c.R), Lift(c.G), Lift(c.B));
        byte Lift(byte x) => (byte)Math.Min(255, x * f + 30);
    }

    private static Color Darken(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
}
