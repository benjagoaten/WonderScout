using FM27YouthRadar.Core.Localization;
using System.Globalization;

namespace FM27YouthRadar.Core.Models;

/// <summary>Formats market values the way FM shows them in Danish: "26 mio. kr.", "850 t. kr.".</summary>
public static class MoneyFormat
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    public static string Value(Player p, Currency? c)
    {
        if (p.IsNotForSale) return L.T("Ikke til salg");
        if (!p.HasValue) return "-";
        return Amount(c?.FromBase(p.ValueBase) ?? p.ValueBase, c?.Symbol);
    }

    public static string Amount(double v, string? symbol)
    {
        string sym = symbol ?? L.T("(basisvaluta)");
        return v >= 1_000_000
            ? L.F("{0} mio. {1}", (v / 1_000_000).ToString(v >= 10_000_000 ? "0" : "0.#", L.Culture), sym)
            : L.F("{0} t. {1}", (v / 1_000).ToString("0", L.Culture), sym);
    }

    /// <summary>Sort key: not-for-sale sorts above everything, no value below everything.</summary>
    public static double SortKey(Player p, Currency? c) =>
        p.IsNotForSale ? double.MaxValue : p.HasValue ? c?.FromBase(p.ValueBase) ?? p.ValueBase : -1;
}
