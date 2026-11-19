using System.Diagnostics;
using System.Text.RegularExpressions;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.Core.ProcessAttach;

/// <summary>
/// Everything we can learn about "which build of FM27 is this".
/// "?" after a type (string?, long?) means the value may be null (unknown).
/// </summary>
public sealed record GameVersionInfo
{
    public string? UnityVersion { get; init; }            // from fm.exe / UnityPlayer.dll product version
    public string? SteamAppId { get; init; }
    public string? SteamBuildId { get; init; }            // changes with every Steam patch -> best version key
    public string? SteamGameName { get; init; }
    public long? GameAssemblySize { get; init; }          // IL2CPP compiled game code
    public uint? GameAssemblyPeTimestamp { get; init; }   // from the PE header IN MEMORY
    public uint? GameAssemblyPeTimestampOnDisk { get; init; }
    public int? Il2CppMetadataVersion { get; init; }      // global-metadata.dat header version
    public bool MemoryHeaderMatchesDisk { get; init; }

    /// <summary>Build fingerprint independent of Steam: GameAssembly PE timestamp + file size.</summary>
    public string GameAssemblyFingerprint =>
        GameAssemblyPeTimestamp.HasValue && GameAssemblySize.HasValue
            ? $"GA-{GameAssemblyPeTimestamp.Value:X8}-{GameAssemblySize.Value}"
            : "unknown";
}

public static class GameVersionDetector
{
    public static GameVersionInfo Detect(GameProcess game)
    {
        string dir = game.InstallDirectory;
        string? unity = TryProductVersion(game.ExePath) ?? TryProductVersion(Path.Combine(dir, "UnityPlayer.dll"));

        // --- GameAssembly.dll: read PE timestamp from the loaded module in memory, and from disk ---
        long? gaSize = null;
        uint? tsMem = null, tsDisk = null;
        var ga = game.FindModule("GameAssembly.dll");
        if (ga != null)
        {
            try { gaSize = new FileInfo(ga.Path).Length; } catch (Exception ex) { Log.Warn($"Could not stat GameAssembly.dll: {ex.Message}"); }
            tsMem = ReadPeTimestampFromMemory(game, ga.BaseAddress);
            tsDisk = ReadPeTimestampFromDisk(ga.Path);
        }

        var (appId, buildId, gameName) = TryReadSteamManifest(dir);

        var info = new GameVersionInfo
        {
            UnityVersion = unity,
            SteamAppId = appId,
            SteamBuildId = buildId,
            SteamGameName = gameName,
            GameAssemblySize = gaSize,
            GameAssemblyPeTimestamp = tsMem,
            GameAssemblyPeTimestampOnDisk = tsDisk,
            Il2CppMetadataVersion = TryReadMetadataVersion(dir, game.ExePath),
            MemoryHeaderMatchesDisk = tsMem.HasValue && tsMem == tsDisk
        };

        Log.Info($"Version: Unity={info.UnityVersion}, SteamApp={info.SteamAppId}, SteamBuild={info.SteamBuildId}, " +
                 $"GA={info.GameAssemblyFingerprint}, il2cppMeta={info.Il2CppMetadataVersion}, memMatchesDisk={info.MemoryHeaderMatchesDisk}");
        return info;
    }

    private static string? TryProductVersion(string path)
    {
        try { return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).ProductVersion : null; }
        catch { return null; }
    }

    /// <summary>
    /// PE format: "MZ" at module base, int32 e_lfanew at +0x3C pointing to "PE\0\0",
    /// then IMAGE_FILE_HEADER where TimeDateStamp is at +8 from the "PE" signature.
    /// Reading this proves our ReadProcessMemory access really works.
    /// </summary>
    private static uint? ReadPeTimestampFromMemory(GameProcess game, nint moduleBase)
    {
        var m = game.Memory;
        if (m.ReadInt16(moduleBase) != 0x5A4D) { Log.Warn("Module base does not start with 'MZ' - memory read failed?"); return null; }
        int lfanew = m.ReadInt32(moduleBase + 0x3C);
        if (lfanew <= 0 || lfanew > 0x1000 || m.ReadInt32(moduleBase + lfanew) != 0x00004550) return null;
        return m.TryRead(moduleBase + lfanew + 8, out uint ts) ? ts : null;
    }

    private static uint? ReadPeTimestampFromDisk(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs);
            if (br.ReadUInt16() != 0x5A4D) return null;
            fs.Position = 0x3C;
            int lfanew = br.ReadInt32();
            fs.Position = lfanew;
            if (br.ReadUInt32() != 0x00004550) return null;
            fs.Position = lfanew + 8;
            return br.ReadUInt32();
        }
        catch (Exception ex) { Log.Warn($"Could not read PE header from disk: {ex.Message}"); return null; }
    }

    /// <summary>global-metadata.dat starts with magic 0xFAB11BAF followed by an int32 version.</summary>
    private static int? TryReadMetadataVersion(string dir, string exePath)
    {
        try
        {
            var dataDir = Path.Combine(dir, Path.GetFileNameWithoutExtension(exePath) + "_Data");
            var path = Path.Combine(dataDir, "il2cpp_data", "Metadata", "global-metadata.dat");
            if (!File.Exists(path)) return null;
            using var br = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            if (br.ReadUInt32() != 0xFAB11BAF) { Log.Warn("global-metadata.dat has unexpected magic (encrypted/obfuscated?)."); return null; }
            return br.ReadInt32();
        }
        catch (Exception ex) { Log.Warn($"Could not read il2cpp metadata header: {ex.Message}"); return null; }
    }

    /// <summary>
    /// For Steam installs (…\steamapps\common\&lt;installdir&gt;\fm.exe) finds the matching appmanifest_*.acf
    /// and reads "appid", "buildid" and "name".
    /// </summary>
    private static (string? appId, string? buildId, string? name) TryReadSteamManifest(string installDir)
    {
        try
        {
            var gameDir = new DirectoryInfo(installDir);
            var common = gameDir.Parent;
            var steamapps = common?.Parent;
            if (common == null || steamapps == null ||
                !common.Name.Equals("common", StringComparison.OrdinalIgnoreCase) ||
                !steamapps.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
            {
                Log.Info("Game is not in a Steam library folder; skipping Steam build detection.");
                return (null, null, null);
            }

            foreach (var acf in steamapps.GetFiles("appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf.FullName);
                var dirMatch = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
                if (!dirMatch.Success || !dirMatch.Groups[1].Value.Equals(gameDir.Name, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? Get(string key)
                {
                    var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"");
                    return m.Success ? m.Groups[1].Value : null;
                }
                return (Get("appid"), Get("buildid"), Get("name"));
            }
        }
        catch (Exception ex) { Log.Warn($"Steam manifest lookup failed: {ex.Message}"); }
        return (null, null, null);
    }
}
