using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.App.Services;

public sealed record ScanOutcome(bool Success, string Message, ScanResult? Result, GameVersionInfo? Version);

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
                    return Fail("FM27 kører ikke. Start spillet, indlæs dit spil og tryk Scan nu.");
                _game = attach.Process!;
                _version = GameVersionDetector.Detect(_game);

                var profile = OffsetsConfig.FindProfile(_config, _version);
                if (profile == null)
                {
                    Disconnect();
                    return Fail($"Denne version af FM27 (Steam build {_version?.SteamBuildId ?? "?"}) er ikke kendt endnu. " +
                                "Spillet er sikkert blevet opdateret. Se docs/LOCATING.md.");
                }
                _reader = new PlayerReader(_game, profile);
            }

            var result = _reader!.ScanAll();
            return new ScanOutcome(true, "OK", result, _version);
        }
        catch (LayoutMismatchException ex)
        {
            Log.Error("Layout mismatch: " + ex.Message);
            return Fail("Spillets hukommelse passer ikke med offsets.json (sikkert en opdatering). Der vises intet for ikke at vise forkerte data. Detaljer i log.txt.");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("offsets.json") || ex.Message.Contains("Config"))
        {
            Log.Error(ex.Message);
            return Fail("offsets.json mangler eller er ugyldig. Detaljer i log.txt.");
        }
        catch (Exception ex)
        {
            Log.Error("Scan failed", ex);
            Disconnect();
            return Fail("Uventet fejl under scanning. Detaljer i log.txt.");
        }
    }

    private ScanOutcome Fail(string message) => new(false, message, null, _version);

    private void Disconnect()
    {
        _reader = null;
        _game?.Dispose();
        _game = null;
    }

    public void Dispose() => Disconnect();
}
