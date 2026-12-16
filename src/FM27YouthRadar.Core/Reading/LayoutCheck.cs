using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Reading;

/// <summary>
/// Decides whether a known profile may be used on a game build it was not made for (after an FM patch).
/// Most patches don't move any fields, so the old offsets keep working - but that must be proven, not assumed.
/// Every field group the app shows has at least one check that fails if that field moved. One failure = the
/// profile is not used and nothing is shown.
/// </summary>
public static class LayoutCheck
{
    public const int MinPlayers = 2000;

    /// <summary>Returns what is wrong, in words. Empty list = the layout is proven to fit.</summary>
    public static List<string> Run(ScanResult r)
    {
        var bad = new List<string>();
        var ps = r.Players;
        if (ps.Count < MinPlayers) { bad.Add($"only {ps.Count} players"); return bad; }

        double Share(Func<Player, bool> f) => ps.Count(f) / (double)ps.Count;
        void AtLeast(string what, double share, double min)
        {
            if (!(share >= min)) bad.Add($"{what}: {share:P1} (needs {min:P0})");
        }

        AtLeast("valid objects", (ps.Count + r.WomenExcluded + r.Duplicates) / (double)Math.Max(1, r.ObjectsFound), 0.97);

        // Female flag: every full database has some women, and they are a small minority. If the flag had moved,
        // women could slip into the lists, so "none found" also counts as a failure.
        double women = r.WomenExcluded / (double)r.ObjectsFound;
        if (r.WomenExcluded == 0 || women > 0.15) bad.Add($"female flag: {r.WomenExcluded} women of {r.ObjectsFound}");

        // ...and they are clearly shorter than the men (about 168 cm vs 182 cm)
        else if (r.WomenAverageHeight is < 155 or > 174) bad.Add($"female flag: excluded players average {r.WomenAverageHeight:F0} cm");

        // Date, birth dates
        if (r.GameDate is not { Year: >= 2024 and <= 2150 }) bad.Add($"game date: {r.GameDate?.ToString() ?? "not found"}");
        else AtLeast("age 14-50", Share(p => p.Age is >= 14 and <= 50), 0.97);

        // Identity: names, unique IDs
        AtLeast("names", Share(p => IsName(p.SecondName) || IsName(p.FirstName) || IsName(p.CommonName)), 0.98);
        AtLeast("first names", Share(p => IsName(p.FirstName)), 0.90);
        AtLeast("surnames", Share(p => IsName(p.SecondName)), 0.90);
        AtLeast("unique IDs", Share(p => p.Uid > 0), 0.999);
        if (ps.Any(p => p.FullName != null) && ps.Where(p => p.FullName != null).Count(p => IsName(p.FullName)) < ps.Count(p => p.FullName != null) * 0.98)
            bad.Add("full names");
        // The nickname is empty for most players; when it is filled in it must be text.
        var nick = ps.Where(p => p.CommonName != null).ToList();
        if (nick.Count > ps.Count * 0.5 || nick.Count(p => !IsName(p.CommonName)) > nick.Count * 0.05) bad.Add($"nicknames ({nick.Count})");

        AtLeast("first name differs from surname", Share(p => p.FirstName != p.SecondName), 0.95);
        if (nick.Count < ps.Count * 0.005) bad.Add($"nicknames: only {nick.Count}");
        var full = ps.Where(p => p.FullName != null).ToList();
        if (full.Count < ps.Count * 0.005 || full.Count(p => Shares(p.FullName!, p)) < full.Count * 0.7) bad.Add($"full names: {full.Count}, {full.Count(p => Shares(p.FullName!, p))} fit");
        // FM's numbering: a big share of every database has IDs just above 2,000,000,000 and none far beyond it.
        AtLeast("IDs above 2 billion", Share(p => p.Uid >= 2_000_000_000), 0.10);
        AtLeast("IDs below 2.1 billion", Share(p => p.Uid < 2_100_000_000), 0.9999);
        if (r.Duplicates > r.ObjectsFound * 0.10) bad.Add($"duplicate IDs: {r.Duplicates}");
        if (ps.Select(p => p.InternalId).Distinct().Count() < ps.Count * 0.98) bad.Add("row ids");

        // Nations: FM's ID for Denmark is 764 in every database
        var den = ps.Select(p => p.Nation).FirstOrDefault(n => n?.Code == "DEN");
        if (den == null || den.Uid != 764) bad.Add($"nation code/ID: Denmark = {den?.Uid.ToString() ?? "not found"}");
        if (den?.Currency is not { } c || c.BaseRateSuspicious()) bad.Add("currency");
        else if (c.Symbol is not { Length: >= 1 and <= 5 } || !IsName(c.Name)) bad.Add($"currency text '{c.Name}' '{c.Symbol}'");

        // Clubs (the pointer target is also checked to really be a club)
        AtLeast("players with a club", Share(p => p.Club != null), 0.30);
        var clubs = ps.Select(p => p.Club).OfType<Club>().DistinctBy(x => x.Address).ToList();
        if (clubs.Count < 100 || clubs.Select(x => x.Uid).Distinct().Count() < clubs.Count * 0.98) bad.Add($"club IDs ({clubs.Count} clubs)");
        if (clubs.Count(x => x.Nation != null) < clubs.Count * 0.95) bad.Add("club nations");

        // Well-known clubs keep the same FM ID for ever
        var known = new (int Uid, string Text)[] { (1736, "Madrid"), (1708, "Barcelona"), (602, "Arsenal"), (676, "Liverpool"), (992, "Ajax"), (1139, "Juventus"), (1871, "Galatasaray"), (1569, "Celtic"), (1487, "Benfica"), (496, "ndby") };
        int hits = known.Count(k => clubs.Any(x => x.Uid == k.Uid && x.Name.Contains(k.Text, StringComparison.OrdinalIgnoreCase)));
        if (hits < 3) bad.Add($"club IDs: {hits} of {known.Length} known clubs");
        if (clubs.Count(x => IsName(x.ShortName)) < clubs.Count * 0.9) bad.Add("club short names");

        // Ability: CA never above PA, sensible spread
        AtLeast("CA <= PA", Share(p => p.CurrentAbility <= p.PotentialAbility), 0.97);
        double meanCa = ps.Average(p => (double)p.CurrentAbility), meanPa = ps.Average(p => (double)p.PotentialAbility);
        if (meanCa is < 25 or > 140 || meanPa < meanCa + 3) bad.Add($"ability averages: CA {meanCa:F0}, PA {meanPa:F0}");

        CheckAttributes(ps, bad);

        AtLeast("height", Share(p => p.HeightCm != null), 0.97);
        double meanH = ps.Where(p => p.HeightCm != null).Select(p => (double)p.HeightCm!.Value).DefaultIfEmpty(0).Average();
        if (meanH is < 172 or > 190) bad.Add($"average height {meanH:F0} cm");

        // Value: rises with ability (best tenth vs. worst tenth of players with a value)
        var valued = ps.Where(p => p.ValueBase > 0 && !p.IsNotForSale).OrderBy(p => p.CurrentAbility).ToList();
        if (valued.Count < ps.Count * 0.05) bad.Add($"values: only {valued.Count} players have one");
        else
        {
            int t = valued.Count / 10;
            long max = valued.Max(p => p.ValueBase);
            if (max is < 30_000_000 or > 400_000_000) bad.Add($"highest value {max:N0}");
            if (!ps.Any(p => p.IsNotForSale)) bad.Add("no player is marked not for sale");
            if (valued.TakeLast(t).Average(p => (double)p.ValueBase) < 3 * valued.Take(t).Average(p => (double)p.ValueBase))
                bad.Add("values don't rise with ability");
        }

        // Contracts of club players: expiry in the years around now, and better players earn more
        var contracts = ps.Where(p => p.Club != null && p.Contract is { Expires: not null, WeeklyWageBase: > 0 }).OrderBy(p => p.CurrentAbility).ToList();
        if (r.GameDate is DateOnly today)
        {
            if (contracts.Count < ps.Count * 0.10) bad.Add($"contracts: only {contracts.Count}");
            else
            {
                double ok = contracts.Count(p => p.Contract!.Expires!.Value.Year >= today.Year - 1 && p.Contract.Expires.Value.Year <= today.Year + 12) / (double)contracts.Count;
                AtLeast("contract expiry", ok, 0.95);
                int t = contracts.Count / 10;
                double top = contracts.TakeLast(t).Average(p => (double)p.Contract!.WeeklyWageBase);
                if (top is < 1_000 or > 300_000) bad.Add($"wages: top tenth earns {top:N0} a week");
                if (contracts.TakeLast(t).Average(p => (double)p.Contract!.WeeklyWageBase) < 3 * contracts.Take(t).Average(p => (double)p.Contract!.WeeklyWageBase))
                    bad.Add("wages don't rise with ability");
            }
        }
        return bad;
    }

    /// <summary>
    /// Positions and attributes: values in range, and goalkeepers must be far better than outfield players in each
    /// goalkeeping attribute (and worse in finishing/dribbling). If the block moved by even one byte, some of these
    /// land on a neighbouring attribute and the difference disappears.
    /// </summary>
    private static void CheckAttributes(List<Player> ps, List<string> bad)
    {
        var withPos = ps.Where(p => p.Attributes != null && p.PositionRatings.Length == Positions.Count).ToList();
        int posOk = withPos.Count(p => p.PositionRatings.All(x => x <= 20) && p.PositionRatings.Max() >= 15);
        if (posOk < ps.Count * 0.95) bad.Add($"positions: {posOk} of {ps.Count}");
        int attrOk = withPos.Count(p => p.Attributes!.Raw.All(x => x is >= 1 and <= 100));
        if (attrOk < ps.Count * 0.95) bad.Add($"attribute range: {attrOk} of {ps.Count}");

        var gk = withPos.Where(p => p.PositionRatings[(int)Pos.GK] >= 18).ToList();
        var outfield = withPos.Where(p => p.PositionRatings[(int)Pos.GK] <= 5).ToList();
        double gkShare = gk.Count / (double)Math.Max(1, ps.Count);
        if (gkShare is < 0.05 or > 0.20 || outfield.Count < ps.Count / 2)
        {
            bad.Add($"goalkeeper share {gkShare:P1}");
            return;
        }
        double Diff(Attr a) => gk.Average(p => (double)p.Attributes!.RawValue(a)) - outfield.Average(p => (double)p.Attributes!.RawValue(a));
        foreach (var a in new[] { Attr.Handling, Attr.AerialReach, Attr.CommandOfArea, Attr.Communication, Attr.Kicking, Attr.Throwing, Attr.OneOnOnes, Attr.Reflexes })
            if (Diff(a) < 15) bad.Add($"{a}: keepers only {Diff(a):F0} better");
        foreach (var a in new[] { Attr.Finishing, Attr.Dribbling, Attr.Tackling, Attr.OffTheBall })
            if (Diff(a) > -10) bad.Add($"{a}: keepers {Diff(a):F0} vs outfield");

        // Right- and left-sided players: the matching foot must be clearly stronger
        double Foot(Pos pos, Attr strong, Attr weak)
        {
            var l = outfield.Where(p => p.PositionRatings[(int)pos] >= 19).ToList();
            return l.Count < 50 ? 99 : l.Average(p => (double)(p.Attributes!.RawValue(strong) - p.Attributes.RawValue(weak)));
        }
        if (Foot(Pos.DR, Attr.RightFoot, Attr.LeftFoot) < 15) bad.Add("right foot of right backs");
        if (Foot(Pos.DL, Attr.LeftFoot, Attr.RightFoot) < 15) bad.Add("left foot of left backs");
    }

    /// <summary>The full name contains the first name, surname or nickname.</summary>
    private static bool Shares(string full, Player p) =>
        new[] { p.FirstName, p.SecondName, p.CommonName }.Any(n => !string.IsNullOrEmpty(n) && full.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static bool BaseRateSuspicious(this Currency c) => !(c.FromBase(1) > 0.01 && c.FromBase(1) < 1000);

    private static bool IsName(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s.Length <= 100 && char.IsLetter(s.FirstOrDefault(ch => ch is not ('\'' or '’' or '"' or '-' or ' '))) && !s.Any(char.IsControl) && !s.Contains('�');
}
