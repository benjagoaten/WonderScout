using System.Globalization;
using System.Text;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.Models;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>Milestone 2 commands: scan, calibrate-date, rtti.</summary>
internal static class PlayerCommands
{
    // ------------------------------------------------------------------ scan

    public static int Scan(GameProcess game, OffsetsFile config, CliOptions opts)
    {
        var profile = ResolveProfile(game, config, out _);
        if (profile == null) return 3;

        ScanResult result;
        try
        {
            var reader = new PlayerReader(game, profile);
            Console.WriteLine("Scanning player database...");
            result = reader.ScanAll();
        }
        catch (LayoutMismatchException ex)
        {
            Log.Error("Layout mismatch: " + ex.Message);
            Console.WriteLine();
            Console.WriteLine("The game's memory layout does not match offsets.json, so nothing is shown.");
            return 4;
        }

        Console.WriteLine($"  Player objects found : {result.ObjectsFound:N0} ({result.Rejected} rejected, {result.Duplicates} duplicates)");
        Console.WriteLine($"  Valid players        : {result.Players.Count:N0} ({result.WomenExcluded} women excluded)");
        Console.WriteLine($"  Time                 : locate {result.LocateTime.TotalSeconds:F1}s, heap scan {result.HeapScanTime.TotalSeconds:F1}s " +
                          $"({result.BytesScanned / 1073741824.0:F1} GB), parse {result.ParseTime.TotalSeconds:F1}s");
        Console.WriteLine($"  In-game date         : {result.GameDate?.ToString("yyyy-MM-dd") ?? "unknown"}");
        foreach (var w in result.Warnings) Log.Warn(w);

        // --- filters ---
        IEnumerable<Player> q = result.Players;
        if (opts.GetInt("max-age") is int maxAge)
        {
            if (result.GameDate == null)
            {
                Console.WriteLine("--max-age needs the in-game date. Run: calibrate-date <in-game date> first.");
                return 5;
            }
            q = q.Where(p => p.Age <= maxAge);
        }
        if (opts.Get("nation") is string nat)
            q = q.Where(p => p.Nation != null &&
                             (string.Equals(p.Nation.Code, nat, StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(p.Nation.Name, nat, StringComparison.OrdinalIgnoreCase)));
        if (opts.GetInt("min-pa") is int minPa) q = q.Where(p => p.PotentialAbility >= minPa);
        if (opts.Has("newgens")) q = q.Where(p => p.IsGenerated);

        // Money is shown in the currency of the nation given with --currency (default Denmark = kr.).
        string curCode = opts.Get("currency") ?? "DEN";
        var currency = result.Players.Select(p => p.Nation)
            .FirstOrDefault(n => n != null && string.Equals(n.Code, curCode, StringComparison.OrdinalIgnoreCase))?.Currency;
        if (currency == null)
            Log.Warn($"No currency found for nation '{curCode}'. Values are shown in the game's base currency.");
        double ToShown(long v) => currency?.FromBase(v) ?? v;

        if (opts.Get("max-value") is string mv)
        {
            if (!TryParseMoney(mv, out double maxValue))
            {
                Console.WriteLine("--max-value takes an amount like 5000000, 500k, 50m or 2.5m (in the shown currency).");
                return 64;
            }
            q = q.Where(p => p.HasValue && ToShown(p.ValueBase) <= maxValue);
        }

        var list = q.OrderByDescending(p => p.PotentialAbility).ThenByDescending(p => p.CurrentAbility).ToList();
        int top = opts.GetInt("top") ?? 30;

        Console.WriteLine();
        Console.WriteLine($"{list.Count:N0} players match. Top {Math.Min(top, list.Count)} by PA:");
        Console.WriteLine($"{"Name",-26} {"Age",3} {"Nat",-4} {"Club",-24} {"CA",3} {"PA",3} {"Value",16}  UID");
        foreach (var p in list.Take(top))
        {
            Console.WriteLine($"{Cut(p.DisplayName, 26),-26} {p.Age?.ToString() ?? "?",3} {p.Nation?.Code ?? "?",-4} " +
                              $"{Cut(p.Club?.Name ?? "(no club)", 24),-24} {p.CurrentAbility,3} {p.PotentialAbility,3} " +
                              $"{FormatValue(p, currency),16}  {p.Uid}");
        }

        if (opts.Get("csv") is string csv)
        {
            WriteCsv(csv, list, currency);
            Console.WriteLine($"\nWrote {list.Count:N0} rows to {Path.GetFullPath(csv)}");
        }
        return 0;
    }

    private static string FormatValue(Player p, Currency? c) => MoneyFormat.Value(p, c);

    // ------------------------------------------------------------------ check

    /// <summary>Runs the same proof the app uses on an unknown build, for every profile.</summary>
    public static int Check(GameProcess game, OffsetsFile config)
    {
        bool any = false;
        foreach (var p in config.Profiles)
        {
            try
            {
                var problems = LayoutCheck.Run(new PlayerReader(game, p).ScanAll());
                any |= problems.Count == 0;
                Console.WriteLine($"{p.Name}: {(problems.Count == 0 ? "FITS" : "REJECTED - " + string.Join("; ", problems))}");
            }
            catch (LayoutMismatchException ex) { Console.WriteLine($"{p.Name}: REJECTED - {ex.Message}"); }
        }
        return any ? 0 : 4;
    }

    // ------------------------------------------------------------------ intakes

    public static int Intakes(GameProcess game, OffsetsFile config, CliOptions opts)
    {
        var profile = ResolveProfile(game, config, out _);
        if (profile == null) return 3;
        var result = new PlayerReader(game, profile).ScanAll();
        if (result.GameDate == null) { Console.WriteLine("Ages unknown - the in-game date is needed."); return 5; }

        var batches = Core.Analysis.IntakeAnalyzer.FindBatches(result.Players, opts.GetInt("max-age") ?? 17, opts.GetInt("gap") ?? 2000);
        Console.WriteLine($"{batches.Count} intakes found (newest first):");
        foreach (var b in batches.Take(opts.GetInt("top") ?? 25))
        {
            var best = b.Players[0];
            Console.WriteLine($"  {b.Nation.Name,-22} {b.Players.Count,4} players  UID {b.MinUid}-{b.MaxUid}  avg PA {b.AveragePa,5:F1}  " +
                              $"best {best.DisplayName} ({best.Age}, {best.PotentialAbility})  born {b.Players.Min(p => p.RawDateOfBirth.Year)}-{b.Players.Max(p => p.RawDateOfBirth.Year)}");
        }
        return 0;
    }

    /// <summary>Parses 5000000, 500k, 50m, 2.5m, 2,5mio (case-insensitive).</summary>
    private static bool TryParseMoney(string s, out double value)
    {
        s = s.Trim().ToLowerInvariant().Replace(',', '.');
        double mult = 1;
        if (s.EndsWith("mio")) { mult = 1_000_000; s = s[..^3]; }
        else if (s.EndsWith("m")) { mult = 1_000_000; s = s[..^1]; }
        else if (s.EndsWith("k")) { mult = 1_000; s = s[..^1]; }
        bool ok = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        value *= mult;
        return ok && value >= 0;
    }

    private static void WriteCsv(string path, List<Player> players, Currency? currency)
        => Core.Export.CsvExporter.Write(path, players, currency);

    private static string Cut(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    // ------------------------------------------------------------------ calibrate-date

    public static int CalibrateDate(GameProcess game, OffsetsFile config, CliOptions opts)
    {
        var profile = ResolveProfile(game, config, out var version);
        if (profile == null) return 3;
        var cal = new GameDateCalibrator(game, profile.Module, version.GameAssemblyFingerprint + "/" + version.SteamBuildId);

        if (opts.Has("reset")) { cal.Reset(); Console.WriteLine("Date calibration reset."); return 0; }

        if (!DateOnly.TryParseExact(opts.Argument ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            Console.WriteLine("Give the in-game date shown in FM (top of the screen) as yyyy-mm-dd, e.g. calibrate-date 2027-02-12");
            return 64;
        }

        var left = cal.Observe(date, out bool first);
        Console.WriteLine($"{(first ? "First search" : "Narrowed down")}: {left.Count} candidate(s).");
        if (left.Count == 0)
        {
            Console.WriteLine("No candidates left. Check the date you typed, then run: calibrate-date --reset");
            return 6;
        }
        Console.WriteLine($"  ({left.Count(c => c.InModule)} in {profile.Module} globals, {left.Count(c => !c.InModule)} on the heap)");
        if (left.Count > 40 && left.Count <= 20000)
        {
            // Group heap hits by owning class + field offset: the real "today" usually stands out.
            var groups = left.Where(c => !c.InModule)
                .Select(c => cal.FindOwner((nint)c.Address))
                .GroupBy(o => o == null ? "owner unknown" : $"{o.ClassName} + 0x{o.FieldOffset:X}")
                .OrderBy(g => g.Count())
                .Take(40);
            Console.WriteLine("  Owners (class + field offset: count), rarest first:");
            foreach (var g in groups)
            {
                Console.WriteLine($"    {g.Key}: {g.Count()}");
                Log.Info($"Date owner group: {g.Key}: {g.Count()}");
            }
        }
        if (left.Count <= 40)
        {
            // Show where each candidate lives; for heap hits, which C++ object owns it.
            foreach (var c in left)
            {
                if (c.InModule)
                {
                    Console.WriteLine($"  global {profile.Module}+0x{c.Address:X}  dayBase {c.DayBase}");
                    Log.Info($"Date candidate: global rva 0x{c.Address:X} dayBase {c.DayBase}");
                }
                else
                {
                    var o = cal.FindOwner((nint)c.Address);
                    string owner = o == null ? "owner unknown" : $"{o.ClassName} + 0x{o.FieldOffset:X} (object 0x{o.ObjectAddress:X})";
                    Console.WriteLine($"  heap 0x{c.Address:X}  dayBase {c.DayBase}  {owner}");
                    Log.Info($"Date candidate: heap 0x{c.Address:X} dayBase {c.DayBase} {owner}");
                }
            }
        }
        Console.WriteLine(left.Count == 1
            ? "Only one candidate left. Send this output (or log.txt) so the date can be added to offsets.json."
            : "Press Continue in FM until the date changes, then run calibrate-date again with the new date.");
        return 0;
    }

    // ------------------------------------------------------------------ rtti

    public static int RttiInfo(GameProcess game, OffsetsFile config, string? arg)
    {
        if (string.IsNullOrWhiteSpace(arg)) { Console.WriteLine("Example: rtti db::ACTUAL_PLAYER"); return 64; }
        var profile = ResolveProfile(game, config, out _);
        string module = profile?.Module ?? "game_plugin.dll";

        string mangled = arg.StartsWith(".?A") ? arg : Mangle(arg);
        var rtti = new RttiLocator(game, module);
        nint vt = rtti.FindVtable(mangled);
        if (vt == 0) { Console.WriteLine($"{mangled}: not found in {module}"); return 1; }
        Console.WriteLine($"{mangled}: vtable at {module}+0x{(long)(vt - rtti.Module.BaseAddress):X}");

        var regions = game.GetReadableRegions().Where(r => r.Kind == RegionKind.Private && r.IsWritable).ToList();
        var hits = new MemoryScanner(game.Memory).FindQwords(new[] { (long)vt }, regions, out var st)[vt];
        Console.WriteLine($"{hits.Count:N0} objects on the heap ({st.Elapsed.TotalSeconds:F1}s). First few:");
        foreach (var h in hits.Take(5)) Console.WriteLine($"  0x{h:X}");
        return 0;
    }

    /// <summary>"db::ACTUAL_PLAYER" -> ".?AVACTUAL_PLAYER@db@@" (MSVC mangling for classes).</summary>
    private static string Mangle(string name)
    {
        var parts = name.Split("::");
        return ".?AV" + string.Join("@", parts.Reverse()) + "@@";
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>For research commands: the matching profile, or else the newest verified one that passes LayoutCheck.</summary>
    public static GameProfile? ResolveForResearch(GameProcess game, OffsetsFile config)
    {
        var v = GameVersionDetector.Detect(game);
        if (OffsetsConfig.FindProfile(config, v) is { } exact) return exact;
        foreach (var p in config.Profiles.Where(p => p.Verified).Reverse())
            if (LayoutCheck.Run(new PlayerReader(game, p).ScanAll()).Count == 0)
            {
                Console.WriteLine($"(unknown build {v.SteamBuildId}: using '{p.Name}', which passed the layout check)");
                return p;
            }
        Console.WriteLine("No profile fits this build.");
        return null;
    }

    private static GameProfile? ResolveProfile(GameProcess game, OffsetsFile config, out GameVersionInfo version)
    {
        version = GameVersionDetector.Detect(game);
        var profile = OffsetsConfig.FindProfile(config, version) ?? ResolveForResearch(game, config);
        if (profile == null)
        {
            Console.WriteLine($"This game build (Steam build {version.SteamBuildId ?? "?"}, {version.GameAssemblyFingerprint}) " +
                              "has no profile in offsets.json. Run 'info' for a ready-made profile block, and see docs/LOCATING.md.");
            Log.Warn("No profile for build " + version.GameAssemblyFingerprint);
        }
        return profile;
    }
}

