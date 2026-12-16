using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>How much each part counts in the talent score. Any numbers work; they are normalised.</summary>
public sealed record ScoreWeights(double Potential = 45, double AheadOfAge = 15, double Mentality = 15,
                                  double KeyAttributes = 15, double Physical = 10)
{
    public static ScoreWeights Default { get; } = new();
    public double Total => Potential + AheadOfAge + Mentality + KeyAttributes + Physical;
}

/// <summary>One part of a player's score, for the breakdown in the profile card.</summary>
public sealed record ScorePart(string Name, string Explanation, double Value, double Weight);

/// <summary>A player's talent score (0..100) and how it was put together.</summary>
public sealed record TalentResult(double Score, IReadOnlyList<ScorePart> Parts);

/// <summary>
/// WonderScout's own talent score. FM itself has no such number: it has hidden CA (ability now) and PA
/// (ceiling), and whether a player reaches his PA depends on personality, training, match time and injuries.
/// The score combines what we can read:
///   Potential      PA (the ceiling)
///   AheadOfAge     CA compared with other players of the same age in this save
///   Mentality      Determination (x2), Important Matches, Consistency, minus Injury Proneness
///   KeyAttributes  average of the ~10 attributes that matter most for his best position
///   Physical       Pace, Acceleration, Agility, Natural Fitness (hard to train later)
/// Professionalism and Ambition are not included because their place in memory isn't confirmed yet.
/// </summary>
public sealed class TalentScorer
{
    private readonly Dictionary<int, (double Median, double Spread)> _ageCurve;
    public ScoreWeights Weights { get; }

    /// <param name="allPlayers">All players in the save, used to learn what a normal CA is at each age.</param>
    public TalentScorer(IEnumerable<Player> allPlayers, ScoreWeights? weights = null)
    {
        Weights = weights ?? ScoreWeights.Default;
        _ageCurve = allPlayers
            .Where(p => p.Age is >= 14 and <= 23)
            .GroupBy(p => p.Age!.Value)
            .Where(g => g.Count() >= 20)
            .ToDictionary(g => g.Key, g =>
            {
                var cas = g.Select(p => (double)p.CurrentAbility).OrderBy(x => x).ToList();
                double median = cas[cas.Count / 2];
                // spread: half the distance between the 16th and 84th percentile (~1 standard deviation)
                double spread = (cas[(int)(cas.Count * 0.84)] - cas[(int)(cas.Count * 0.16)]) / 2;
                return (median, Math.Max(8, spread));
            });
    }

    public TalentResult Score(Player p)
    {
        var parts = new List<ScorePart>
        {
            new(L.T("Potentiale"), $"PA {p.PotentialAbility}", Potential(p), Weights.Potential),
            new(L.T("Foran sin alder"), AheadText(p), AheadOfAge(p), Weights.AheadOfAge),
            new(L.T("Mentalitet"), L.T("Beslutsomhed, Store kampe, Stabilitet, Skader"), Mentality(p), Weights.Mentality),
            new(L.T("Nøgleattributter"), L.F("Vigtigst for {0}", KeyPositionName(p)), KeyAttributes(p), Weights.KeyAttributes),
            new(L.T("Fysik"), L.T("Hurtighed, Acceleration, Adræthed, Naturlig fitness"), Physical(p), Weights.Physical),
        };
        double total = Weights.Total;
        double score = total <= 0 ? 0 : 100 * parts.Sum(x => x.Value * x.Weight) / total;
        return new TalentResult(Math.Round(score, 1), parts);
    }

    // ------------------------------------------------------------------ the parts (each 0..1)

    private static double Potential(Player p) => Math.Clamp((p.PotentialAbility - 40) / 160.0, 0, 1);

    private (double Median, double Spread)? Curve(Player p)
    {
        if (p.Age is not int age) return null;
        int a = Math.Clamp(age, 14, 23);
        while (!_ageCurve.ContainsKey(a) && a < 23) a++;
        return _ageCurve.TryGetValue(a, out var c) ? c : null;
    }

    /// <summary>How many "spreads" above the normal CA for his age, mapped from -2..+3 to 0..1.</summary>
    private double AheadOfAge(Player p)
    {
        if (Curve(p) is not { } c) return 0.4;
        double z = (p.CurrentAbility - c.Median) / c.Spread;
        return Math.Clamp((z + 2) / 5, 0, 1);
    }

    private string AheadText(Player p)
    {
        if (Curve(p) is not { } c) return $"CA {p.CurrentAbility}";
        return L.F("CA {0}, normalt {1:0} som {2}-årig", p.CurrentAbility, c.Median, Math.Min(p.Age ?? 23, 23));
    }

    private static double Mentality(Player p)
    {
        if (p.Attributes is not { } a) return 0.5;
        double v = 2 * a[Attr.Determination] + a[Attr.ImportantMatches] + a[Attr.Consistency] + (21 - a[Attr.InjuryProneness]);
        return Math.Clamp((v - 5) / 95.0, 0, 1); // 5 = all ones, 100 = all twenties
    }

    private static double Physical(Player p)
    {
        if (p.Attributes is not { } a) return 0.5;
        double v = a[Attr.Pace] + a[Attr.Acceleration] + a[Attr.Agility] + a[Attr.NaturalFitness];
        return Math.Clamp((v - 4) / 76.0, 0, 1);
    }

    private static double KeyAttributes(Player p)
    {
        if (p.Attributes is not { } a) return 0.5;
        var keys = KeyAttributesFor(BestPosition(p));
        double avg = keys.Average(k => a[k]);
        return Math.Clamp((avg - 1) / 19.0, 0, 1);
    }

    // ------------------------------------------------------------------ positions

    public static Pos BestPosition(Player p)
    {
        if (p.PositionRatings.Length != Positions.Count) return Pos.MC;
        int best = 0;
        for (int i = 1; i < Positions.Count; i++) if (p.PositionRatings[i] > p.PositionRatings[best]) best = i;
        return (Pos)best;
    }

    private static string KeyPositionName(Player p) => Positions.Name(BestPosition(p));

    /// <summary>The attributes that matter most per position (a common FM community view, simplified).</summary>
    public static IReadOnlyList<Attr> KeyAttributesFor(Pos pos) => pos switch
    {
        Pos.GK => new[] { Attr.Handling, Attr.Reflexes, Attr.OneOnOnes, Attr.AerialReach, Attr.CommandOfArea,
                          Attr.Communication, Attr.Kicking, Attr.Positioning, Attr.Concentration, Attr.Decisions },
        Pos.DC or Pos.SW => new[] { Attr.Marking, Attr.Tackling, Attr.Heading, Attr.Positioning, Attr.JumpingReach,
                          Attr.Strength, Attr.Anticipation, Attr.Concentration, Attr.Bravery, Attr.Decisions },
        Pos.DL or Pos.DR or Pos.WBL or Pos.WBR => new[] { Attr.Tackling, Attr.Marking, Attr.Crossing, Attr.Pace,
                          Attr.Stamina, Attr.Positioning, Attr.Acceleration, Attr.WorkRate, Attr.Teamwork, Attr.Dribbling },
        Pos.DM => new[] { Attr.Tackling, Attr.Positioning, Attr.Passing, Attr.Anticipation, Attr.Decisions,
                          Attr.Teamwork, Attr.WorkRate, Attr.Concentration, Attr.Stamina, Attr.FirstTouch },
        Pos.MC => new[] { Attr.Passing, Attr.Vision, Attr.FirstTouch, Attr.Technique, Attr.Decisions,
                          Attr.Teamwork, Attr.WorkRate, Attr.Stamina, Attr.OffTheBall, Attr.Composure },
        Pos.AMC => new[] { Attr.Passing, Attr.Vision, Attr.Technique, Attr.FirstTouch, Attr.Dribbling,
                          Attr.Flair, Attr.Decisions, Attr.Composure, Attr.OffTheBall, Attr.LongShots },
        Pos.ST => new[] { Attr.Finishing, Attr.Composure, Attr.OffTheBall, Attr.FirstTouch, Attr.Pace,
                          Attr.Acceleration, Attr.Anticipation, Attr.Dribbling, Attr.Heading, Attr.Technique },
        _ /* wide midfielders and wingers */ => new[] { Attr.Dribbling, Attr.Crossing, Attr.Pace, Attr.Acceleration,
                          Attr.Technique, Attr.FirstTouch, Attr.Flair, Attr.OffTheBall, Attr.Agility, Attr.Passing },
    };
}
