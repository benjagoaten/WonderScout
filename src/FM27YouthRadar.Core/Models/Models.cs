using FM27YouthRadar.Core.Localization;
namespace FM27YouthRadar.Core.Models;

/// <summary>
/// A currency (db::CURRENCY_RECORD). FM stores all money in one base currency; RateFromBase converts
/// it to this currency (Danish Krone: 8.70, verified: Filip Bundgaard 2,986,251 x 8.70 = "26 mio. kr." in game).
/// </summary>
public sealed record Currency(string Name, string? Symbol, float RateFromBase)
{
    public double FromBase(long amount) => amount * (double)RateFromBase;
}

/// <summary>A nation (db::NATION). More fields (Youth Rating etc.) arrive in Milestone 3.</summary>
/// Uid is FM's nation ID, the one graphics packs use ("graphics/pictures/nation/764/logo" = Danmark's flag).
public sealed record Nation(nint Address, int Uid, string Name, string? ShortName, string? Code, Currency? Currency)
{
    /// <summary>The name in the app's language (Name is in the language the game runs in).</summary>
    public string DisplayName => Localization.NationNames.Get(Uid, Name);
}

/// <summary>
/// A club (db::CLUB). Uid is the ID logo packs use ("graphics/pictures/club/496/logo" = Brøndby).
/// (A reputation-like field at +0x168 looked right for some clubs but was 0 for e.g. Ajax and FC Utrecht,
/// so it is not used; club size comes from ClubStrength instead.)
/// </summary>
public sealed record Club(nint Address, int Uid, string Name, string? ShortName, Nation? Nation);

/// <summary>
/// One of a club's teams (db::TEAM): first team, B/II team, U21, U19... Name is FM's own name for it, only set for
/// some teams ("Brøndby IF II", "FC Bayern U19"); AgeLimit is null for teams without one (first and B teams).
/// </summary>
public sealed record Team(nint Address, Club Club, string? Name, string? ShortName, int? AgeLimit);

/// <summary>
/// One player (db::ACTUAL_PLAYER). Milestone 2 fields only; the full model comes in Milestone 3.
/// "init" properties are set once when the object is created and then never change.
/// </summary>
public sealed class Player
{
    public nint Address { get; init; }
    public int Uid { get; init; }                 // FM unique ID (stable across saves; newgens start at 2000000000)
    public int InternalId { get; init; }          // per-save database row id
    public string FirstName { get; init; } = "";
    public string SecondName { get; init; } = "";
    public string? CommonName { get; init; }      // e.g. "Valber Júnior"
    public string? FullName { get; init; }        // e.g. "Filip Bundgaard Kristensen"
    public FmDate RawDateOfBirth { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    public int? Age { get; init; }                // null until the in-game date is known
    public Nation? Nation { get; init; }
    public Club? Club { get; init; }
    /// <summary>The team inside the club he plays for (first team, B team, U19...). Null without a club.</summary>
    public Team? Team { get; init; }
    public short CurrentAbility { get; init; }    // 1..200
    public short PotentialAbility { get; init; }  // 1..200 in a running save (see PotentialAbility docs)

    /// <summary>
    /// Market value in the game's base currency (convert with Currency.FromBase). 0 = no value set.
    /// FM uses 300,000,000 as a marker for "not for sale" (shown as "Ikke til salg"): see IsNotForSale.
    /// </summary>
    public long ValueBase { get; init; }
    public bool IsNotForSale { get; init; }
    public bool HasValue => ValueBase > 0 && !IsNotForSale;

    /// <summary>All 54 attributes (incl. hidden ones and footedness).</summary>
    public PlayerAttributes? Attributes { get; init; }

    /// <summary>Position ratings 1..20 in Pos order (20 = natural).</summary>
    public byte[] PositionRatings { get; init; } = Array.Empty<byte>();

    /// <summary>
    /// The 8 hidden personality values (1..20) as stored. Which value is which trait
    /// (professionalism, ambition, ...) is not confirmed yet, so they are kept unnamed.
    /// </summary>
    public byte[] PersonalityRaw { get; init; } = Array.Empty<byte>();

    public int? HeightCm { get; init; }
    public Contract? Contract { get; init; }

    /// <summary>Positions rated "accomplished" or better, best first, e.g. "F(C)" or "OM(C), M(H)".</summary>
    public string PositionText
    {
        get
        {
            if (PositionRatings.Length != Positions.Count) return "";
            var good = Enumerable.Range(0, Positions.Count)
                .Where(i => PositionRatings[i] >= Positions.Accomplished)
                .OrderByDescending(i => PositionRatings[i])
                .Select(i => Positions.Name(i)).ToList();
            if (good.Count == 0) // nothing accomplished: show the best one
                good.Add(Positions.Name(Array.IndexOf(PositionRatings, PositionRatings.Max())));
            return string.Join(", ", good);
        }
    }

    /// <summary>The name FM shows: the common name if set, otherwise "First Second".</summary>
    public string DisplayName =>
        !string.IsNullOrWhiteSpace(CommonName) ? CommonName! : $"{FirstName} {SecondName}".Trim();

    /// <summary>
    /// True if the game created this player during the save (newgen or filler player), detected from
    /// the UID block (see PlayerReader.FindGeneratedUidThreshold). Note: real players added to the
    /// database by SI also have UIDs above 2,000,000,000, so "UID >= 2 billion" alone is NOT enough.
    /// Exact intake detection (new players since the last scan) comes in Milestone 4.
    /// </summary>
    public bool IsGenerated { get; set; }
}

/// <summary>
/// Notes on Potential Ability.
/// In the editor database PA may be negative, meaning a range (e.g. -75) that the game rolls into a
/// fixed number when the save is created or when a player is generated. In a running FM27 save all
/// 89,781 players scanned had a PA of 1..200, so the tool reads the resolved value. If a negative value
/// is ever read, it is kept as-is and flagged instead of being translated with an unverified table.
/// </summary>
public static class PotentialAbility
{
    public static bool IsRange(short raw) => raw < 0;
    public static string Describe(short raw) => raw >= 0 ? raw.ToString() : $"range code {raw} (unresolved)";
}
