using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Core.Reading;

/// <summary>Thrown when the memory layout doesn't match what offsets.json describes.</summary>
public class LayoutMismatchException(string message) : Exception(message);

/// <summary>There are no players in memory at all: normally just because no save game is loaded yet.</summary>
public sealed class NoPlayersException(string message) : LayoutMismatchException(message);

/// <summary>
/// All offsets from the matched profile, parsed once and checked up front, so a missing key gives
/// one clear error instead of a crash halfway through a scan.
/// (The "(string message)" after the class name is a C# 12 "primary constructor".)
/// </summary>
public sealed class GameLayout
{
    public string Module { get; }
    public string RttiPlayer { get; }
    public string RttiClub { get; }
    public string RttiNation { get; }

    public int PlayerSize { get; }
    public int PlayerId { get; }
    public int PlayerUid { get; }
    public int PlayerCa { get; }
    public int PlayerPa { get; }
    public int PlayerFullName { get; }
    public int PlayerFirstName { get; }
    public int PlayerSecondName { get; }
    public int PlayerCommonName { get; }
    public int PlayerNation { get; }
    public int PlayerDobDay { get; }
    public int PlayerDobYear { get; }
    public int PlayerPositions { get; }
    public int PlayerAttributes { get; }
    public int PlayerHeight { get; }
    public int PlayerPersonality { get; }
    public int PlayerContract { get; }
    public int ContractWage { get; }
    public int ContractExpiryDay { get; }
    public int PlayerFemaleByte { get; }
    public int PlayerFemaleMask { get; }
    public int PlayerTeam { get; }
    public int TeamClub { get; }
    /// <summary>Optional (Club page): the team's own name and age limit. Null = not in this profile, teams then aren't split.</summary>
    public int? TeamName { get; }
    public int? TeamShortName { get; }
    public int? TeamAgeLimit { get; }
    public int NameEntryString { get; }

    public int NationName { get; }
    public int NationShortName { get; }
    public int NationCode { get; }

    public string RttiCurrency { get; }
    public int PlayerValue { get; }
    public long ValueNotForSale { get; }
    public int NationCurrency { get; }
    public int CurrencyName { get; }
    public int CurrencySymbol { get; }
    public int CurrencyRate { get; }

    public int NationUid { get; }
    public int ClubUid { get; }
    public int ClubName { get; }
    public int ClubShortName { get; }
    public int ClubNation { get; }

    /// <summary>
    /// Where the current in-game date lives: inside the single object of RTTI class GameDateClass,
    /// at GameDateOffset. Null if not calibrated yet.
    /// </summary>
    public string? GameDateClass { get; }
    public int? GameDateOffset { get; }
    /// <summary>0 if day-of-year 0 = 1 January, 1 if day 1 = 1 January. Null = not verified yet.</summary>
    public int? DayBase { get; }

    public GameLayout(GameProfile p)
    {
        var missing = new List<string>();
        int O(string key)
        {
            if (p.TryGetOffset(key, out int v)) return v;
            missing.Add(key);
            return 0;
        }
        string S(string key)
        {
            if (p.Signatures.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s)) return s;
            missing.Add(key);
            return "";
        }

        Module = p.Module;
        RttiPlayer = S("rtti.player");
        RttiClub = S("rtti.club");
        RttiNation = S("rtti.nation");

        PlayerSize = O("player.size");
        PlayerId = O("player.id");
        PlayerUid = O("player.uid");
        PlayerCa = O("player.ca");
        PlayerPa = O("player.pa");
        PlayerFullName = O("player.fullName");
        PlayerFirstName = O("player.firstName");
        PlayerSecondName = O("player.secondName");
        PlayerCommonName = O("player.commonName");
        PlayerNation = O("player.nation");
        PlayerDobDay = O("player.dobDay");
        PlayerDobYear = O("player.dobYear");
        PlayerPositions = O("player.positions");
        PlayerAttributes = O("player.attributes");
        PlayerHeight = O("player.height");
        PlayerPersonality = O("player.personality");
        PlayerContract = O("player.contract");
        ContractWage = O("contract.weeklyWage");
        ContractExpiryDay = O("contract.expiryDay");
        PlayerFemaleByte = O("player.femaleByte");
        PlayerFemaleMask = O("player.femaleMask");
        PlayerTeam = O("player.team");
        TeamClub = O("team.club");
        TeamName = p.TryGetOffset("team.name", out int tn) ? tn : null;
        TeamShortName = p.TryGetOffset("team.shortName", out int ts) ? ts : null;
        TeamAgeLimit = p.TryGetOffset("team.ageLimit", out int ta) ? ta : null;
        NameEntryString = O("nameEntry.string");

        NationName = O("nation.name");
        NationShortName = O("nation.shortName");
        NationCode = O("nation.code");

        RttiCurrency = S("rtti.currency");
        PlayerValue = O("player.value");
        ValueNotForSale = O("value.notForSale");
        NationCurrency = O("nation.currency");
        CurrencyName = O("currency.name");
        CurrencySymbol = O("currency.symbol");
        CurrencyRate = O("currency.rate");

        NationUid = O("nation.uid");
        ClubUid = O("club.uid");
        ClubName = O("club.name");
        ClubShortName = O("club.shortName");
        ClubNation = O("club.nation");

        GameDateClass = p.Signatures.TryGetValue("rtti.gameDate", out var gdc) && !string.IsNullOrWhiteSpace(gdc) ? gdc : null;
        GameDateOffset = p.TryGetOffset("game.dateOffset", out int gd) ? gd : null;
        DayBase = p.TryGetOffset("date.dayBase", out int db) ? db : null;

        if (missing.Count > 0)
            throw new LayoutMismatchException(
                $"Profile '{p.Name}' in offsets.json is missing: {string.Join(", ", missing)}");
    }
}
