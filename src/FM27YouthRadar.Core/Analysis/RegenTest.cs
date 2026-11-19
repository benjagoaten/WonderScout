using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>
/// Tests the "regen theory": when a legend retires, does FM create a new youngster with (nearly) the same
/// attributes? Works in three steps:
///  1. A snapshot of the best older players (their attribute profile) is kept.
///  2. Each scan finds which of them have retired since (no longer in the game, or clubless and without a contract).
///  3. For every retired legend the most similar new regen is looked up. Similarity = the correlation of the two
///     attribute profiles (the "shape": strong at this, weak at that), so a 16-year-old with lower numbers but the
///     same profile still scores high. 1.0 = identical shape, 0 = unrelated.
/// As a control the same lookup is done for legends who have NOT retired. If the theory holds, retired legends get
/// clearly better matches than the control group; if FM generates youngsters independently, both look the same.
/// </summary>
public static class RegenTest
{
    public const int MinAge = 30, MinCa = 140, MaxLegends = 400;

    /// <summary>One legend as remembered in the snapshot.</summary>
    public sealed record Legend(int Uid, string Name, string NationCode, string Club, int Age, short Ca, short Pa,
                                Pos BestPosition, byte[] Attributes);

    public sealed record Snapshot(DateTime TakenAt, string GameDate, int MaxUid, List<Legend> Legends);

    public sealed record Match(Legend Legend, Player Regen, double Similarity, bool SamePosition, bool SameNation);

    public sealed record Result(
        int Retired, int NewRegens,
        IReadOnlyList<Match> RetiredMatches,     // best match per retired legend, best first
        double RetiredAverage, double ControlAverage, int ControlCount);

    /// <summary>Picks the legends: 30+ years old with CA 140+, best CA first (at most 400).</summary>
    public static Snapshot TakeSnapshot(IEnumerable<Player> players, string gameDate)
    {
        var all = players.ToList();
        var legends = all
            .Where(p => p.Age >= MinAge && p.CurrentAbility >= MinCa && p.Attributes != null)
            .OrderByDescending(p => p.CurrentAbility).Take(MaxLegends)
            .Select(p => new Legend(p.Uid, p.DisplayName, p.Nation?.Code ?? "?", p.Club?.Name ?? "", p.Age ?? 0,
                                    p.CurrentAbility, p.PotentialAbility, TalentScorer.BestPosition(p),
                                    (byte[])p.Attributes!.Raw.Clone()))
            .ToList();
        int maxUid = all.Count == 0 ? 0 : all.Max(p => p.Uid);
        return new Snapshot(DateTime.Now, gameDate, maxUid, legends);
    }

    /// <summary>Retired = gone from the game, or still listed but clubless, contractless and 33+.</summary>
    public static bool IsRetired(Legend l, IReadOnlyDictionary<int, Player> byUid) =>
        !byUid.TryGetValue(l.Uid, out var p) || (p.Club == null && p.Contract == null && (p.Age ?? 0) >= 33);

    public static Result Run(Snapshot snap, IReadOnlyList<Player> players)
    {
        var byUid = new Dictionary<int, Player>();
        foreach (var p in players) byUid.TryAdd(p.Uid, p);

        // Regens that appeared after the snapshot (new UIDs) and are still youngsters
        var newRegens = players.Where(p => p.IsGenerated && p.Uid > snap.MaxUid && p.Age <= 19 && p.Attributes != null).ToList();

        var retired = snap.Legends.Where(l => IsRetired(l, byUid)).ToList();
        var active = snap.Legends.Where(l => !IsRetired(l, byUid)).ToList();

        var matches = retired.Select(l => BestMatch(l, newRegens)).OfType<Match>()
                             .OrderByDescending(m => m.Similarity).ToList();

        // Control: same number of still-active legends (spread evenly over the list, so not just the very best)
        var control = active.Count <= retired.Count || retired.Count == 0
            ? active
            : Enumerable.Range(0, retired.Count).Select(i => active[i * active.Count / retired.Count]).ToList();
        var controlMatches = control.Select(l => BestMatch(l, newRegens)).OfType<Match>().ToList();

        return new Result(retired.Count, newRegens.Count, matches,
            matches.Count == 0 ? 0 : matches.Average(m => m.Similarity),
            controlMatches.Count == 0 ? 0 : controlMatches.Average(m => m.Similarity),
            controlMatches.Count);
    }

    private static Match? BestMatch(Legend l, List<Player> regens)
    {
        var mask = MaskFor(l.BestPosition);
        Match? best = null;
        foreach (var r in regens)
        {
            double s = Correlation(l.Attributes, r.Attributes!.Raw, mask);
            if (best == null || s > best.Similarity)
                best = new Match(l, r, s, PositionGroups.Of(TalentScorer.BestPosition(r)) == PositionGroups.Of(l.BestPosition),
                                 r.Nation?.Code == l.NationCode);
        }
        return best;
    }

    /// <summary>The attributes that make up a player's profile: outfield = technical, mental, physical; keepers swap
    /// technical for goalkeeping. Hidden attributes and footedness are left out.</summary>
    private static int[] MaskFor(Pos pos)
    {
        var groups = pos == Pos.GK
            ? new[] { AttrGroup.Goalkeeping, AttrGroup.Mental, AttrGroup.Physical }
            : new[] { AttrGroup.Technical, AttrGroup.Mental, AttrGroup.Physical };
        return AttributeCatalog.All.Where(a => groups.Contains(a.Group)).Select(a => (int)a.Attr).ToArray();
    }

    /// <summary>Pearson correlation of two attribute profiles over the chosen attributes (-1..1).</summary>
    public static double Correlation(byte[] a, byte[] b, int[] idx)
    {
        double ma = idx.Average(i => (double)a[i]), mb = idx.Average(i => (double)b[i]);
        double num = 0, da = 0, db = 0;
        foreach (int i in idx)
        {
            double x = a[i] - ma, y = b[i] - mb;
            num += x * y; da += x * x; db += y * y;
        }
        return da == 0 || db == 0 ? 0 : num / Math.Sqrt(da * db);
    }
}
