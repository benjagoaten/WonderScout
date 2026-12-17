using FM27YouthRadar.Core.Localization;
namespace FM27YouthRadar.Core.Models;

/// <summary>
/// All player attributes in the order FM27 stores them (54 bytes from player.attributes).
/// Verified one by one against Anders Blynov's in-game profile (every visible attribute matched).
/// The goalkeeper attributes and the hidden ones sit between verified neighbours in FM's standard order;
/// they can't be seen in the game for an outfield player, so they are verified by position only.
/// </summary>
public enum Attr
{
    Crossing, Dribbling, Finishing, Heading, LongShots, Marking, OffTheBall, Passing, PenaltyTaking, Tackling,
    Vision, Handling, AerialReach, CommandOfArea, Communication, Kicking, Throwing, Anticipation, Decisions,
    OneOnOnes, Positioning, Reflexes, FirstTouch, Technique, LeftFoot, RightFoot, Flair, Corners, Teamwork,
    WorkRate, LongThrows, Eccentricity, RushingOut, TendencyToPunch, Acceleration, FreeKicks, Strength,
    Stamina, Pace, JumpingReach, Leadership, Dirtiness, Balance, Bravery, Consistency, Aggression, Agility,
    ImportantMatches, InjuryProneness, Versatility, NaturalFitness, Determination, Composure, Concentration
}

public enum AttrGroup { Technical, Mental, Physical, Goalkeeping, Hidden, Foot }

public sealed record AttrInfo(Attr Attr, string Danish, AttrGroup Group)
{
    /// <summary>The name in the chosen language (Danish is the key).</summary>
    public string Name => L.T(Danish);
}

public static class AttributeCatalog
{
    public const int Count = 54;

    /// <summary>Danish names as FM27 shows them, and which column they belong to.</summary>
    public static readonly IReadOnlyList<AttrInfo> All = new AttrInfo[]
    {
        new(Attr.Crossing, "Indlæg", AttrGroup.Technical),
        new(Attr.Dribbling, "Dribling", AttrGroup.Technical),
        new(Attr.Finishing, "Afslutning", AttrGroup.Technical),
        new(Attr.Heading, "Hovedstød", AttrGroup.Technical),
        new(Attr.LongShots, "Langskud", AttrGroup.Technical),
        new(Attr.Marking, "Markering", AttrGroup.Technical),
        new(Attr.OffTheBall, "Bevægelse uden bold", AttrGroup.Mental),
        new(Attr.Passing, "Aflevering", AttrGroup.Technical),
        new(Attr.PenaltyTaking, "Sparke straffespark", AttrGroup.Technical),
        new(Attr.Tackling, "Tackling", AttrGroup.Technical),
        new(Attr.Vision, "Overblik", AttrGroup.Mental),
        new(Attr.Handling, "Håndtering", AttrGroup.Goalkeeping),
        new(Attr.AerialReach, "Rækkevidde i luften", AttrGroup.Goalkeeping),
        new(Attr.CommandOfArea, "Kommando i feltet", AttrGroup.Goalkeeping),
        new(Attr.Communication, "Kommunikation", AttrGroup.Goalkeeping),
        new(Attr.Kicking, "Udspark", AttrGroup.Goalkeeping),
        new(Attr.Throwing, "Udkast", AttrGroup.Goalkeeping),
        new(Attr.Anticipation, "Forudseenhed", AttrGroup.Mental),
        new(Attr.Decisions, "Beslutninger", AttrGroup.Mental),
        new(Attr.OneOnOnes, "En mod en", AttrGroup.Goalkeeping),
        new(Attr.Positioning, "Positionering", AttrGroup.Mental),
        new(Attr.Reflexes, "Reflekser", AttrGroup.Goalkeeping),
        new(Attr.FirstTouch, "Førsteberøring", AttrGroup.Technical),
        new(Attr.Technique, "Teknik", AttrGroup.Technical),
        new(Attr.LeftFoot, "Venstre fod", AttrGroup.Foot),
        new(Attr.RightFoot, "Højre fod", AttrGroup.Foot),
        new(Attr.Flair, "Flair", AttrGroup.Mental),
        new(Attr.Corners, "Hjørnespark", AttrGroup.Technical),
        new(Attr.Teamwork, "Teamwork", AttrGroup.Mental),
        new(Attr.WorkRate, "Arbejdsrate", AttrGroup.Mental),
        new(Attr.LongThrows, "Lange kast", AttrGroup.Technical),
        new(Attr.Eccentricity, "Excentricitet", AttrGroup.Goalkeeping),
        new(Attr.RushingOut, "Udløb", AttrGroup.Goalkeeping),
        new(Attr.TendencyToPunch, "Tendens til at bokse", AttrGroup.Goalkeeping),
        new(Attr.Acceleration, "Acceleration", AttrGroup.Physical),
        new(Attr.FreeKicks, "Sparke frispark", AttrGroup.Technical),
        new(Attr.Strength, "Styrke", AttrGroup.Physical),
        new(Attr.Stamina, "Udholdenhed", AttrGroup.Physical),
        new(Attr.Pace, "Hurtighed", AttrGroup.Physical),
        new(Attr.JumpingReach, "Springrækkevidde", AttrGroup.Physical),
        new(Attr.Leadership, "Lederskab", AttrGroup.Mental),
        new(Attr.Dirtiness, "Snavsethed", AttrGroup.Hidden),
        new(Attr.Balance, "Balance", AttrGroup.Physical),
        new(Attr.Bravery, "Mod", AttrGroup.Mental),
        new(Attr.Consistency, "Stabilitet", AttrGroup.Hidden),
        new(Attr.Aggression, "Aggressivitet", AttrGroup.Mental),
        new(Attr.Agility, "Adræthed", AttrGroup.Physical),
        new(Attr.ImportantMatches, "Store kampe", AttrGroup.Hidden),
        new(Attr.InjuryProneness, "Skadesudsathed", AttrGroup.Hidden),
        new(Attr.Versatility, "Alsidighed", AttrGroup.Hidden),
        new(Attr.NaturalFitness, "Naturlig fitness", AttrGroup.Physical),
        new(Attr.Determination, "Beslutsomhed", AttrGroup.Mental),
        new(Attr.Composure, "Selvbeherskelse", AttrGroup.Mental),
        new(Attr.Concentration, "Koncentration", AttrGroup.Mental),
    };
}

/// <summary>
/// A player's 54 attributes as stored (1..100). FM shows them as round(value / 5) on the 1..20 scale:
/// e.g. 72 -> 14, 23 -> 5 (verified on every visible attribute of Anders Blynov).
/// </summary>
public sealed class PlayerAttributes(byte[] raw)
{
    public byte[] Raw { get; } = raw;
    public int RawValue(Attr a) => Raw[(int)a];
    public int this[Attr a] => ToTwenty(Raw[(int)a]);

    public static int ToTwenty(int raw) => Math.Clamp((int)Math.Round(raw / 5.0, MidpointRounding.AwayFromZero), 1, 20);

    /// <summary>FM's words for footedness (1..20 scale). Checked: 20 = "Meget stærk", 9 = "Rimelig".</summary>
    public static string FootLabel(int twenty) => L.T(twenty switch
    {
        >= 18 => "Meget stærk",
        >= 15 => "Stærk",
        >= 12 => "Forholdsvis stærk",
        >= 9 => "Rimelig",
        >= 5 => "Svag",
        _ => "Meget svag"
    });
}

/// <summary>
/// Positions in FM27's stored order (15 ratings of 1..20 from player.positions). The wing-backs come last.
/// Checked 2026-12-17 against FM's own profile: Malte Stahlfest "M (RC), AM (R)", Haaland ST, Rice DM/MC,
/// Bellingham AM(C)/MC/DM, Saka AM(R)/AM(L), Vinícius AM(L)/M(L), Cubarsí D(C).
/// </summary>
public enum Pos { GK, SW, DL, DC, DR, DM, ML, MC, MR, AML, AMC, AMR, ST, WBL, WBR }

public static class Positions
{
    public const int Count = 15;

    /// <summary>Short Danish codes like the game ("F(C)" = central defender).</summary>
    public static readonly string[] Danish =
    {
        "MV", "LIB", "F(V)", "F(C)", "F(H)", "DM", "M(V)", "M(C)", "M(H)", "OM(V)", "OM(C)", "OM(H)", "A(C)", "WB(V)", "WB(H)"
    };

    /// <summary>The position code in the chosen language ("F(C)" in Danish, "D(C)" in English).</summary>
    public static string Name(int index) => L.T(Danish[index]);
    public static string Name(Pos p) => Name((int)p);

    /// <summary>Natural = 20, accomplished from 15, competent from 10 (FM's colours: green, light green, yellow).</summary>
    public const int Natural = 20, Accomplished = 15, Competent = 10;
}

/// <summary>A player's contract. Wage is per week in the game's base currency.</summary>
public sealed record Contract(int WeeklyWageBase, DateOnly? Expires);
