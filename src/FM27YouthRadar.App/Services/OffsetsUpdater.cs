using System.IO;
using System.Net.Http;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// After an FM patch the memory layout can change. Instead of waiting for a new app version, the app fetches the
/// newest config/offsets.json from GitHub at start-up and keeps it in %LOCALAPPDATA%\FM27YouthRadar.
/// The bundled file is always the fallback, so the app works offline and a bad download can't break it.
/// </summary>
public static class OffsetsUpdater
{
    public static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FM27YouthRadar", "offsets.update.json");

    /// <summary>Use the last downloaded file (if any) from now on, then try to fetch a newer one (max a few seconds).</summary>
    public static async Task RefreshAsync(TimeSpan timeout)
    {
        OffsetsConfig.UpdatePath = CachePath;
        if (!AppInfo.HasRepo) return;
        try
        {
            using var http = new HttpClient { Timeout = timeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FM27YouthRadar");
            string json = await http.GetStringAsync(AppInfo.RemoteOffsetsUrl);
            OffsetsConfig.Parse(json);                       // only keep it if it really is an offsets file
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            await File.WriteAllTextAsync(CachePath + ".tmp", json);
            File.Move(CachePath + ".tmp", CachePath, overwrite: true);
            Log.Info("Offsets: fetched the newest offsets.json from GitHub");
        }
        catch (Exception ex) { Log.Info($"Offsets: no download ({ex.GetType().Name}); using the saved/bundled file"); }
    }
}
