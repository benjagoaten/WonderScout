using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>Prints the training advice (FM focuses) for players by name, to check DevelopmentAdvisor. Read-only.</summary>
internal static class DevelopResearch
{
    public static int Run(GameProcess game, GameProfile profile, string? names)
    {
        if (string.IsNullOrWhiteSpace(names)) { Console.WriteLine("Usage: develop \"<name>;<name>\""); return 64; }
        var result = new PlayerReader(game, profile).ScanAll();
        foreach (var name in names.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = result.Players.FirstOrDefault(x => x.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase))
                 ?? result.Players.FirstOrDefault(x => x.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (p == null) { Console.WriteLine($"No player '{name}'"); continue; }
            var plan = DevelopmentAdvisor.For(p);
            Console.WriteLine($"\n{p.DisplayName} ({p.Age}) uid={p.Uid} {p.PositionText}  best={TalentScorer.BestPosition(p)}");
            Console.WriteLine("  raw position ratings by index: " + string.Join(" ", p.PositionRatings.Select((r, i) => $"[{i}]={r}")));
            foreach (var t in plan?.Training ?? Array.Empty<TrainingTip>())
                Console.WriteLine($"  {t.Priority}. {t.English}: " + string.Join(", ", t.Attrs.Select(a => $"{a.Attr} {a.Value}{(a.Needs ? "*" : "")}")) + $"   — {t.Reason}");
        }
        return 0;
    }
}
