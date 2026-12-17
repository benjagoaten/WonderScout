using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// Before the first players: the app waits for FM27 by itself. Every few seconds it looks for the game; when it
/// runs, it tries a quiet scan (every 8 s) until a save is loaded. The start card on Spillere / Ungdomsindtag shows
/// the steps (start FM27, load your save, done) and where we are.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>A player by name (screenshot mode).</summary>
    public PlayerRow? FindPlayer(string name) =>
        _allRows.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? _allRows.FirstOrDefault(r => r.Name.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A scan has found players.</summary>
    public bool HasData => _allRows.Count > 0;
    public bool ShowEmptyState => !HasData;

    private bool _fmRunning;
    /// <summary>The FM27 process is there (step 1 done).</summary>
    public bool FmRunning { get => _fmRunning; private set => Set(ref _fmRunning, value); }

    private ScanProblem _gameState = ScanProblem.NotRunning;
    private string _gameError = "";

    /// <summary>The status line on the start card.</summary>
    public string WaitingText => _quietScanning ? L.T("Leder efter spillere …") : _gameState switch
    {
        ScanProblem.NotRunning => L.T("Venter på Football Manager 27 …"),
        ScanProblem.Starting => L.T("FM27 starter op …"),
        ScanProblem.NoSave => L.T("FM27 kører. Venter på, at du indlæser dit save …"),
        ScanProblem.Error => _gameError,
        _ => L.T("Leder efter spillere …"),
    };
    public bool WaitingIsError => _gameState == ScanProblem.Error && !_quietScanning;

    private void SetGameState(ScanOutcome outcome)
    {
        _gameState = outcome.Success ? ScanProblem.None : outcome.Problem;
        _gameError = outcome.Problem == ScanProblem.Error ? outcome.Message : "";
        FmRunning = outcome.Success || outcome.Problem != ScanProblem.NotRunning;
        OnPropertyChanged(nameof(WaitingText));
        OnPropertyChanged(nameof(WaitingIsError));
    }

    private readonly System.Windows.Threading.DispatcherTimer _waitTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private DateTime _lastQuietScan = DateTime.MinValue;
    private bool _quietScanning;

    private void StartWaitingForGame()
    {
        _waitTimer.Tick += async (_, _) =>
        {
            if (HasData || IsBusy || _scanning) return;
            bool running = await Task.Run(_session.IsGameRunning);
            if (!running)
            {
                if (_gameState != ScanProblem.NotRunning || FmRunning)
                    SetGameState(new ScanOutcome(false, "", null, null, false, ScanProblem.NotRunning));
                return;
            }
            FmRunning = true;
            // a real problem (unknown FM version...) won't fix itself every 8 s: then only the Scan button tries again
            if (_gameState == ScanProblem.Error) return;
            if (DateTime.Now - _lastQuietScan < TimeSpan.FromSeconds(8)) return;
            _lastQuietScan = DateTime.Now;
            _quietScanning = true;
            OnPropertyChanged(nameof(WaitingText));
            try { await ScanAsync(quiet: true); }
            finally
            {
                _quietScanning = false;
                OnPropertyChanged(nameof(WaitingText));
                OnPropertyChanged(nameof(WaitingIsError));
            }
        };
        _waitTimer.Start();
    }
}
