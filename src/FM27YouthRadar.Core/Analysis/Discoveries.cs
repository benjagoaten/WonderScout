using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>
/// What counts as a wonderkid or a hidden gem. Used for the filters and for notifications.
///   Wonderkid:   at most 19 years old and talent score 75+ ("Verdensklasse")
///   Hidden gem:  at most 21 years old, score 67+ ("Stjerne-emne" or better), and at a small club
///                (club strength under 115, see ClubStrength) or without a club
/// </summary>
public static class Discoveries
{
    public const int WonderkidMaxAge = 19;
    public const double WonderkidMinScore = 75;
    public const int GemMaxAge = 21;
    public const double GemMinScore = 67;
    public const double SmallClubStrength = 115;

    public static bool IsWonderkid(Player p, double score) =>
        p.Age is int a && a <= WonderkidMaxAge && score >= WonderkidMinScore;

    public static bool IsHiddenGem(Player p, double score, double? clubStrength) =>
        p.Age is int a && a <= GemMaxAge && score >= GemMinScore &&
        (p.Club == null || (clubStrength is double s && s < SmallClubStrength));
}

/// <summary>
/// How strong a club is, measured from the scan itself: the average CA of its 15 best players
/// (fewer if the club has fewer). Examples from a real save: Real Madrid ~171, Brøndby ~121,
/// Randers ~114, Vendsyssel ~88. Clubs with under 5 players get no value.
/// </summary>
public static class ClubStrength
{
    public static Dictionary<nint, double> Compute(IEnumerable<Player> players) =>
        players.Where(p => p.Club != null)
            .GroupBy(p => p.Club!.Address)
            .Where(g => g.Count() >= 5)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.CurrentAbility).Take(15).Average(p => (double)p.CurrentAbility));

    public static string Label(double strength) => L.T(strength switch
    {
        >= 150 => "Topklub",
        >= 130 => "Stærk klub",
        >= 115 => "Middel",
        _ => "Lille klub"
    });
}

/// <summary>Position groups for the position filter.</summary>
public enum PosGroup { All, Goalkeeper, CentreBack, FullBack, DefMid, CentralMid, Wide, AttMid, Striker }

public static class PositionGroups
{
    public static string Label(PosGroup g) => L.T(g switch
    {
        PosGroup.All => "Alle positioner",
        PosGroup.Goalkeeper => "Målmand (MV)",
        PosGroup.CentreBack => "Centerforsvar (F(C))",
        PosGroup.FullBack => "Back / wingback",
        PosGroup.DefMid => "Defensiv midtbane (DM)",
        PosGroup.CentralMid => "Central midtbane (M(C))",
        PosGroup.Wide => "Kant (M/OM V+H)",
        PosGroup.AttMid => "Offensiv midtbane (OM(C))",
        PosGroup.Striker => "Angriber (A(C))",
        _ => g.ToString()
    });

    public static PosGroup Of(Pos p) => p switch
    {
        Pos.GK => PosGroup.Goalkeeper,
        Pos.DC or Pos.SW => PosGroup.CentreBack,
        Pos.DL or Pos.DR or Pos.WBL or Pos.WBR => PosGroup.FullBack,
        Pos.DM => PosGroup.DefMid,
        Pos.MC => PosGroup.CentralMid,
        Pos.ML or Pos.MR or Pos.AML or Pos.AMR => PosGroup.Wide,
        Pos.AMC => PosGroup.AttMid,
        _ => PosGroup.Striker
    };

    /// <summary>True if the player is at least "accomplished" (15+) somewhere in the group.</summary>
    public static bool Plays(Player p, PosGroup g)
    {
        if (g == PosGroup.All) return true;
        if (p.PositionRatings.Length != Positions.Count) return false;
        for (int i = 0; i < Positions.Count; i++)
            if (p.PositionRatings[i] >= Positions.Accomplished && Of((Pos)i) == g) return true;
        return false;
    }
}
