using System.IO;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>Your choices in the Indstillinger page, saved to %APPDATA%\FM27YouthRadar\settings.json.</summary>
public sealed class AppSettings
{
    public string CurrencyNation { get; set; } = "DEN";
    /// <summary>
    /// App language (Core/Localization/L.cs): en, da, es, pt, de, fr, it, tr, zh, ru. English on a fresh install;
    /// the welcome guide's first step lets the user pick another.
    /// </summary>
    public string? Language { get; set; }
    public string IntakeMaxAge { get; set; } = "17";
    public string GraphicsFolder { get; set; } = GraphicsLibrary.DefaultRoot;

    // Notifications and auto-scan (Milestone 5)
    public string AutoScanMinutes { get; set; } = "5";
    public bool NotifyWonderkids { get; set; } = true;
    public bool NotifyHiddenGems { get; set; } = true;
    public bool WindowsNotifications { get; set; } = true;
    /// <summary>Show "Playing WonderScout" with club, season and date on the user's Discord profile.</summary>
    public bool DiscordPresence { get; set; } = true;
    /// <summary>True once the welcome guide has been seen (closed, skipped or finished).</summary>
    public bool WelcomeDone { get; set; }
    /// <summary>The app version whose patch notes were last shown ("What's new" appears once after each update).</summary>
    public string? LastSeenVersion { get; set; }

    /// <summary>FM's own shortlist folder, where "Eksportér til FM" puts the files.</summary>
    public string FmShortlistFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sports Interactive", "Football Manager 27", "shortlists");

    /// <summary>The club you manage (FM club ID), for the "Min klub" theme.</summary>
    public int? MyClubUid { get; set; }

    /// <summary>Theme key: "club" (colours of MyClubUid, the standard) or one of ThemeManager.Presets.</summary>
    public string Theme { get; set; } = "club";
    /// <summary>The last colours used (#RRGGBB), so the app starts in them before the club logo is loaded.</summary>
    public string? ThemeAccent { get; set; }
    public string? ThemeAccent2 { get; set; }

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
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
                s.Language ??= "da";   // settings from before languages existed: the app was Danish
                return s;
            }
        }
        catch (Exception ex) { Log.Warn($"Settings unreadable, using defaults: {ex.Message}"); }
        return new AppSettings { Language = "en" };
    }

    /// <summary>Screenshot mode: never write the user's settings.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public static bool ReadOnly { get; set; }

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Warn($"Could not save settings: {ex.Message}"); }
    }
}
