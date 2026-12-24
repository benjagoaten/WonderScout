using System.Diagnostics;
using System.Text;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Cli;

/// <summary>
/// Console front-end. Run without arguments for "info"; see Usage() for all commands.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Log.Init();
        Log.Info($"Args: {string.Join(' ', args)}");

        // write-shortlist <file.fmf> <list name> <save id> <uid> [uid ...]  (no game needed)
        if (args.Length >= 4 && args[0] == "write-shortlist")
        {
            var uids = args.Skip(4).Select(int.Parse).ToList();
            File.WriteAllBytes(args[1], Core.Export.FmShortlistFile.Build(args[2], uids, saveId: uint.Parse(args[3])));
            Console.WriteLine($"Wrote {args[1]} ({uids.Count} players, save id {args[3]})");
            return 0;
        }

        try
        {
            var opts = CliOptions.Parse(args);
            Log.DebugEnabled = opts.Debug;

            OffsetsFile config;
            try { config = OffsetsConfig.Load(); }
            catch (InvalidOperationException ex)
            {
                Log.Error(ex.Message);
                return 2;
            }

            var attach = GameProcess.TryAttach(config.ProcessNames, config.WindowTitleContains, opts.Pid);
            if (!attach.Success)
            {
                Console.WriteLine();
                Console.WriteLine("Could not attach: " + attach.Error);
                Console.WriteLine("Start Football Manager 27, load a save (or reach the main menu), then run this again.");
                return 1;
            }

            using var game = attach.Process!; // "!" tells the compiler "I know this is not null here"

            return opts.Command switch
            {
                "info" => CmdInfo(game, config),
                "find-string" => CmdFindString(game, opts.Argument),
                "dump" => Diagnostics.Dump(game, opts.Argument),
                "find-ptr" => Diagnostics.FindPointers(game, opts.Argument),
                "where" => Diagnostics.Where(game, opts.Argument),
                "scan" => PlayerCommands.Scan(game, config, opts),
                "intakes" => PlayerCommands.Intakes(game, config, opts),
                "calibrate-date" => PlayerCommands.CalibrateDate(game, config, opts),
                "explore" => PlayerCommands.ResolveForResearch(game, config) is { } ep ? Explore.Run(game, ep, opts.Argument, opts.GetInt("depth") ?? 2) : 3,
                "develop" => PlayerCommands.ResolveForResearch(game, config) is { } dp ? DevelopResearch.Run(game, dp, opts.Argument) : 3,
                "nations" => PlayerCommands.ResolveForResearch(game, config) is { } np ? NationResearch.Run(game, np) : 3,
                "teams" => PlayerCommands.ResolveForResearch(game, config) is { } tp ? TeamResearch.Run(game, tp, opts.Argument, opts.GetInt("bytes") ?? 0x200) : 3,
                "check" => PlayerCommands.Check(game, config),
                "rtti" => PlayerCommands.RttiInfo(game, config, opts.Argument),
                _ => Usage($"Unknown command '{opts.Command}'")
            };
        }
        catch (Exception ex)
        {
            Log.Error("Unhandled error", ex);
            Console.WriteLine($"Unexpected error - details written to {Log.FilePath}");
            return 99;
        }
    }

    // ------------------------------------------------------------------ info

    private static int CmdInfo(GameProcess game, OffsetsFile config)
    {
        Header("Process");
        Row("PID", game.Pid.ToString());
        Row("Name", game.ProcessName);
        Row("Window title", game.WindowTitle ?? "-");
        Row("Executable", game.ExePath);
        Row("Started", game.StartTime?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-");
        Row("Modules loaded", game.Modules.Count.ToString());
        Row("Access", "PROCESS_VM_READ | PROCESS_QUERY_INFORMATION (read-only)");

        foreach (var name in new[] { "fm.exe", "GameAssembly.dll", "UnityPlayer.dll" })
        {
            var m = game.FindModule(name);
            Row(name, m == null ? "NOT LOADED" : $"base 0x{m.BaseAddress:X}  size {m.Size / 1048576.0:F1} MB");
        }

        Header("Game version");
        var v = GameVersionDetector.Detect(game);
        Row("Steam app / build", $"{v.SteamAppId ?? "-"} / {v.SteamBuildId ?? "-"}  ({v.SteamGameName ?? "not a Steam install"})");
        Row("Unity version", v.UnityVersion ?? "-");
        Row("IL2CPP metadata ver", v.Il2CppMetadataVersion?.ToString() ?? "-");
        Row("GameAssembly print", v.GameAssemblyFingerprint);
        Row("Memory read check", v.MemoryHeaderMatchesDisk
            ? "OK (PE header read from game memory matches file on disk)"
            : "FAILED (could not read GameAssembly header from memory)");

        Header("Memory");
        var sw = Stopwatch.StartNew();
        var regions = game.GetReadableRegions();
        sw.Stop();
        long total = regions.Sum(r => r.Size);
        long priv = regions.Where(r => r.Kind == RegionKind.Private).Sum(r => r.Size);
        long privRw = regions.Where(r => r.Kind == RegionKind.Private && r.IsWritable).Sum(r => r.Size);
        Row("Readable regions", $"{regions.Count:N0}  ({total / 1048576.0:N0} MB, enumerated in {sw.ElapsedMilliseconds} ms)");
        Row("Private RW (heap)", $"{privRw / 1048576.0:N0} MB  <- where player objects live");
        Log.Info($"Regions={regions.Count}, total={total}, private={priv}, privateRW={privRw}");

        Header("Layout profile (offsets.json)");
        var profile = OffsetsConfig.FindProfile(config, v);
        if (profile != null)
        {
            Row("Matched profile", $"{profile.Name} (game {profile.GameVersion ?? "?"}, verified={profile.Verified})");
            Row("Signatures/offsets", $"{profile.Signatures.Count} / {profile.Offsets.Count}");
            Log.Info($"Matched profile '{profile.Name}'");
        }
        else
        {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("  No profile in offsets.json matches this game build.");
            Console.WriteLine("  Player reading stays disabled until one does (no guessing on unknown layouts).");
            Console.ForegroundColor = prev;
            Console.WriteLine("  Paste this into the \"profiles\" array of config/offsets.json:");
            Console.WriteLine();
            Console.WriteLine(Indent(OffsetsConfig.SuggestProfileJson(v), "    "));
            Log.Warn("No matching profile for this build. Suggested: " + OffsetsConfig.SuggestProfileJson(v).Replace(Environment.NewLine, " "));
        }

        Console.WriteLine();
        Console.WriteLine($"Log file: {Log.FilePath}");
        return 0;
    }

    // ------------------------------------------------------------------ find-string

    private static int CmdFindString(GameProcess game, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Usage("find-string needs a text, e.g. find-string \"Kasper Schmeichel\"");

        var regions = game.GetReadableRegions().Where(r => r.Kind == RegionKind.Private && r.IsWritable).ToList();
        var scanner = new MemoryScanner(game.Memory);
        Console.WriteLine($"Scanning {regions.Sum(r => r.Size) / 1048576.0:N0} MB of heap for \"{text}\" (UTF-16 and UTF-8)...");

        var utf16 = scanner.FindAll(Encoding.Unicode.GetBytes(text), regions, 200, out var s16);
        var utf8 = scanner.FindAll(Encoding.UTF8.GetBytes(text), regions, 200, out var s8);

        Console.WriteLine($"UTF-16: {utf16.Count} hit(s) in {s16.Elapsed.TotalSeconds:F2}s ({s16.BytesScanned / 1048576.0 / Math.Max(s16.Elapsed.TotalSeconds, 0.001):N0} MB/s)");
        foreach (var a in utf16.Take(50))
        {
            // If this is an IL2CPP System.String, the object starts 0x14 before the characters
            // and the int at +0x10 equals the text length.
            nint obj = a - 0x14;
            int len = game.Memory.ReadInt32(a - 0x04, -1);
            string note = len == text.Length
                ? $"looks like IL2CPP System.String object @ 0x{obj:X}"
                : "";
            Console.WriteLine($"  0x{a:X}  {note}");
        }

        Console.WriteLine($"UTF-8 : {utf8.Count} hit(s) in {s8.Elapsed.TotalSeconds:F2}s");
        foreach (var a in utf8.Take(20)) Console.WriteLine($"  0x{a:X}");

        Log.Info($"find-string '{text}': utf16={utf16.Count}, utf8={utf8.Count}, {s16.BytesScanned} bytes, {s16.Elapsed.TotalMilliseconds:F0} ms, failedChunks={s16.FailedChunks}");
        return 0;
    }

    // ------------------------------------------------------------------ helpers

    private static int Usage(string? error = null)
    {
        if (error != null) Console.WriteLine(error);
        Console.WriteLine("""
            Usage: FM27YouthRadar <command> [options]
              info                             process, version and profile info (default)
              scan [--top 30] [--max-age 17] [--nation DEN] [--min-pa 120] [--newgens]
                   [--max-value 50m] [--currency DEN] [--csv players.csv]
                                               read all players and list the best by PA
              check                            does each profile in offsets.json fit the running build?
              calibrate-date <yyyy-mm-dd>      teach the tool where the in-game date is (run twice)
              calibrate-date --reset           start date calibration over
              rtti <ClassName>                 find a C++ class vtable by RTTI name and count its objects
              find-string "text" | dump <addr> [bytes] | find-ptr <addr> [range] | where <addr>
            Options: --pid N  --debug
            """);
        return 64;
    }

    private static void Header(string title)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"== {title} ".PadRight(70, '='));
        Console.ResetColor();
    }

    private static void Row(string key, string value) => Console.WriteLine($"  {key,-22}{value}");

    private static string Indent(string s, string pad) =>
        string.Join(Environment.NewLine, s.Split('\n').Select(l => pad + l.TrimEnd('\r')));
}

/// <summary>
/// Tiny hand-rolled argument parser. "--name value" pairs go into Named, "--flag" alone gets value "true".
/// </summary>
internal sealed record CliOptions(string Command, string? Argument, int? Pid, bool Debug, Dictionary<string, string> Named)
{
    private static readonly HashSet<string> Flags = new() { "debug", "newgens", "reset" };

    public string? Get(string name) => Named.TryGetValue(name, out var v) ? v : null;
    public int? GetInt(string name) => int.TryParse(Get(name), out var v) ? v : null;
    public bool Has(string name) => Named.ContainsKey(name);

    public static CliOptions Parse(string[] args)
    {
        string command = "info";
        string? argument = null;
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var positional = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                var key = args[i][2..];
                if (!Flags.Contains(key) && i + 1 < args.Length) { named[key] = args[i + 1]; i++; }
                else named[key] = "true";
            }
            else positional.Add(args[i]);
        }

        if (positional.Count > 0) command = positional[0].ToLowerInvariant();
        if (positional.Count > 1) argument = string.Join(' ', positional.Skip(1));
        int? pid = int.TryParse(named.GetValueOrDefault("pid"), out var p) ? p : null;
        return new CliOptions(command, argument, pid, named.ContainsKey("debug"), named);
    }
}
