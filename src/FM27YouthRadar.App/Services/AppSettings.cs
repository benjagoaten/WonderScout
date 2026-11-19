using System.IO;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>Your choices in the Indstillinger page, saved to %APPDATA%\FM27YouthRadar\settings.json.</summary>
public sealed class AppSettings
{
    public string CurrencyNation { get; set; } = "DEN";
    public string IntakeMaxAge { get; set; } = "17";
    public string GraphicsFolder { get; set; } = GraphicsLibrary.DefaultRoot;

    // Notifications and auto-scan (Milestone 5)
    public string AutoScanMinutes { get; set; } = "5";
    public bool NotifyWonderkids { get; set; } = true;
    public bool NotifyHiddenGems { get; set; } = true;
    public bool WindowsNotifications { get; set; } = true;

    /// <summary>FM's own shortlist folder, where "Eksportér til FM" puts the files.</summary>
    public string FmShortlistFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sports Interactive", "Football Manager 27", "shortlists");

    // Talent score weights (see Core/Analysis/TalentScore.cs)
    public double WeightPotential { get; set; } = 45;
    public double WeightAheadOfAge { get; set; } = 15;
    public double WeightMentality { get; set; } = 15;
    public double WeightKeyAttributes { get; set; } = 15;
    public double WeightPhysical { get; set; } = 10;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FM27YouthRadar", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception ex) { Log.Warn($"Settings unreadable, using defaults: {ex.Message}"); }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Warn($"Could not save settings: {ex.Message}"); }
    }
}
