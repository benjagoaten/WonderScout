using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.App.Services;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>App updates: checked at start-up and every few hours; a new version downloads in the background
/// and a small "Genstart" button appears in the sidebar.</summary>
public sealed partial class MainViewModel
{
    private readonly Updater _updater = new();
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(3) };

    public string AppVersionText => $"Version {AppInfo.Version}";

    private string _updateStatus = "";
    public string UpdateStatus { get => _updateStatus; private set => Set(ref _updateStatus, value); }

    private bool _updateReady;
    public bool UpdateReady { get => _updateReady; private set => Set(ref _updateReady, value); }

    public string UpdateReadyText => L.F("Version {0} er klar", _updater.ReadyVersion);

    private bool _checkingUpdates;

    public async Task CheckForUpdatesAsync()
    {
        if (_checkingUpdates) return;
        _checkingUpdates = true;
        UpdateStatus = L.T("Søger efter opdateringer …");
        try
        {
            bool ready = await _updater.CheckAsync();
            UpdateStatus = _updater.Status;
            if (ready && !UpdateReady)
            {
                UpdateReady = true;
                OnPropertyChanged(nameof(UpdateReadyText));
                AddToast(new ToastItem(L.T("Opdatering klar"), L.F("Version {0} er hentet. Tryk Genstart i menuen for at bruge den.", _updater.ReadyVersion), null, false));
            }
        }
        finally { _checkingUpdates = false; }
    }

    /// <summary>Starts the regular update checks (called once the window is up).</summary>
    public void StartUpdateChecks()
    {
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync();
        _updateTimer.Start();
        _ = CheckForUpdatesAsync();
    }

    public RelayCommand CheckUpdatesCommand => _checkUpdates ??= new RelayCommand(CheckForUpdatesAsync);
    private RelayCommand? _checkUpdates;

    public RelayCommand RestartToUpdateCommand => _restartUpdate ??= new RelayCommand(() => _updater.RestartIntoUpdate());
    private RelayCommand? _restartUpdate;
}
