using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>
/// Research tool for the Club page: groups one club's players by the db::TEAM they play for (first team, B team,
/// U19...) and prints each team object side by side, so the field that says which team it is can be found by
/// comparing. Read-only like everything else.
/// Usage: teams "Brøndby" [bytes]
/// </summary>
internal static class TeamResearch
{
    public static int Run(GameProcess game, GameProfile profile, string? clubName, int bytes)
    {
        if (string.IsNullOrWhiteSpace(clubName)) { Console.WriteLine("Usage: teams \"<club name>\" [--bytes N]"); return 64; }
        var reader = new PlayerReader(game, profile);
        var result = reader.ScanAll();
        var m = game.Memory;
        var rtti = new RttiLocator(game, profile.Module);
        int teamOff = profile.GetOffset("player.team");

        var mine = result.Players.Where(p => p.Club != null && p.Club.Name.Contains(clubName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0) { Console.WriteLine($"No players at a club called '{clubName}'"); return 1; }
        var groups = mine.GroupBy(p => m.ReadPointer(p.Address + teamOff)).OrderByDescending(g => g.Average(p => p.CurrentAbility)).ToList();
        Console.WriteLine($"{mine[0].Club!.Name}: {mine.Count} players in {groups.Count} team objects");

        var dumps = new List<(nint Ptr, byte[] Buf)>();
        foreach (var g in groups)
        {
            nint t = g.Key;
            string cls = rtti.GetClassName(m.ReadPointer(t)) ?? "?";
            var ages = g.Where(p => p.Age != null).Select(p => p.Age!.Value).DefaultIfEmpty().ToList();
            Console.WriteLine($"\nTEAM 0x{t:X}  {cls}  players {g.Count()}  age {ages.Min()}-{ages.Max()}  avg CA {g.Average(p => p.CurrentAbility):0}");
            Console.WriteLine("  e.g. " + string.Join(", ", g.OrderByDescending(p => p.CurrentAbility).Take(4).Select(p => $"{p.DisplayName} ({p.Age})")));
            var buf = m.ReadBytes(t, bytes);
            if (buf != null) dumps.Add((t, buf));
            // pointers that lead to text: candidate team names
            if (buf != null)
                for (int off = 8; off + 8 <= buf.Length; off += 8)
                {
                    nint ptr = (nint)BitConverter.ToInt64(buf, off);
                    if (!MemoryReader.IsPlausiblePointer(ptr)) continue;
                    var s = Text(m, ptr);
                    string? c = rtti.GetClassName(m.ReadPointer(ptr));
                    if (s != null || c != null) Console.WriteLine($"  +0x{off:X3} -> {(c ?? "\"" + s + "\"")}");
                }
        }

        // Side by side: every 4-byte slot whose value differs between the team objects (pointers left out)
        Console.WriteLine("\nOffsets that differ between the teams (int32 / bytes):");
        for (int off = 0; off + 4 <= bytes; off += 4)
        {
            var vals = dumps.Select(d => BitConverter.ToInt32(d.Buf, off)).ToList();
            if (vals.Distinct().Count() < 2) continue;
            bool pointerish = dumps.Any(d => off % 8 == 0 && off + 8 <= bytes && MemoryReader.IsPlausiblePointer((nint)BitConverter.ToInt64(d.Buf, off)))
                              || dumps.Any(d => off % 8 == 4 && MemoryReader.IsPlausiblePointer((nint)BitConverter.ToInt64(d.Buf, off - 4)));
            if (pointerish) continue;
            Console.WriteLine($"  +0x{off:X3}  " + string.Join("  |  ", dumps.Select(d =>
                $"{BitConverter.ToInt32(d.Buf, off),11}  [{string.Join(' ', d.Buf.Skip(off).Take(4).Select(x => x.ToString("X2")))}]")));
        }
        return 0;
    }

    /// <summary>A length-prefixed or plain UTF-8/UTF-16 text at p, or null.</summary>
    private static string? Text(MemoryReader m, nint p)
    {
        var b = m.ReadBytes(p, 64);
        if (b == null) return null;
        int len = BitConverter.ToInt32(b, 0);
        if (len is > 1 and <= 50 && 4 + len <= b.Length && b.Skip(4).Take(len).All(c => c >= 32))
            return System.Text.Encoding.UTF8.GetString(b, 4, len);
        int n = 0; while (n + 1 < b.Length && (b[n] != 0 || b[n + 1] != 0) && b[n + 1] == 0 && b[n] >= 32) n += 2;
        if (n >= 6) return System.Text.Encoding.Unicode.GetString(b, 0, n);
        n = 0; while (n < b.Length && b[n] >= 32 && b[n] < 127) n++;
        if (n >= 4 && n < b.Length && b[n] == 0) return System.Text.Encoding.ASCII.GetString(b, 0, n);
        return null;
    }
}
