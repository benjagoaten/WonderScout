using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Logging;
using Velopack;
using Velopack.Sources;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// Automatic updates, like Discord: looks for a newer release on GitHub, downloads it in the background
/// (only the changed parts when possible) and lets you restart into the new version.
/// Only works for the installed app (Setup.exe); a copy run straight from a build folder just says so.
/// </summary>
public sealed class Updater
{
    private UpdateManager? _manager;
    private UpdateInfo? _ready;

    /// <summary>"Du har den nyeste version", "Version 1.2.0 er klar" ...</summary>
    public string Status { get; private set; } = "";
    public string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();
    public bool IsInstalled => Manager?.IsInstalled == true;

    private UpdateManager? Manager
    {
        get
        {
            if (_manager != null || !AppInfo.HasRepo) return _manager;
            try { _manager = new UpdateManager(new GithubSource(AppInfo.RepoUrl, null, false)); }
            catch (Exception ex) { Log.Warn($"Updater: {ex.Message}"); }
            return _manager;
        }
    }

    /// <summary>Checks GitHub and downloads a newer version if there is one. Returns true when one is ready.</summary>
    public async Task<bool> CheckAsync()
    {
        if (!AppInfo.HasRepo) { Status = L.T("Automatiske opdateringer er ikke sat op endnu."); return false; }
        if (Manager is not { } m) { Status = L.T("Kunne ikke starte opdateringer."); return false; }
        if (!m.IsInstalled) { Status = L.T("Opdateringer virker kun i den installerede app (Setup.exe)."); return false; }
        if (_ready != null) return true;
        try
        {
            var info = await m.CheckForUpdatesAsync();
            if (info == null) { Status = L.T("Du har den nyeste version."); return false; }
            Status = L.F("Henter version {0} …", info.TargetFullRelease.Version);
            await m.DownloadUpdatesAsync(info);
            _ready = info;
            Status = L.F("Version {0} er klar. Genstart for at bruge den.", info.TargetFullRelease.Version);
            Log.Info($"Updater: version {info.TargetFullRelease.Version} downloaded");
            return true;
        }
        catch (Exception ex)
        {
            Status = L.T("Kunne ikke søge efter opdateringer (er du på nettet?).");
            Log.Warn($"Updater: check failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Closes the app, installs the downloaded version and starts it again.</summary>
    public void RestartIntoUpdate()
    {
        if (_ready == null || Manager == null) return;
        Log.Info($"Updater: restarting into {_ready.TargetFullRelease.Version}");
        Manager.ApplyUpdatesAndRestart(_ready.TargetFullRelease);
    }
}
