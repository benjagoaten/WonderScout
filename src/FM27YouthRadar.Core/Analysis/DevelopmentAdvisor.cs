using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>One thing to train: the attribute, how important it is (1 = most) and why.</summary>
public sealed record TrainingTip(string Focus, int Value, string Reason, int Priority);

/// <summary>A player trait (FM's "spillervaner"): Danish text, FM's English name, why, and how well it fits (0..1).</summary>
public sealed record TraitTip(string Name, string FmName, string Reason, double Fit);

public sealed record DevelopmentPlan(
    IReadOnlyList<TrainingTip> Training,
    IReadOnlyList<TraitTip> Traits,
    IReadOnlyList<TraitTip> Avoid,
    string Note);

/// <summary>
/// "What would make him better": the weakest key attributes for his positions (what to train)
/// and which player traits suit his attributes (and which would hurt him).
/// The rules are the FM community's common advice, simplified; the game itself is not asked.
/// The app cannot read which traits he already has, so the card says to check that in FM.
/// </summary>
public static class DevelopmentAdvisor
{
    private enum Grp { GK, CB, FB, DM, CM, Wide, AMC, ST }

    private static Grp GroupOf(Pos p) => p switch
    {
        Pos.GK => Grp.GK,
        Pos.DC or Pos.SW => Grp.CB,
        Pos.DL or Pos.DR or Pos.WBL or Pos.WBR => Grp.FB,
        Pos.DM => Grp.DM,
        Pos.MC => Grp.CM,
        Pos.AMC => Grp.AMC,
        Pos.ST => Grp.ST,
        _ => Grp.Wide
    };

    private static bool IsLeft(Pos p) => p is Pos.DL or Pos.WBL or Pos.ML or Pos.AML;
    private static bool IsRight(Pos p) => p is Pos.DR or Pos.WBR or Pos.MR or Pos.AMR;

    // Attributes that individual training barely moves; never suggested as a focus.
    private static readonly HashSet<Attr> NotTrainable = new()
    {
        Attr.NaturalFitness, Attr.Determination, Attr.Leadership, Attr.Flair, Attr.WorkRate,
        Attr.Consistency, Attr.ImportantMatches, Attr.InjuryProneness, Attr.Versatility, Attr.Dirtiness,
        Attr.LeftFoot, Attr.RightFoot
    };

    private static string Danish(Attr a) => AttributeCatalog.All.First(x => x.Attr == a).Danish;

    public static DevelopmentPlan? For(Player p)
    {
        if (p.Attributes is not { } a) return null;
        var best = TalentScorer.BestPosition(p);
        // every position he is accomplished in (15+), so a winger who also plays wing-back gets both
        var positions = p.PositionRatings.Length == Positions.Count
            ? Enumerable.Range(0, Positions.Count).Where(i => p.PositionRatings[i] >= Positions.Accomplished).Select(i => (Pos)i).ToList()
            : new List<Pos>();
        if (!positions.Contains(best)) positions.Insert(0, best);
        var groups = positions.Select(GroupOf).ToHashSet();

        return new DevelopmentPlan(Training(p, a, best), GoodTraits(a, positions, groups), BadTraits(a, groups), Note(p));
    }

    // ------------------------------------------------------------------ training

    private static List<TrainingTip> Training(Player p, PlayerAttributes a, Pos best)
    {
        var keys = TalentScorer.KeyAttributesFor(best);
        double avg = keys.Average(k => a[k]);
        string pos = Positions.Name(best);

        // how far each trainable key attribute is below his own level; the first keys in the list matter most
        var gaps = keys.Select((k, i) => (Attr: k, Value: a[k], Gap: (avg - a[k]) * (1.0 - i * 0.04)))
                       .Where(x => !NotTrainable.Contains(x.Attr))
                       .OrderByDescending(x => x.Gap)
                       .Take(3)
                       .ToList();

        var tips = new List<TrainingTip>();
        int prio = 1;
        foreach (var g in gaps)
        {
            string reason = g.Value < avg - 0.5
                ? L.F("Nøgleattribut for {0}, men under hans niveau (snit {1:0.0})", pos, avg)
                : L.F("Nøgleattribut for {0}; næste skridt mod topniveau", pos);
            tips.Add(new TrainingTip(Danish(g.Attr), g.Value, reason, prio++));
        }

        // the weaker foot: FM has its own focus for it, and it pays off most while young
        int l = a[Attr.LeftFoot], r = a[Attr.RightFoot];
        int weak = Math.Min(l, r);
        if (weak < 14 && (p.Age ?? 30) <= 24 && best != Pos.GK)
        {
            string text = l < r
                ? "Venstre fod er kun \"{0}\"; to gode ben gør ham sværere at læse"
                : "Højre fod er kun \"{0}\"; to gode ben gør ham sværere at læse";
            tips.Add(new TrainingTip("Svageste fod", weak, L.F(text, PlayerAttributes.FootLabel(weak).ToLower(L.Culture)), prio));
        }
        return tips;
    }

    // ------------------------------------------------------------------ traits

    private sealed record Rule(string Name, string FmName, Grp[] For, Attr[] Attrs, Func<PlayerAttributes, bool> Ok, string Why);

    private static readonly Grp[] Attackers = { Grp.ST, Grp.AMC, Grp.Wide };
    private static readonly Grp[] Mids = { Grp.DM, Grp.CM, Grp.AMC };

    private static readonly Rule[] Good =
    {
        new("Placerer skuddet", "Places Shots", Attackers,
            new[] { Attr.Finishing, Attr.Composure, Attr.Technique },
            a => a[Attr.Finishing] >= 14 && a[Attr.Composure] >= 12, "god afslutning og ro foran mål"),
        new("Forsøger ofte gennembrudsbolde", "Tries Killer Balls Often", new[] { Grp.CM, Grp.AMC, Grp.Wide, Grp.DM },
            new[] { Attr.Passing, Attr.Vision, Attr.Decisions },
            a => a[Attr.Passing] >= 14 && a[Attr.Vision] >= 14, "ser og rammer den afgørende aflevering"),
        new("Skyder fra distancen", "Shoots From Distance", new[] { Grp.AMC, Grp.CM, Grp.Wide, Grp.ST },
            new[] { Attr.LongShots, Attr.Technique, Attr.Composure },
            a => a[Attr.LongShots] >= 15 && a[Attr.Technique] >= 13, "stærke langskud"),
        new("Forsøger at slå offsidefælden", "Tries To Beat Offside Trap", Attackers,
            new[] { Attr.OffTheBall, Attr.Pace, Attr.Anticipation, Attr.Acceleration },
            a => a[Attr.OffTheBall] >= 14 && a[Attr.Pace] >= 14 && a[Attr.Anticipation] >= 12, "hurtig og timer løbene godt"),
        new("Løber ofte med bolden", "Runs With Ball Often", new[] { Grp.Wide, Grp.AMC, Grp.FB, Grp.ST },
            new[] { Attr.Dribbling, Attr.Agility, Attr.Acceleration, Attr.Balance },
            a => a[Attr.Dribbling] >= 15 && a[Attr.Acceleration] >= 13, "dribler forbi folk og har fart"),
        new("Spiller væggespil", "Plays One-Twos", new[] { Grp.CM, Grp.AMC, Grp.Wide, Grp.ST },
            new[] { Attr.Passing, Attr.FirstTouch, Attr.Teamwork, Attr.OffTheBall },
            a => a[Attr.Passing] >= 13 && a[Attr.FirstTouch] >= 13 && a[Attr.Teamwork] >= 13, "god førsteberøring og samspil"),
        new("Går frem ved enhver lejlighed", "Gets Forward Whenever Possible", new[] { Grp.FB, Grp.CM, Grp.DM },
            new[] { Attr.Stamina, Attr.WorkRate, Attr.OffTheBall, Attr.Pace },
            a => a[Attr.Stamina] >= 14 && a[Attr.WorkRate] >= 14 && a[Attr.OffTheBall] >= 11, "kan løbe hele kampen og bidrager offensivt"),
        new("Søger ind i modstanderens felt", "Gets Into Opposition Area", new[] { Grp.CM, Grp.AMC, Grp.Wide },
            new[] { Attr.OffTheBall, Attr.Finishing, Attr.Anticipation },
            a => a[Attr.OffTheBall] >= 14 && a[Attr.Finishing] >= 13, "afslutter godt og finder rum i feltet"),
        new("Skruer bolden", "Curls Ball", new[] { Grp.Wide, Grp.AMC, Grp.FB },
            new[] { Attr.Technique, Attr.Crossing, Attr.LongShots },
            a => a[Attr.Technique] >= 15 && (a[Attr.Crossing] >= 14 || a[Attr.LongShots] >= 14), "teknik til skruede indlæg og skud"),
        new("Laver tricks", "Tries Tricks", new[] { Grp.Wide, Grp.AMC, Grp.ST },
            new[] { Attr.Flair, Attr.Technique, Attr.Dribbling },
            a => a[Attr.Flair] >= 15 && a[Attr.Technique] >= 15 && a[Attr.Dribbling] >= 14, "flair og teknik til at snyde forsvarere"),
        new("Sparker bolden forbi modstanderen", "Knocks Ball Past Opponent", new[] { Grp.Wide, Grp.FB, Grp.ST },
            new[] { Attr.Pace, Attr.Acceleration },
            a => a[Attr.Pace] >= 16 && a[Attr.Acceleration] >= 15, "så hurtig, at han bare løber fra dem"),
        new("Forsøger at runde keeperen", "Tries To Round Keeper", new[] { Grp.ST },
            new[] { Attr.Dribbling, Attr.Pace, Attr.Composure },
            a => a[Attr.Dribbling] >= 14 && a[Attr.Pace] >= 14 && a[Attr.Composure] >= 13, "dribling, fart og ro alene med keeperen"),
        new("Kommer dybt for at hente bolden", "Comes Deep To Get Ball", new[] { Grp.ST, Grp.AMC },
            new[] { Attr.Passing, Attr.Vision, Attr.FirstTouch },
            a => a[Attr.Passing] >= 13 && a[Attr.Vision] >= 13 && a[Attr.FirstTouch] >= 13, "kan spille de andre fri"),
        new("Bestemmer tempoet", "Dictates Tempo", new[] { Grp.DM, Grp.CM },
            new[] { Attr.Passing, Attr.Vision, Attr.Decisions, Attr.Composure },
            a => a[Attr.Passing] >= 15 && a[Attr.Vision] >= 14 && a[Attr.Decisions] >= 14, "styrer spillet fra midten"),
        new("Forsøger lange afleveringer", "Tries Long Range Passes", new[] { Grp.DM, Grp.CM, Grp.CB },
            new[] { Attr.Passing, Attr.Vision, Attr.Technique },
            a => a[Attr.Passing] >= 15 && a[Attr.Vision] >= 14 && a[Attr.Technique] >= 13, "præcise lange bolde"),
        new("Fører bolden ud fra forsvaret", "Brings Ball Out Of Defence", new[] { Grp.CB, Grp.DM },
            new[] { Attr.Dribbling, Attr.Passing, Attr.Composure },
            a => a[Attr.Dribbling] >= 12 && a[Attr.Passing] >= 13 && a[Attr.Composure] >= 13, "rolig og teknisk med bolden"),
        new("Dækker modstanderen tæt", "Marks Opponent Tightly", new[] { Grp.CB, Grp.FB, Grp.DM },
            new[] { Attr.Marking, Attr.Strength, Attr.Pace, Attr.Concentration },
            a => a[Attr.Marking] >= 15 && a[Attr.Strength] >= 13, "god markering og fysik"),
        new("Bliver på benene", "Stays On Feet", new[] { Grp.CB, Grp.FB, Grp.DM },
            new[] { Attr.Positioning, Attr.Anticipation, Attr.Concentration },
            a => a[Attr.Tackling] <= 14 || a[Attr.Dirtiness] >= 12, "færre frispark og straffespark imod"),
        new("Starter kontra med lange udkast", "Uses Long Throw To Start Counter-Attacks", new[] { Grp.GK },
            new[] { Attr.Throwing, Attr.Vision, Attr.Decisions },
            a => a[Attr.Throwing] >= 15, "langt og præcist udkast"),
    };

    private static List<TraitTip> GoodTraits(PlayerAttributes a, List<Pos> positions, HashSet<Grp> groups)
    {
        var list = new List<TraitTip>();
        foreach (var r in Good)
        {
            if (!r.For.Any(groups.Contains) || !r.Ok(a)) continue;
            double fit = r.Attrs.Average(x => a[x]) / 20.0;
            list.Add(new TraitTip(L.T(r.Name), r.FmName, Capital(L.T(r.Why)), fit));
        }

        // wingers: cut inside on the side of the weaker foot, run down the line on the side of the stronger
        int lf = a[Attr.LeftFoot], rf = a[Attr.RightFoot];
        foreach (var pos in positions.Where(x => GroupOf(x) == Grp.Wide).Take(2))
        {
            bool left = IsLeft(pos);
            bool inverted = left ? rf > lf + 2 : lf > rf + 2;
            string sideEn = left ? "Left" : "Right";
            string posName = Positions.Name(pos);
            if (inverted && (a[Attr.Dribbling] + a[Attr.Finishing] + a[Attr.LongShots]) / 3.0 >= 12)
                list.Add(new TraitTip(L.T(left ? "Skærer ind fra venstre fløj" : "Skærer ind fra højre fløj"), $"Cuts Inside From {sideEn} Wing",
                    L.F("Som {0} står han på sit stærke ben indad og kan afslutte", posName),
                    (a[Attr.Dribbling] + a[Attr.Finishing] + a[Attr.LongShots]) / 60.0));
            else if (!inverted && a[Attr.Crossing] >= 13 && a[Attr.Pace] >= 13)
                list.Add(new TraitTip(L.T(left ? "Løber ned ad venstre fløj" : "Løber ned ad højre fløj"), $"Runs Down {sideEn} Flank",
                    L.F("Som {0} har han fart og indlæg på sit stærke ben", posName),
                    (a[Attr.Crossing] + a[Attr.Pace] + a[Attr.Dribbling]) / 60.0));
        }

        return list.GroupBy(t => t.FmName).Select(g => g.First())
                   .OrderByDescending(t => t.Fit).Take(4).ToList();
    }

    private static List<TraitTip> BadTraits(PlayerAttributes a, HashSet<Grp> groups)
    {
        var list = new List<TraitTip>();
        bool attacking = groups.Overlaps(new[] { Grp.ST, Grp.AMC, Grp.Wide, Grp.CM });
        bool defending = groups.Overlaps(new[] { Grp.CB, Grp.FB, Grp.DM });
        if (attacking && a[Attr.LongShots] <= 11)
            list.Add(new(L.T("Skyder fra distancen"), "Shoots From Distance", L.F("Langskud kun {0}: spilder angreb", a[Attr.LongShots]), 0));
        if (a[Attr.Dribbling] <= 11 && !groups.Contains(Grp.GK))
            list.Add(new(L.T("Løber ofte med bolden"), "Runs With Ball Often", L.F("Dribling kun {0}: mister bolden", a[Attr.Dribbling]), 0));
        if (groups.Overlaps(Mids) && (a[Attr.Passing] <= 11 || a[Attr.Vision] <= 11))
            list.Add(new(L.T("Forsøger ofte gennembrudsbolde"), "Tries Killer Balls Often", L.T("Aflevering/overblik for lav: giver boldtab"), 0));
        if (defending && a[Attr.Tackling] <= 12)
            list.Add(new(L.T("Kaster sig ind i tacklinger"), "Dives Into Tackles", L.F("Tackling kun {0}: kort og straffespark", a[Attr.Tackling]), 0));
        if (a[Attr.Flair] <= 10 && attacking)
            list.Add(new(L.T("Laver tricks"), "Tries Tricks", L.F("Flair kun {0}: tricks mislykkes", a[Attr.Flair]), 0));
        return list.Take(3).ToList();
    }

    private static string Note(Player p) => L.T(p.Age switch
    {
        null => "",
        <= 21 => "Ung: lærer traits hurtigt og har mest at vinde på træning nu. Lær én trait ad gangen (Individuel træning → Spillervaner), og sæt ham sammen med en mentor med høj professionalisme.",
        <= 27 => "Kan stadig lære traits, men det tager længere tid. Én ad gangen.",
        _ => "Over 27: nye traits læres langsomt. Fokusér hellere på at holde attributterne og kampformen."
    });

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0], L.Culture) + s[1..];
}
