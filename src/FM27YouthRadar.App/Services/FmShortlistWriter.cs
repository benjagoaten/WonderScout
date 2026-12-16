using System.IO;
using FM27YouthRadar.Core.Export;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// Saves one of the app's shortlists as an FM27 shortlist file (.fmf) in FM's shortlists folder.
/// The file format itself lives in Core/Export/FmShortlistFile.cs.
/// </summary>
public static class FmShortlistWriter
{
    public static bool IsSupported => true;

    /// <summary>
    /// The version number inside the list part of the file. 1 until a test in FM27 confirms which value FM
    /// wants (see the "Youth Radar test v1/v2/v3" files); then this is the only line to change.
    /// </summary>
    public static ushort SlfVersion { get; set; } = FmShortlistFile.DefaultSlfVersion;

    public static string FileName(string listName)
    {
        var bad = Path.GetInvalidFileNameChars();
        var safe = new string(listName.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return (safe.Length == 0 ? "WonderScout" : safe) + ".fmf";
    }

    public static void Write(string path, string listName, IReadOnlyList<ShortlistEntry> players)
    {
        var bytes = FmShortlistFile.Build(listName, players.Select(p => p.Uid).ToList(), SlfVersion);
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}
