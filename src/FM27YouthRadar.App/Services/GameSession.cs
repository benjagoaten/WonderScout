using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.App.Services;

/// <summary>Why a scan found nothing: the normal waiting states (shown as steps) or a real problem.</summary>
public enum ScanProblem { None, NotRunning, Starting, NoSave, Error }

public sealed record ScanOutcome(bool Success, string Message, ScanResult? Result, GameVersionInfo? Version, bool AutoApproved = false,
                                 ScanProblem Problem = ScanProblem.None);

/// <summary>
/// Owns the (read-only) connection to the game. Re-attaches automatically if FM was restarted.
/// Scan() runs on a background thread so the window stays responsive.
/// </summary>
public sealed class GameSession : IDisposable
{
    private OffsetsFile? _config;
    private GameProcess? _game;
    private PlayerReader? _reader;
    private GameVersionInfo? _version;
    private bool _autoApproved; // an older profile that passed LayoutCheck on this (unknown) build

    public ScanOutcome Scan()
    {
        try
        {
            _config ??= OffsetsConfig.Load();

            if (_game == null || !_game.IsAlive)
            {
                Disconnect();
                var attach = GameProcess.TryAttach(_config.ProcessNames, _config.WindowTitleContains);
                if (!attach.Success)
                    return Fail(L.T("FM27 kører ikke. Start spillet, indlæs dit spil og tryk Scan nu."), ScanProblem.NotRunning);
                _game = attach.Process!;
                _version = GameVersionDetector.Detect(_game);

                var profile = OffsetsConfig.FindProfile(_config, _version);
                if (profile != null) _reader = new PlayerReader(_game, profile);
            }

            if (_reader == null) return TryKnownProfiles();

            var result = _reader.ScanAll();
            if (_autoApproved && LayoutCheck.Run(result) is { Count: > 0 } problems)
            {
                Log.Warn("Auto-approved profile no longer passes: " + string.Join("; ", problems));
                _reader = null;
                _autoApproved = false;
                return Fail(UnknownBuildMessage);
            }
            return new ScanOutcome(true, "OK", result, _version, _autoApproved);
        }
        catch (NoPlayersException)
        {
            return Fail(L.T("Fandt ingen spillere. Indlæs dit spil i FM27 og tryk Scan nu."), ScanProblem.NoSave);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("is not loaded"))
        {
            // FM is still starting (its game module isn't loaded yet): attach again on the next try
            Log.Info("FM27 is still starting: " + ex.Message);
            Disconnect();
            return Fail(L.T("FM27 starter op …"), ScanProblem.Starting);
        }
        catch (LayoutMismatchException ex)
        {
            Log.Error("Layout mismatch: " + ex.Message);
            return Fail(L.T("Spillets hukommelse passer ikke med offsets.json (sikkert en opdatering). Der vises intet for ikke at vise forkerte data. Detaljer i log.txt."));
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("offsets.json") || ex.Message.Contains("Config"))
        {
            Log.Error(ex.Message);
            return Fail(L.T("offsets.json mangler eller er ugyldig. Detaljer i log.txt."));
        }
        catch (Exception ex)
        {
            Log.Error("Scan failed", ex);
            Disconnect();
            return Fail(L.T("Uventet fejl under scanning. Detaljer i log.txt."));
        }
    }

    /// <summary>
    /// Unknown build (FM was patched): try the profiles we know, newest first. One is only used if LayoutCheck
    /// proves that every field still fits; otherwise nothing is shown.
    /// </summary>
    private ScanOutcome TryKnownProfiles()
    {
        foreach (var p in _config!.Profiles.Where(p => p.Verified).Reverse())
        {
            try
            {
                var reader = new PlayerReader(_game!, p);
                var result = reader.ScanAll();
                var problems = LayoutCheck.Run(result);
                if (problems.Count == 0)
                {
                    Log.Info($"Build {_version?.SteamBuildId} is unknown; profile '{p.Name}' passed every layout check and is used");
                    _reader = reader;
                    _autoApproved = true;
                    return new ScanOutcome(true, "OK", result, _version, true);
                }
                Log.Warn($"Build {_version?.SteamBuildId} is unknown; profile '{p.Name}' rejected: {string.Join("; ", problems)}");
            }
            catch (NoPlayersException) { throw; } // no save loaded: says nothing about the layout, try again next scan
            catch (LayoutMismatchException ex) { Log.Warn($"Profile '{p.Name}' rejected on build {_version?.SteamBuildId}: {ex.Message}"); }
        }
        return Fail(UnknownBuildMessage);
    }

    private string UnknownBuildMessage =>
        L.F("FM27 er blevet opdateret (Steam build {0}), og spillets data er flyttet.", _version?.SteamBuildId ?? "?") + " " +
        L.T("Appen viser ingenting for ikke at vise forkerte tal. Den skal tilpasses den nye version.");

    private ScanOutcome Fail(string message, ScanProblem problem = ScanProblem.Error) => new(false, message, null, _version, false, problem);

    /// <summary>Cheap check (no attach): is an FM27 process there at all? Used while waiting for the game.</summary>
    public bool IsGameRunning()
    {
        try
        {
            _config ??= OffsetsConfig.Load();
            foreach (var name in _config.ProcessNames)
            {
                var found = System.Diagnostics.Process.GetProcessesByName(name);
                foreach (var p in found) p.Dispose();
                if (found.Length > 0) return true;
            }
            return false;
        }
        catch { return false; }
    }

    private void Disconnect()
    {
        _reader = null;
        _autoApproved = false;
        _game?.Dispose();
        _game = null;
    }

    public void Dispose() => Disconnect();
}
