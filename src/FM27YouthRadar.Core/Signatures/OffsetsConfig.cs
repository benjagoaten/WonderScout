using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.ProcessAttach;

namespace FM27YouthRadar.Core.Signatures;

/// <summary>Root of offsets.json. Properties map 1:1 to JSON keys (camelCase).</summary>
public sealed class OffsetsFile
{
    public int SchemaVersion { get; set; }
    public List<string> ProcessNames { get; set; } = new();
    public string? WindowTitleContains { get; set; }
    public List<GameProfile> Profiles { get; set; } = new();
}

/// <summary>One known game build: how to recognise it + the signatures/offsets that work for it.</summary>
public sealed class GameProfile
{
    public string Name { get; set; } = "";
    public string? GameVersion { get; set; }   // what FM shows in-game, e.g. "27.1.0" (for humans)
    public bool Verified { get; set; }
    public ProfileMatch Match { get; set; } = new();

    /// <summary>Native module that holds the game database (FM27: game_plugin.dll).</summary>
    public string Module { get; set; } = "game_plugin.dll";

    /// <summary>
    /// Signatures. "rtti.*" entries are MSVC RTTI class names; their vtables are located at runtime,
    /// so they survive patches as long as SI doesn't rename the class.
    /// </summary>
    public Dictionary<string, string> Signatures { get; set; } = new();

    /// <summary>Field offsets as hex strings, e.g. "player.ca": "0x264".</summary>
    public Dictionary<string, string> Offsets { get; set; } = new();

    public int GetOffset(string key)
    {
        if (!TryGetOffset(key, out int v))
            throw new KeyNotFoundException($"Offset '{key}' is missing from profile '{Name}' in offsets.json");
        return v;
    }

    public bool TryGetOffset(string key, out int value)
    {
        value = 0;
        if (!Offsets.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return false;
        raw = raw.Trim();
        return raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? int.TryParse(raw[2..], NumberStyles.HexNumber, null, out value)
            : int.TryParse(raw, out value);
    }

    public string GetSignature(string key) =>
        Signatures.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s)
            ? s
            : throw new KeyNotFoundException($"Signature '{key}' is missing from profile '{Name}' in offsets.json");
}

/// <summary>All non-null fields must match. A profile with no fields set never matches.</summary>
public sealed class ProfileMatch
{
    public string? SteamBuildId { get; set; }
    public string? GameAssemblyFingerprint { get; set; }

    [JsonIgnore]
    public bool IsEmpty => SteamBuildId == null && GameAssemblyFingerprint == null;

    public bool Matches(GameVersionInfo v) =>
        !IsEmpty &&
        (SteamBuildId == null || SteamBuildId == v.SteamBuildId) &&
        (GameAssemblyFingerprint == null || GameAssemblyFingerprint.Equals(v.GameAssemblyFingerprint, StringComparison.OrdinalIgnoreCase));
}

public static class OffsetsConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "offsets.json");

    /// <summary>Loads offsets.json. Throws a clear InvalidOperationException if it is missing or malformed.</summary>
    public static OffsetsFile Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            throw new InvalidOperationException($"Config file not found: {path}");
        try
        {
            var file = JsonSerializer.Deserialize<OffsetsFile>(File.ReadAllText(path), JsonOptions)
                       ?? throw new InvalidOperationException("offsets.json is empty");
            Log.Info($"Loaded {path}: schema v{file.SchemaVersion}, {file.Profiles.Count} profile(s)");
            MergeUpdate(file);
            return file;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"offsets.json is not valid JSON (line {ex.LineNumber}): {ex.Message}", ex);
        }
    }

    /// <summary>
    /// A newer offsets file downloaded from the project's GitHub (after an FM patch). Its profiles are laid over
    /// the bundled ones: same name = replaced, new name = added. Null/missing = only the bundled file is used.
    /// </summary>
    public static string? UpdatePath { get; set; }

    private static void MergeUpdate(OffsetsFile file)
    {
        if (UpdatePath == null || !File.Exists(UpdatePath)) return;
        try
        {
            var update = Parse(File.ReadAllText(UpdatePath));
            if (update.SchemaVersion != file.SchemaVersion)
            {
                Log.Warn($"Downloaded offsets use schema v{update.SchemaVersion}, this version understands v{file.SchemaVersion}: ignored");
                return;
            }
            foreach (var p in update.Profiles)
            {
                int i = file.Profiles.FindIndex(x => x.Name == p.Name);
                if (i >= 0) file.Profiles[i] = p; else file.Profiles.Add(p);
            }
            Log.Info($"Merged downloaded offsets ({update.Profiles.Count} profile(s)) from {UpdatePath}");
        }
        catch (Exception ex) { Log.Warn($"Downloaded offsets ignored: {ex.Message}"); }
    }

    /// <summary>Reads offsets JSON; throws if it is not a usable offsets file.</summary>
    public static OffsetsFile Parse(string json)
    {
        var f = JsonSerializer.Deserialize<OffsetsFile>(json, JsonOptions) ?? throw new InvalidOperationException("empty");
        if (f.Profiles.Count == 0) throw new InvalidOperationException("no profiles");
        return f;
    }

    public static GameProfile? FindProfile(OffsetsFile file, GameVersionInfo version) =>
        file.Profiles.FirstOrDefault(p => p.Match.Matches(version));

    /// <summary>A ready-to-paste JSON snippet for a new profile matching this exact build.</summary>
    public static string SuggestProfileJson(GameVersionInfo v)
    {
        var p = new GameProfile
        {
            Name = $"FM27 Steam build {v.SteamBuildId ?? "?"}",
            GameVersion = "FILL IN (shown in FM main menu)",
            Verified = false,
            Match = new ProfileMatch { SteamBuildId = v.SteamBuildId, GameAssemblyFingerprint = v.GameAssemblyFingerprint }
        };
        return JsonSerializer.Serialize(p, JsonOptions);
    }
}
