using System.Globalization;
using System.Text;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.ProcessAttach;

namespace FM27YouthRadar.Cli;

/// <summary>
/// Reverse-engineering helpers (all read-only). Used to locate structures when a patch moves them.
///   dump 0x1234ABCD [bytes]            hex + ASCII dump, plus each 8-byte value annotated
///   find-ptr 0x1234ABCD [maxBack]      find 8-byte slots pointing into [addr - maxBack, addr]
///   where 0x1234ABCD                   which module/region an address belongs to
/// </summary>
internal static class Diagnostics
{
    public static int Dump(GameProcess game, string? arg)
    {
        var parts = Split(arg);
        if (parts.Length < 1 || !TryParseAddr(parts[0], out var addr)) return Fail("dump needs an address, e.g. dump 0x218E8B6B500 256");
        int len = parts.Length > 1 && int.TryParse(parts[1], out var l) ? Math.Clamp(l, 16, 65536) : 256;

        var bytes = game.Memory.ReadBytes(addr, len);
        if (bytes == null) return Fail($"Could not read {len} bytes at 0x{addr:X}");

        Console.WriteLine($"Dump of 0x{addr:X} ({len} bytes)  [{Describe(game, addr)}]");
        for (int off = 0; off < len; off += 16)
        {
            var sb = new StringBuilder();
            sb.Append($"+{off:X4}  ");
            for (int i = 0; i < 16; i++)
                sb.Append(off + i < len ? $"{bytes[off + i]:X2} " : "   ");
            sb.Append(' ');
            for (int i = 0; i < 16 && off + i < len; i++)
            {
                byte b = bytes[off + i];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            // Annotate pointer-looking qwords
            for (int q = 0; q < 16 && off + q + 8 <= len; q += 8)
            {
                long v = BitConverter.ToInt64(bytes, off + q);
                if (MemoryReader.IsPlausiblePointer((nint)v) && game.Memory.TryRead((nint)v, out byte _))
                    sb.Append($"   [+{off + q:X}] -> 0x{v:X} {Describe(game, (nint)v)}");
            }
            Console.WriteLine(sb.ToString());
        }
        return 0;
    }

    public static int FindPointers(GameProcess game, string? arg)
    {
        var parts = Split(arg);
        if (parts.Length < 1 || !TryParseAddr(parts[0], out var addr)) return Fail("find-ptr needs an address, e.g. find-ptr 0x218E8B6B500 0x100");
        long back = 0;
        if (parts.Length > 1) TryParseLong(parts[1], out back);

        var regions = game.GetReadableRegions().Where(r => r.IsWritable).ToList();
        var scanner = new MemoryScanner(game.Memory);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var hits = scanner.FindPointersInRange(addr - (nint)back, addr, regions, 500);
        Console.WriteLine($"{hits.Count} slot(s) point into [0x{addr - (nint)back:X}, 0x{addr:X}] ({sw.ElapsedMilliseconds} ms)");
        foreach (var (slot, value) in hits.Take(100))
            Console.WriteLine($"  0x{slot:X} -> 0x{value:X} (target-{(long)(addr - value):X})  [{Describe(game, slot)}]");
        return 0;
    }

    public static int Where(GameProcess game, string? arg)
    {
        if (!TryParseAddr(arg ?? "", out var addr)) return Fail("where needs an address");
        Console.WriteLine($"0x{addr:X}: {Describe(game, addr)}");
        return 0;
    }

    /// <summary>"game_plugin.dll+0x1234" for module addresses, otherwise "heap".</summary>
    public static string Describe(GameProcess game, nint addr)
    {
        foreach (var m in game.Modules)
            if (addr >= m.BaseAddress && addr < m.BaseAddress + m.Size)
                return $"{m.Name}+0x{(long)(addr - m.BaseAddress):X}";
        return "heap";
    }

    private static string[] Split(string? s) => (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static bool TryParseAddr(string s, out nint addr)
    {
        bool ok = TryParseLong(s, out long v);
        addr = (nint)v;
        return ok;
    }

    private static bool TryParseLong(string s, out long v)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(s[2..], NumberStyles.HexNumber, null, out v);
        return long.TryParse(s, out v);
    }

    private static int Fail(string msg) { Console.WriteLine(msg); return 64; }
}
