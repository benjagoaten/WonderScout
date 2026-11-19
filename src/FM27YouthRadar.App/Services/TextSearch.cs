using System.Globalization;
using System.Text;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// Search that ignores case and accents, so "angel hernandez" finds "Ángel Hernández" and "muller" finds
/// "Müller". Letters that are not "a letter + accent" in Unicode (ø, æ, ł, ß ...) are mapped by hand.
/// </summary>
public static class TextSearch
{
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public static bool Contains(string? text, string query) =>
        text != null && Compare.IndexOf(Fold(text), Fold(query), Loose) >= 0;

    public static bool StartsWith(string? text, string query) =>
        text != null && Compare.IsPrefix(Fold(text), Fold(query), Loose);

    /// <summary>Spells out the letters IgnoreNonSpace can't strip (ø → o, æ → ae, ł → l, ß → ss ...).</summary>
    private static string Fold(string s)
    {
        if (s.All(c => c < 128)) return s;
        var b = new StringBuilder(s.Length + 4);
        foreach (char c in s)
            b.Append(c switch
            {
                'ø' or 'Ø' => "o",
                'æ' or 'Æ' => "ae",
                'œ' or 'Œ' => "oe",
                'ł' or 'Ł' => "l",
                'đ' or 'Đ' or 'ð' or 'Ð' => "d",
                'ß' => "ss",
                'þ' or 'Þ' => "th",
                'ı' => "i",
                _ => c.ToString(),
            });
        return b.ToString();
    }
}
