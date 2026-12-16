using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>
/// Research tool for finding new data (training, tactics): finds a player by name and shows what every pointer
/// in his object points to - the C++ class name when the target has a vtable - a few levels deep.
/// Read-only like everything else.
/// </summary>
internal static class Explore
{
    public static int Run(GameProcess game, GameProfile profile, string? name, int depth)
    {
        if (string.IsNullOrWhiteSpace(name)) { Console.WriteLine("Usage: explore \"<player name>\" [depth]"); return 64; }
        var reader = new PlayerReader(game, profile);
        var result = reader.ScanAll();
        var p = result.Players.FirstOrDefault(x => x.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase))
             ?? result.Players.FirstOrDefault(x => x.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (p == null) { Console.WriteLine($"No player called '{name}'"); return 1; }
        Console.WriteLine($"{p.DisplayName}  uid {p.Uid}  object 0x{p.Address:X}  club {p.Club?.Name}");

        var rtti = new RttiLocator(game, profile.Module);
        var m = game.Memory;
        var seen = new HashSet<nint>();

        void Walk(nint obj, int size, int level, string indent)
        {
            var buf = m.ReadBytes(obj, size);
            if (buf == null) return;
            for (int off = 0; off + 8 <= buf.Length; off += 8)
            {
                nint ptr = (nint)BitConverter.ToInt64(buf, off);
                if (!MemoryReader.IsPlausiblePointer(ptr)) continue;
                nint vt = m.ReadPointer(ptr);
                string? cls = MemoryReader.IsPlausiblePointer(vt) ? rtti.GetClassName(vt) : null;
                if (off == 0 && level > 0) continue; // own vtable
                string what = cls ?? Peek(m, ptr);
                Console.WriteLine($"{indent}+0x{off:X3} -> 0x{ptr:X}  {what}");
                if (cls != null && level < depth && seen.Add(ptr) && !cls.Contains("NATION") && !cls.Contains("CLUB@db"))
                    Walk(ptr, 0x200, level + 1, indent + "    ");
            }
        }
        Walk(p.Address, profile.GetOffset("player.size"), 0, "  ");
        return 0;
    }

    /// <summary>For pointers to plain data: a short look (text, or the first few int32s).</summary>
    private static string Peek(MemoryReader m, nint p)
    {
        var b = m.ReadBytes(p, 24);
        if (b == null) return "(unreadable)";
        int len = BitConverter.ToInt32(b, 0);
        if (len is > 0 and <= 20 && b.Skip(4).Take(len).All(c => c >= 32 && c < 127))
            return "\"" + System.Text.Encoding.UTF8.GetString(b, 4, len) + "\"";
        return "data " + string.Join(' ', Enumerable.Range(0, 6).Select(i => BitConverter.ToInt32(b, i * 4).ToString()));
    }
}
