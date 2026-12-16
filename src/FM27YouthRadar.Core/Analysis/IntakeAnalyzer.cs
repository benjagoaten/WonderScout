using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Analysis;

/// <summary>Talent rating shown in the app.</summary>
public enum TalentTier { None, Good, Star, WorldClass }

public static class Talent
{
    /// <summary>
    /// Rating from the talent score (TalentScorer). Limits set from a real save: among 24,877 players aged 17
    /// or less, the median score was 40, 1% reached 66 and 0.1% reached 75.
    /// </summary>
    public static TalentTier TierFromScore(double score) => score switch
    {
        >= 75 => TalentTier.WorldClass,
        >= 67 => TalentTier.Star,
        >= 58 => TalentTier.Good,
        _ => TalentTier.None
    };

    /// <summary>Simple rating from PA alone (used by the console tool).</summary>
    public static TalentTier Tier(short pa) => pa switch
    {
        >= 170 => TalentTier.WorldClass,
        >= 150 => TalentTier.Star,
        >= 130 => TalentTier.Good,
        _ => TalentTier.None
    };

    public static string Label(TalentTier t) => L.T(t switch
    {
        TalentTier.WorldClass => "Verdensklasse",
        TalentTier.Star => "Stjerne-emne",
        TalentTier.Good => "Godt talent",
        _ => ""
    });
}

/// <summary>One youth intake: players a nation's clubs got on the same intake day.</summary>
public sealed class IntakeBatch
{
    public required Nation Nation { get; init; }
    public required IReadOnlyList<Player> Players { get; init; }  // best PA first
    public int MinUid { get; init; }
    public int MaxUid { get; init; }

    /// <summary>The club, if every player in the intake belongs to the same one (typically your own club,
    /// whose intake comes on a different day than the computer-controlled clubs).</summary>
    public Club? SingleClub =>
        Players.Count > 0 && Players.All(p => p.Club != null && p.Club.Address == Players[0].Club!.Address) ? Players[0].Club : null;

    /// <summary>Median birth year: tells which year group (årgang) the intake belongs to.</summary>
    public int BirthCohort => Players.Select(p => (int)p.RawDateOfBirth.Year).OrderBy(y => y).ElementAt(Players.Count / 2);

    public short BestPa => Players.Count == 0 ? (short)0 : Players.Max(p => p.PotentialAbility);
    public double AveragePa => Players.Count == 0 ? 0 : Players.Average(p => p.PotentialAbility);
    public int CountAtLeast(TalentTier tier) => Players.Count(p => Talent.Tier(p.PotentialAbility) >= tier);
}

/// <summary>
/// Finds youth intakes without needing older snapshots.
///
/// How: the game gives every new person the next free UID. On a nation's intake day all its clubs get
/// their new youngsters in one go, so their UIDs form one tight block. Between two intakes of the same
/// nation lie thousands of UIDs from other nations (and staff). So: take players the game generated,
/// young enough to come from an intake, group them by the club's nation, sort by UID and start a new
/// batch wherever there is a big jump. Higher UIDs = newer, so the newest intakes come first.
///
/// Limits: no intake DATE yet (that needs saved scans, Milestone 3-4), and players who have moved
/// abroad since are grouped by their current club's nation.
/// </summary>
public static class IntakeAnalyzer
{
    public static List<IntakeBatch> FindBatches(IEnumerable<Player> players, int maxAge = 17, int gap = 2_000, int minBatchSize = 5)
    {
        var batches = new List<IntakeBatch>();
        var candidates = players
            .Where(p => p.IsGenerated && p.Age is int a && a <= maxAge)
            .GroupBy(p => (p.Club?.Nation ?? p.Nation)!.Address);

        foreach (var group in candidates)
        {
            var sorted = group.OrderBy(p => p.Uid).ToList();
            var nation = sorted[0].Club?.Nation ?? sorted[0].Nation!;
            var current = new List<Player>();
            for (int i = 0; i < sorted.Count; i++)
            {
                if (current.Count > 0 && sorted[i].Uid - current[^1].Uid > gap)
                {
                    Add(current);
                    current = new List<Player>();
                }
                current.Add(sorted[i]);
            }
            Add(current);

            void Add(List<Player> list)
            {
                if (list.Count < minBatchSize) return;
                batches.Add(new IntakeBatch
                {
                    Nation = nation,
                    Players = list.OrderByDescending(p => p.PotentialAbility).ThenByDescending(p => p.CurrentAbility).ToList(),
                    MinUid = list[0].Uid,
                    MaxUid = list[^1].Uid
                });
            }
        }
        return batches.OrderByDescending(b => b.MaxUid).ToList();
    }

    /// <summary>
    /// Every nation's newest year group: all of its intakes whose birth cohort is the nation's youngest.
    /// A nation can have several intakes per year (your own club gets its intake on another day than
    /// the computer-controlled clubs), so taking only the single newest batch would miss some.
    /// </summary>
    public static List<IntakeBatch> LatestPerNation(IEnumerable<IntakeBatch> batches) =>
        batches.GroupBy(b => b.Nation.Address)
            .SelectMany(g =>
            {
                int newest = g.Max(b => b.BirthCohort);
                return g.Where(b => b.BirthCohort == newest);
            })
            .ToList();
}
