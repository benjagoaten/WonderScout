using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>Lists every nation in the save (uid, code, name as the game has it, players), for the translated nation names. Read-only.</summary>
internal static class NationResearch
{
    public static int Run(GameProcess game, GameProfile profile)
    {
        var result = new PlayerReader(game, profile).ScanAll();
        foreach (var g in result.Players.Select(p => p.Nation).Concat(result.Players.Select(p => p.Club?.Nation)).Where(n => n != null)
                     .GroupBy(n => n!.Uid).OrderBy(g => g.Key))
            Console.WriteLine($"NATION\t{g.Key}\t{g.First()!.Code}\t{g.First()!.Name}\t{g.First()!.ShortName}\t{g.Count()}");
        return 0;
    }
}
