using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>An attribute inside a training focus, with his value and whether it is a key attribute for his position.</summary>
public sealed record FocusAttr(Attr Attr, int Value, bool IsKey, bool Needs);

/// <summary>
/// One FM individual training focus to pick ("Endurance" = Stamina + Work Rate), its attributes, why, and the
/// order (1 = most useful). Danish/English are FM's own names for the focus.
/// </summary>
public sealed record TrainingTip(string Danish, string English, IReadOnlyList<FocusAttr> Attrs, string Reason, int Priority)
{
    /// <summary>FM's name in the app's language: Danish, or FM's English name for every other language.</summary>
    public string Focus => L.IsDanish ? Danish : English;
}

/// <summary>A player trait (FM's "spillervaner"): Danish text, FM's English name, why, and how well it fits (0..1).</summary>
public sealed record TraitTip(string Name, string FmName, string Reason, double Fit);

public sealed record DevelopmentPlan(
    IReadOnlyList<TrainingTip> Training,
    IReadOnlyList<TraitTip> Traits,
    IReadOnlyList<TraitTip> Avoid,
    string Note)
{
    /// <summary>The key attributes the suggested focuses should lift (marked ▲ in the attribute list).</summary>
    public IReadOnlySet<Attr> TrainAttrs { get; } = Training.SelectMany(t => t.Attrs).Where(x => x.Needs).Select(x => x.Attr).ToHashSet();
}

/// <summary>
/// "What would make him better": the FM training focuses that lift his weakest key attributes (what to train)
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

    /// <summary>
    /// FM27's individual training focuses and the attributes each one trains, as the game shows them when you hover
    /// a focus (read off FM27 by the user, December 2026). Danish names as in the Danish game where known.
    /// </summary>
    private sealed record Focus(string Danish, string English, Attr[] Attrs);

    private static readonly Focus[] Focuses =
    {
        new("Hurtighed", "Quickness", new[] { Attr.Pace, Attr.Acceleration }),
        new("Adræthed og balance", "Agility and Balance", new[] { Attr.Agility, Attr.Balance }),
        new("Modstandsdygtighed", "Resistance", new[] { Attr.Strength, Attr.JumpingReach }),
        new("Udholdenhed", "Endurance", new[] { Attr.Stamina, Attr.WorkRate }),
        new("Chanceomsætning", "Chance Conversion", new[] { Attr.Finishing, Attr.Heading, Attr.LongShots, Attr.Technique, Attr.Anticipation, Attr.Composure, Attr.OffTheBall }),
        new("Chanceskabelse", "Chance Creation", new[] { Attr.Crossing, Attr.Passing, Attr.Technique, Attr.Decisions, Attr.Flair, Attr.Vision }),
        new("Boldfastholdelse", "Ball Retention", new[] { Attr.FirstTouch, Attr.Concentration, Attr.Composure, Attr.Decisions, Attr.Teamwork }),
        new("Boldfremdrift", "Ball Progression", new[] { Attr.Dribbling, Attr.Passing, Attr.Anticipation, Attr.Decisions, Attr.Teamwork, Attr.Vision }),
        new("Presspil", "Pressing", new[] { Attr.Tackling, Attr.Aggression, Attr.Anticipation, Attr.Decisions, Attr.WorkRate }),
        new("Inddæmning", "Containment", new[] { Attr.Marking, Attr.Anticipation, Attr.Concentration, Attr.Positioning, Attr.Teamwork }),
        new("Defensiv positionering", "Defensive Positioning", new[] { Attr.Concentration, Attr.Positioning, Attr.Decisions }),
        new("Offensive bevægelsesmønstre", "Attacking Movement", new[] { Attr.OffTheBall, Attr.Anticipation, Attr.Decisions }),
        new("Sidste tredjedel", "Final Third", new[] { Attr.Composure, Attr.Decisions, Attr.Vision }),
        new("Skud", "Shooting", new[] { Attr.Finishing, Attr.LongShots, Attr.Technique }),
        new("Aflevering", "Passing", new[] { Attr.Passing, Attr.Technique }),
        new("Indlæg", "Crossing", new[] { Attr.Crossing, Attr.Technique }),
        new("Boldkontrol", "Ball Control", new[] { Attr.FirstTouch, Attr.Dribbling, Attr.Technique }),
        new("Tacklinger", "Tackling", new[] { Attr.Tackling, Attr.Aggression }),
        new("Opdækning", "Marking", new[] { Attr.Marking, Attr.Concentration }),
        new("Luftspil", "Aerial", new[] { Attr.Heading, Attr.Bravery }),
        new("Frispark", "Free Kick Taking", new[] { Attr.FreeKicks, Attr.Technique }),
        new("Hjørnespark", "Corner Taking", new[] { Attr.Corners, Attr.Technique }),
        // Danish names below not seen in the Danish game yet
        new("Straffespark", "Penalty Taking", new[] { Attr.PenaltyTaking, Attr.Technique }),
        new("Lange indkast", "Long Throws", new[] { Attr.LongThrows }),
        new("MV skudstop", "GK Shot Stopping", new[] { Attr.Reflexes, Attr.Anticipation, Attr.Positioning, Attr.Agility }),
        new("MV boldbehandling", "GK Handling", new[] { Attr.AerialReach, Attr.Handling, Attr.Concentration, Attr.Balance }),
        new("MV feje", "GK Sweeping", new[] { Attr.OneOnOnes, Attr.Communication, Attr.CommandOfArea, Attr.RushingOut }),
        new("MV udspil", "GK Distribution", new[] { Attr.Kicking, Attr.Throwing, Attr.FirstTouch, Attr.Passing, Attr.Composure, Attr.Vision }),
    };

    private static bool PhysicalFocus(Focus f) => f.English is "Quickness" or "Agility and Balance" or "Resistance" or "Endurance";

    /// <summary>
    /// The three focuses that help him most. Each attribute in a focus counts by how far it is below his level
    /// (key attributes for his position fully, the others a little), and a focus that spreads over many
    /// attributes counts a bit less, because FM shares the training out over all of them.
    /// </summary>
    private static List<TrainingTip> Training(Player p, PlayerAttributes a, Pos best)
    {
        var keys = TalentScorer.KeyAttributesFor(best).ToList();
        double avg = keys.Average(k => a[k]);
        double target = Math.Min(20, avg + 2);
        string pos = Positions.Name(best);

        bool keeper = best == Pos.GK;
        // goalkeepers get the GK focuses and the physical ones; outfield players never get a GK focus
        var options = Focuses.Where(f => f.English.StartsWith("GK ") ? keeper : !keeper || PhysicalFocus(f)).ToList();

        // picked one by one: once a focus covers an attribute, that attribute counts much less for the next pick,
        // so the three tips don't all chase the same weak spot
        var covered = new HashSet<Attr>();
        double Need(Attr x) => Math.Max(0, target - a[x]) * (covered.Contains(x) ? 0.35 : 1.0);
        var scored = new List<(Focus Focus, List<FocusAttr> Attrs, double Score, int KeyNeeds)>();
        for (int pick = 0; pick < 3; pick++)
        {
            var next = options.Except(scored.Select(x => x.Focus))
                .Select(f =>
                {
                    var attrs = f.Attrs.Select(x => new FocusAttr(x, a[x], keys.Contains(x), keys.Contains(x) && a[x] < target)).ToList();
                    // key attributes count fully; the rest only a little (and only a few points below his level),
                    // so a centre-back isn't sent to finishing just because his finishing is poor
                    double gain = f.Attrs.Sum(x => keys.Contains(x) ? Need(x) * (1.0 - keys.IndexOf(x) * 0.03) : Math.Min(Need(x), 3) * 0.1);
                    return (Focus: f, Attrs: attrs, Score: gain / Math.Pow(f.Attrs.Length, 0.6), KeyNeeds: attrs.Count(x => x.Needs));
                })
                .Where(x => x.KeyNeeds > 0 && x.Score > 0.15)
                .OrderByDescending(x => x.Score)
                .FirstOrDefault();
            if (next.Focus == null) break;
            scored.Add(next);
            foreach (var x in next.Focus.Attrs) covered.Add(x);
        }

        var tips = new List<TrainingTip>();
        int prio = 1;
        foreach (var s in scored)
        {
            string reason = s.KeyNeeds == 1
                ? L.F("Træner en nøgleattribut for {0}, hvor han er under sit niveau (snit {1:0.0})", pos, avg)
                : L.F("Træner {0} nøgleattributter for {1}, hvor han er under sit niveau (snit {2:0.0})", s.KeyNeeds, pos, avg);
            tips.Add(new TrainingTip(s.Focus.Danish, s.Focus.English, s.Attrs, reason, prio++));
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
