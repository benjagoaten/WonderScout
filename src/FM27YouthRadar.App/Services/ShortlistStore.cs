using System.IO;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>One saved shortlist: a name and the players on it (by their FM unique ID).</summary>
public sealed class ShortlistData
{
    public string Name { get; set; } = "";
    public List<ShortlistEntry> Players { get; set; } = new();
}

/// <summary>
/// A player on a shortlist. Only the UID is needed to find the player again; the name and club are kept
/// so the list can still say who it was if the player isn't in the current scan (FM closed, other save, retired).
/// </summary>
public sealed class ShortlistEntry
{
    public int Uid { get; set; }
    public string Name { get; set; } = "";
    public string Club { get; set; } = "";
    public DateTime Added { get; set; } = DateTime.Now;
}

/// <summary>Loads/saves all shortlists in %APPDATA%\FM27YouthRadar\shortlists.json (a few KB at most).</summary>
public static class ShortlistStore
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FM27YouthRadar", "shortlists.json");

    public static List<ShortlistData> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<List<ShortlistData>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) { Log.Warn($"Shortlists unreadable, starting empty: {ex.Message}"); }
        return new();
    }

    public static void Save(IEnumerable<ShortlistData> lists)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            // Write to a temp file first and then swap it in, so a crash mid-save can never leave a broken file.
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(lists.ToList(), new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Warn($"Could not save shortlists: {ex.Message}"); }
    }
}
