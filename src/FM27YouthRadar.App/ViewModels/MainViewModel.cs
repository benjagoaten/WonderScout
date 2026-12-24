using FM27YouthRadar.Core.Localization;
using System.Globalization;
using System.Windows;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.Export;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Models;
using FM27YouthRadar.Core.Reading;
using FM27YouthRadar.Core.Signatures;
using Microsoft.Win32;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// Everything the main window shows. The window (MainWindow.xaml) only "binds" to these properties;
/// there is no UI logic in the window itself. This pattern is called MVVM.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private readonly GameSession _session = new();
    private readonly AppSettings _settings = AppSettings.Load();
    private ScanResult? _lastResult;
    private List<PlayerRow> _allRows = new();
    private Currency? _currency;

    public MainViewModel()
    {
        _currencyNation = _settings.CurrencyNation;
        HookLanguage();
        HookClubPage();
        HookDiscord();
        BuildCurrencyChoices();   // the common currencies until the first scan
        _intakeMaxAge = _settings.IntakeMaxAge;
        _graphicsFolder = _settings.GraphicsFolder;

        ScanCommand = new RelayCommand(() => ScanAsync());
        ExportCsvCommand = new RelayCommand(ExportCsv, () => Players.Count > 0);
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        ReloadGraphicsCommand = new RelayCommand(() => LoadGraphicsAsync(force: true));
        ClosePlayerCommand = new RelayCommand(() => SelectedPlayer = null);
        _attrSearchGroups = BuildAttrSearch();
        OpenAttrSearchCommand = new RelayCommand(() => { UpdateAttrMatchCount(); IsAttrSearchOpen = true; });
        ApplyAttrSearchCommand = new RelayCommand(CloseAttrSearch);
        ClearAttrSearchCommand = new RelayCommand(() =>
        {
            _batchingAttrs = true;
            foreach (var item in AllAttrItems) item.Min = 0;
            _batchingAttrs = false;
            AttrSearchChanged();
        });
        RemoveAttrConditionCommand = new ParamCommand(o =>
        {
            if (o is AttrSearchItem item) { item.Min = 0; ApplyFilters(); }
        });

        _autoScan.Tick += async (_, _) => { if (!IsBusy) await ScanAsync(); };
        SetupAutoScan();
        StartWaitingForGame();
        InitShortlists();
    }

    // ------------------------------------------------------------------ notifications + auto-scan

    /// <summary>Notification cards in the bottom-right corner.</summary>
    public System.Collections.ObjectModel.ObservableCollection<ToastItem> Toasts { get; } = new();

    /// <summary>Raised for each discovery so the window can show a Windows notification when it isn't active.</summary>
    public event Action<string, string, PlayerRow?>? Discovery;

    // UIDs that were wonderkids / hidden gems at the previous scan; null until the first scan (= baseline).
    private HashSet<int>? _knownWonderkids, _knownGems;

    public ParamCommand DismissToastCommand => _dismissToast ??= new ParamCommand(o => { if (o is ToastItem t) Toasts.Remove(t); });
    private ParamCommand? _dismissToast;

    public ParamCommand OpenToastCommand => _openToast ??= new ParamCommand(o =>
    {
        if (o is not ToastItem t) return;
        Toasts.Remove(t);
        if (t.Player != null) SelectedPlayer = _allRows.FirstOrDefault(r => r.Uid == t.Player.Uid) ?? t.Player;
    });
    private ParamCommand? _openToast;

    /// <summary>
    /// Compares this scan's wonderkids and hidden gems with the previous scan (in memory only) and announces
    /// the new ones. The first scan only sets the baseline, so starting the app doesn't flood you.
    /// </summary>
    private void DetectDiscoveries(bool announce)
    {
        var wonder = _allRows.Where(r => r.IsWonderkid).ToList();
        var gems = _allRows.Where(r => r.IsHiddenGem).ToList();
        if (announce && _knownWonderkids != null && _knownGems != null)
        {
            var newWonder = NotifyWonderkids ? wonder.Where(r => !_knownWonderkids.Contains(r.Uid)).ToList() : new();
            var newGems = NotifyHiddenGems ? gems.Where(r => !_knownGems.Contains(r.Uid) && !newWonder.Contains(r)).ToList() : new();
            Announce(newWonder, true);
            Announce(newGems, false);
        }
        _knownWonderkids = wonder.Select(r => r.Uid).ToHashSet();
        _knownGems = gems.Select(r => r.Uid).ToHashSet();
    }

    private void Announce(List<PlayerRow> rows, bool wonderkids)
    {
        if (rows.Count == 0) return;
        if (rows.Count > 5)
        {
            // Probably a big youth intake day or another save: one summary instead of many cards.
            var best = rows.OrderByDescending(r => r.Score).First();
            string title = wonderkids ? L.F("{0} nye wonderkids", rows.Count) : L.F("{0} nye skjulte perler", rows.Count);
            string text = L.F("Bedst: {0}, {1}, {2} · score {3}", best.Name, best.AgeText, best.ClubName, best.ScoreText);
            AddToast(new ToastItem(title, text, best, wonderkids));
            Discovery?.Invoke(title, text, best);
            return;
        }
        foreach (var r in rows.OrderByDescending(r => r.Score))
        {
            string title = wonderkids ? L.T("Ny wonderkid fundet") : L.T("Ny skjult perle fundet");
            string text = L.F("{0}, {1}, {2} · {3} · score {4}", r.Name, r.AgeText, r.NationName, r.ClubName, r.ScoreText);
            AddToast(new ToastItem(title, text, r, wonderkids));
            Discovery?.Invoke(title, text, r);
        }
        Log.Info($"Announced {rows.Count} new {(wonderkids ? "wonderkid" : "hidden gem")}(s)");
    }

    private void AddToast(ToastItem t)
    {
        Toasts.Insert(0, t);
        while (Toasts.Count > 4) Toasts.RemoveAt(Toasts.Count - 1);
        // disappear by themselves after 15 seconds
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => { timer.Stop(); Toasts.Remove(t); };
        timer.Start();
    }

    private readonly System.Windows.Threading.DispatcherTimer _autoScan = new();

    private void SetupAutoScan()
    {
        _autoScan.Stop();
        if (int.TryParse(_settings.AutoScanMinutes, out int min) && min > 0)
        {
            _autoScan.Interval = TimeSpan.FromMinutes(min);
            _autoScan.Start();
        }
        OnPropertyChanged(nameof(AutoScanText));
    }

    public string AutoScanText => int.TryParse(_settings.AutoScanMinutes, out int m) && m > 0
        ? (m == 1 ? L.T("Scanner automatisk hvert minut") : L.F("Scanner automatisk hvert {0}. minut", m)) : L.T("Automatisk scanning er slået fra");

    public string AutoScanMinutes
    {
        get => _settings.AutoScanMinutes;
        set { _settings.AutoScanMinutes = value; _settings.Save(); OnPropertyChanged(); SetupAutoScan(); }
    }
    public bool NotifyWonderkids
    {
        get => _settings.NotifyWonderkids;
        set { _settings.NotifyWonderkids = value; _settings.Save(); OnPropertyChanged(); }
    }
    public bool NotifyHiddenGems
    {
        get => _settings.NotifyHiddenGems;
        set { _settings.NotifyHiddenGems = value; _settings.Save(); OnPropertyChanged(); }
    }
    public bool WindowsNotifications
    {
        get => _settings.WindowsNotifications;
        set { _settings.WindowsNotifications = value; _settings.Save(); OnPropertyChanged(); }
    }

    // ------------------------------------------------------------------ attribute search window

    public RelayCommand OpenAttrSearchCommand { get; }
    public RelayCommand ApplyAttrSearchCommand { get; }
    public RelayCommand ClearAttrSearchCommand { get; }
    public ParamCommand RemoveAttrConditionCommand { get; }

    /// <summary>The columns of the search window: Teknisk, Mental, Fysisk (+ feet), Målmand, Skjulte.</summary>
    private IReadOnlyList<AttrSearchGroup> _attrSearchGroups;
    public IReadOnlyList<AttrSearchGroup> AttrSearchGroups { get => _attrSearchGroups; private set => Set(ref _attrSearchGroups, value); }
    private IEnumerable<AttrSearchItem> AllAttrItems => AttrSearchGroups.SelectMany(g => g.Items);

    /// <summary>The conditions in use (minimum above 0), shown as chips in the filter bar.</summary>
    public IReadOnlyList<AttrSearchItem> ActiveAttrConditions => AllAttrItems.Where(i => i.IsActive).ToList();
    public string AttrButtonText => ActiveAttrConditions.Count == 0 ? L.T("Attributter") : L.F("Attributter ({0})", ActiveAttrConditions.Count);

    private bool _isAttrSearchOpen;
    public bool IsAttrSearchOpen { get => _isAttrSearchOpen; set => Set(ref _isAttrSearchOpen, value); }

    private string _attrMatchText = "";
    /// <summary>Live count while you move the sliders, e.g. "312 spillere matcher".</summary>
    public string AttrMatchText { get => _attrMatchText; private set => Set(ref _attrMatchText, value); }

    private bool _batchingAttrs;

    private IReadOnlyList<AttrSearchGroup> BuildAttrSearch()
    {
        // the items keep their slider values when the language changes; only the order and titles are new
        var old = _attrSearchGroups?.SelectMany(g => g.Items).ToDictionary(i => i.Info.Attr) ?? new();
        var cmp = StringComparer.Create(L.Culture, false);
        AttrSearchGroup G(string title, params AttrGroup[] groups) => new(L.T(title), AttributeCatalog.All
            .Where(a => groups.Contains(a.Group))
            .OrderBy(a => a.Group).ThenBy(a => a.Name, cmp)
            .Select(a => old.TryGetValue(a.Attr, out var item) ? item : new AttrSearchItem(a, AttrSearchChanged)).ToList());
        return new[]
        {
            G("Teknisk", AttrGroup.Technical),
            G("Mental", AttrGroup.Mental),
            G("Fysisk", AttrGroup.Physical, AttrGroup.Foot),
            G("Målmand", AttrGroup.Goalkeeping),
            G("Skjulte", AttrGroup.Hidden),
        };
    }

    private void AttrSearchChanged()
    {
        if (_batchingAttrs) return;
        PresetEdited();
        OnPropertyChanged(nameof(ActiveAttrConditions));
        OnPropertyChanged(nameof(AttrButtonText));
        if (IsAttrSearchOpen) UpdateAttrMatchCount(); // the list itself updates when the window closes
    }

    /// <summary>Counts matches with all current filters (fast: no table refresh while sliding).</summary>
    private void UpdateAttrMatchCount()
    {
        int n = FilteredRows().Count();
        AttrMatchText = L.F("{0:N0} spillere matcher", n);
    }

    private void CloseAttrSearch()
    {
        IsAttrSearchOpen = false;
        ApplyFilters();
    }

    public RelayCommand ScanCommand { get; }
    public RelayCommand ExportCsvCommand { get; }
    public RelayCommand ResetFiltersCommand { get; }
    public RelayCommand ReloadGraphicsCommand { get; }
    public RelayCommand ClosePlayerCommand { get; }

    /// <summary>Called once when the window opens: load pictures and scan the game at the same time.</summary>
    public Task StartAsync() => Task.WhenAll(LoadGraphicsAsync(), ScanAsync());

    // ------------------------------------------------------------------ navigation

    private int _page;
    /// <summary>0 = Spillere, 1 = Ungdomsindtag, 2 = Indstillinger, 3 = Shortlists, 4 = Klub.</summary>
    public int Page
    {
        get => _page;
        set
        {
            if (!Set(ref _page, value)) return;
            SelectedPlayer = null;   // the profile panel belongs to the page it was opened from
            OnPropertyChanged(nameof(IsPlayersPage));
            OnPropertyChanged(nameof(IsIntakePage));
            OnPropertyChanged(nameof(IsSettingsPage));
       }
    }
    public bool IsPlayersPage { get => Page == 0; set { if (value) Page = 0; } }
    public bool IsIntakePage { get => Page == 1; set { if (value) Page = 1; } }
    public bool IsSettingsPage { get => Page == 2; set { if (value) Page = 2; } }

    // ------------------------------------------------------------------ status

    private bool _isConnected;
    public bool IsConnected { get => _isConnected; private set => Set(ref _isConnected, value); }

    private string _connectionText = L.T("Ikke forbundet");
    public string ConnectionText { get => _connectionText; private set => Set(ref _connectionText, value); }

    private string _gameDateText = "–";
    public string GameDateText { get => _gameDateText; private set => Set(ref _gameDateText, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private string _message = "";
    public string Message { get => _message; private set => Set(ref _message, value); }

    private string _scanInfo = L.T("Ikke scannet endnu");
    public string ScanInfo { get => _scanInfo; private set => Set(ref _scanInfo, value); }

    private string _buildText = "";
    public string BuildText { get => _buildText; private set => Set(ref _buildText, value); }

    // ------------------------------------------------------------------ player list + filters

    private string _search = "";
    public string Search { get => _search; set { if (Set(ref _search, value)) ApplyFilters(); } }

    private string _nation = "";
    public string Nation { get => _nation; set { if (Set(ref _nation, value)) ApplyFilters(); } }

    private string _minAge = "";
    public string MinAge { get => _minAge; set { if (Set(ref _minAge, value)) ApplyFilters(); } }

    private string _maxAge = "";
    public string MaxAge { get => _maxAge; set { if (Set(ref _maxAge, value)) ApplyFilters(); } }

    private string _minPa = "";
    public string MinPa { get => _minPa; set { if (Set(ref _minPa, value)) ApplyFilters(); } }

    private string _maxValue = "";
    /// <summary>In millions of the shown currency, e.g. "50" or "2,5".</summary>
    public string MaxValue { get => _maxValue; set { if (Set(ref _maxValue, value)) ApplyFilters(); } }

    private bool _onlyGenerated;
    public bool OnlyGenerated { get => _onlyGenerated; set { if (Set(ref _onlyGenerated, value)) ApplyFilters(); } }

    private bool _onlyWonderkids;
    /// <summary>Only players aged 19 or less with talent score 75+.</summary>
    public bool OnlyWonderkids { get => _onlyWonderkids; set { if (Set(ref _onlyWonderkids, value)) ApplyFilters(); } }

    private bool _onlyHiddenGems;
    /// <summary>Only players aged 21 or less, score 67+, at a small club (reputation under 5000).</summary>
    public bool OnlyHiddenGems { get => _onlyHiddenGems; set { if (Set(ref _onlyHiddenGems, value)) ApplyFilters(); } }

    /// <summary>
    /// A class, not a record: after a language change the new list's items must count as new, otherwise the
    /// dropdown keeps showing the old item's text.
    /// </summary>
    public sealed class PosChoice(PosGroup group)
    {
        public PosGroup Group { get; } = group;
        public string Label => PositionGroups.Label(Group);
        public override string ToString() => Label;
    }
    private IReadOnlyList<PosChoice> _positionChoices = NewPositionChoices();
    /// <summary>The position filter's choices (rebuilt when the language changes, so the texts follow).</summary>
    public IReadOnlyList<PosChoice> PositionChoices { get => _positionChoices; private set => Set(ref _positionChoices, value); }
    private static IReadOnlyList<PosChoice> NewPositionChoices() => Enum.GetValues<PosGroup>().Select(g => new PosChoice(g)).ToList();

    private PosChoice? _position;
    public PosChoice Position
    {
        get => _position ??= PositionChoices[0];
        // null comes from the dropdown while its list is swapped (language change): keep the choice
        set { if (value != null && Set(ref _position, value)) ApplyFilters(); }
    }

    private IReadOnlyList<PlayerRow> _players = Array.Empty<PlayerRow>();
    public IReadOnlyList<PlayerRow> Players { get => _players; private set => Set(ref _players, value); }

    private string _countText = "";
    public string CountText { get => _countText; private set => Set(ref _countText, value); }

    private PlayerRow? _selectedPlayer;
    /// <summary>The player shown in the panel on the right (from any page).</summary>
    public PlayerRow? SelectedPlayer { get => _selectedPlayer; set => Set(ref _selectedPlayer, value); }

    // ------------------------------------------------------------------ Ungdomsindtag (by year group)

    // All young players the game created (newgens), at most IntakeMaxAge years old.
    private List<PlayerRow> _youth = new();
    private List<CohortNationRow> _allNationRows = new();

    private IReadOnlyList<CohortChoice> _cohorts = Array.Empty<CohortChoice>();
    /// <summary>The year groups to pick from, newest first (e.g. 2012 · 15–16 år).</summary>
    public IReadOnlyList<CohortChoice> Cohorts { get => _cohorts; private set => Set(ref _cohorts, value); }

    private CohortChoice? _selectedCohort;
    public CohortChoice? SelectedCohort
    {
        get => _selectedCohort;
        set { if (value != null && Set(ref _selectedCohort, value)) BuildCohort(); }
    }

    private IReadOnlyList<CohortNationRow> _nationRows = Array.Empty<CohortNationRow>();
    /// <summary>Nations in the chosen year group, strongest first (filtered by NationSearch).</summary>
    public IReadOnlyList<CohortNationRow> NationRows { get => _nationRows; private set => Set(ref _nationRows, value); }

    private string _nationSearch = "";
    public string NationSearch { get => _nationSearch; set { if (Set(ref _nationSearch, value)) ApplyNationSearch(); } }

    private CohortNationRow? _selectedNation;
    public CohortNationRow? SelectedNation
    {
        get => _selectedNation;
        set { if (value != null && Set(ref _selectedNation, value)) UpdateNationPlayers(); }
    }

    private bool _onlyStarsPlus = true;
    /// <summary>Show only stjerne-emner and better for the chosen nation (instead of all its players).</summary>
    public bool OnlyStarsPlus { get => _onlyStarsPlus; set { if (Set(ref _onlyStarsPlus, value)) UpdateNationPlayers(); } }

    private IReadOnlyList<PlayerRow> _nationPlayers = Array.Empty<PlayerRow>();
    public IReadOnlyList<PlayerRow> NationPlayers { get => _nationPlayers; private set => Set(ref _nationPlayers, value); }

    private string _nationPlayersNote = "";
    public string NationPlayersNote { get => _nationPlayersNote; private set => Set(ref _nationPlayersNote, value); }

    private IReadOnlyList<PlayerRow> _topTalents = Array.Empty<PlayerRow>();
    /// <summary>The 8 best players of the chosen year group, all nations (the cards at the top).</summary>
    public IReadOnlyList<PlayerRow> TopTalents { get => _topTalents; private set => Set(ref _topTalents, value); }

    private string _newTalentsText = "–";
    public string NewTalentsText { get => _newTalentsText; private set => Set(ref _newTalentsText, value); }

    private string _cohortCountLabel = L.T("Spillere i årgangen");
    public string CohortCountLabel { get => _cohortCountLabel; private set => Set(ref _cohortCountLabel, value); }

    private string _worldClassText = "–";
    public string WorldClassText { get => _worldClassText; private set => Set(ref _worldClassText, value); }

    private string _biggestTalentText = "–";
    public string BiggestTalentText { get => _biggestTalentText; private set => Set(ref _biggestTalentText, value); }

    /// <summary>The strongest nations of the chosen year group, for the HTML report.</summary>
    public IReadOnlyList<CohortNationRow> CohortRanking => _allNationRows;
    public string CohortTitle => SelectedCohort == null ? "" : L.F("årgang {0}", SelectedCohort.Year);

    // ------------------------------------------------------------------ settings

    private string _currencyNation;
    /// <summary>Nation whose currency values are shown in (DEN = kroner, ENG = pund...).</summary>
    public string CurrencyNation
    {
        get => _currencyNation;
        set
        {
            // the dropdown sends null while its list is swapped (after a scan): a currency is always chosen
            if (string.IsNullOrWhiteSpace(value)) { OnPropertyChanged(); return; }
            if (!Set(ref _currencyNation, value)) return;
            _settings.CurrencyNation = value;
            _settings.Save();
            RebuildRows();
        }
    }

    private string _intakeMaxAge;
    public string IntakeMaxAge
    {
        get => _intakeMaxAge;
        set
        {
            if (!Set(ref _intakeMaxAge, value)) return;
            _settings.IntakeMaxAge = value;
            _settings.Save();
            RebuildIntakes();
        }
    }

    private string _graphicsFolder;
    public string GraphicsFolder
    {
        get => _graphicsFolder;
        set
        {
            if (!Set(ref _graphicsFolder, value)) return;
            _settings.GraphicsFolder = value;
            _settings.Save();
        }
    }

    // ------------------------------------------------------------------ talent score weights

    private ScoreWeights CurrentWeights => new(_settings.WeightPotential, _settings.WeightAheadOfAge,
        _settings.WeightMentality, _settings.WeightKeyAttributes, _settings.WeightPhysical);

    /// <summary>Saves a changed weight and scores everyone again (takes a fraction of a second).</summary>
    private void SetWeight(Action<AppSettings> apply, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        apply(_settings);
        _settings.Save();
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(WeightSummary));
        RebuildRows();
        if (_lastResult != null) DetectDiscoveries(announce: false); // new weights: new baseline, no alerts
    }

    public double WeightPotential { get => _settings.WeightPotential; set => SetWeight(s => s.WeightPotential = value); }
    public double WeightAheadOfAge { get => _settings.WeightAheadOfAge; set => SetWeight(s => s.WeightAheadOfAge = value); }
    public double WeightMentality { get => _settings.WeightMentality; set => SetWeight(s => s.WeightMentality = value); }
    public double WeightKeyAttributes { get => _settings.WeightKeyAttributes; set => SetWeight(s => s.WeightKeyAttributes = value); }
    public double WeightPhysical { get => _settings.WeightPhysical; set => SetWeight(s => s.WeightPhysical = value); }

    /// <summary>"Potentiale 45 % · Foran sin alder 15 % · …" (shares of the total, whatever the slider numbers).</summary>
    public string WeightSummary
    {
        get
        {
            var w = CurrentWeights;
            double t = w.Total <= 0 ? 1 : w.Total;
            return L.F("Potentiale {0:P0} · Foran sin alder {1:P0} · Mentalitet {2:P0} · Nøgleattributter {3:P0} · Fysik {4:P0}",
                w.Potential / t, w.AheadOfAge / t, w.Mentality / t, w.KeyAttributes / t, w.Physical / t);
        }
    }

    public RelayCommand ResetWeightsCommand => _resetWeights ??= new RelayCommand(() =>
    {
        var d = ScoreWeights.Default;
        (_settings.WeightPotential, _settings.WeightAheadOfAge, _settings.WeightMentality, _settings.WeightKeyAttributes, _settings.WeightPhysical)
            = (d.Potential, d.AheadOfAge, d.Mentality, d.KeyAttributes, d.Physical);
        _settings.Save();
        foreach (var n in new[] { nameof(WeightPotential), nameof(WeightAheadOfAge), nameof(WeightMentality), nameof(WeightKeyAttributes), nameof(WeightPhysical), nameof(WeightSummary) })
            OnPropertyChanged(n);
        RebuildRows();
        if (_lastResult != null) DetectDiscoveries(announce: false);
    });
    private RelayCommand? _resetWeights;

    private string _graphicsStatus = L.T("Indlæser grafik…");
    public string GraphicsStatus { get => _graphicsStatus; private set => Set(ref _graphicsStatus, value); }

    public string LogPath => Log.FilePath;
    public string ConfigPath => OffsetsConfig.DefaultPath;

    // ------------------------------------------------------------------ actions

    private async Task LoadGraphicsAsync(bool force = false)
    {
        GraphicsStatus = L.T("Indlæser ansigter, logoer og flag…");
        var folder = GraphicsFolder;
        var lib = GraphicsLibrary.Current;
        await Task.Run(() => lib.Load(folder, force));
        _graphicsLoaded = true;
        GraphicsText();
        RebuildRows(); // new rows pick up the pictures
    }

    private bool _graphicsLoaded;
    private void GraphicsText()
    {
        if (!_graphicsLoaded) return;
        var lib = GraphicsLibrary.Current;
        GraphicsStatus = lib.Faces + lib.ClubLogos + lib.Flags == 0
            ? L.T("Ingen grafik fundet i mappen. Spillere vises med initialer.")
            : L.F("{0:N0} ansigter · {1:N0} klublogoer · {2:N0} flag", lib.Faces, lib.ClubLogos, lib.Flags);
    }

    private bool _scanning;

    /// <summary>
    /// One scan. quiet = the automatic tries while waiting for FM (no scan animation, no warning bar:
    /// the start card shows where we are instead).
    /// </summary>
    private async Task ScanAsync(bool quiet = false)
    {
        if (_scanning) return;   // one at a time (the game connection is not shared between threads)
        _scanning = true;
        ScanOutcome outcome;
        try
        {
            if (!quiet) IsBusy = true;
            var scan = Task.Run(_session.Scan); // background thread: the window keeps working
            await Task.WhenAll(scan, Task.Delay(quiet ? 0 : 700)); // let the scan animation show at least briefly
            outcome = scan.Result;
        }
        finally
        {
            IsBusy = false;
            _scanning = false;
        }
        SetGameState(outcome);

        if (!outcome.Success || outcome.Result == null)
        {
            IsConnected = false;
            ConnectionText = L.T("Ikke forbundet");
            // before the first players: only real problems go in the bar (the start card shows the waiting steps)
            Message = HasData || outcome.Problem == ScanProblem.Error ? outcome.Message : "";
            return;
        }

        var r = outcome.Result;
        _lastResult = r;
        _lastOutcome = outcome;
        _lastScanAt = DateTime.Now;
        IsConnected = true;
        ScanTexts();
        RebuildRows();
        BuildCurrencyChoices();
        DetectDiscoveries(announce: true); // new wonderkids / hidden gems since the previous scan
    }

    private ScanOutcome? _lastOutcome;
    private DateTime _lastScanAt;

    /// <summary>The texts about the last scan (also redone when the language changes).</summary>
    private void ScanTexts()
    {
        if (_lastOutcome is not { Result: { } r } outcome) return;
        ConnectionText = L.T("Forbundet til FM27");
        GameDateText = r.GameDate is DateOnly d ? d.ToString(L.T("d. MMMM yyyy"), L.Culture) : L.T("Ukendt dato");
        double secs = (r.HeapScanTime + r.ParseTime + r.LocateTime).TotalSeconds;
        ScanInfo = L.F("{0:N0} spillere · {1:0.0} sek. · kl. {2:HH:mm}", r.Players.Count, secs, _lastScanAt);
        BuildText = $"Build {outcome.Version?.SteamBuildId ?? "?"} · " + (outcome.AutoApproved ? L.T("ny FM-version, automatisk kontrolleret og godkendt") + " · " : "")
            + L.F("{0:N0} kvinder sorteret fra · kun læsning", r.WomenExcluded);
        Message = r.Warnings.Count > 0 ? string.Join("  ", r.Warnings) : "";
    }

    private void RebuildRows()
    {
        if (_lastResult == null) return;
        var selectedUid = SelectedPlayer?.Uid;
        _currency = _lastResult.Players.Select(p => p.Nation)
            .FirstOrDefault(n => n != null && string.Equals(n.Code, CurrencyNation?.Trim(), StringComparison.OrdinalIgnoreCase))?.Currency;
        // The scorer learns from all players what a normal CA is at each age, then scores everyone.
        var scorer = new TalentScorer(_lastResult.Players, CurrentWeights);
        var strength = ClubStrength.Compute(_lastResult.Players);
        _allRows = _lastResult.Players.AsParallel().AsOrdered()
            .Select(p => new PlayerRow(p, _currency, scorer.Score(p),
                p.Club != null && strength.TryGetValue(p.Club.Address, out var s) ? s : null)).ToList();
        ApplyFilters();
        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(ShowEmptyState));
        RebuildIntakes();
        SelectedPlayer = selectedUid is int uid ? _allRows.FirstOrDefault(r => r.Uid == uid) : null;
        RefreshShortlistPlayers();
        RestoreChecks();
        UpdateClubs();
        BuildClubPage();
    }

    private void ApplyFilters()
    {
        Players = FilteredRows().OrderByDescending(r => r.Score).ThenByDescending(r => r.PA).ToList();
        CountText = _allRows.Count == 0 ? "" : L.F("{0:N0} spillere", Players.Count);
        OnPropertyChanged(nameof(ActiveAttrConditions));
        OnPropertyChanged(nameof(AttrButtonText));
    }

    /// <summary>All filters combined (search, nation, age, PA, value, newgens, attribute minimums).</summary>
    private IEnumerable<PlayerRow> FilteredRows()
    {
        IEnumerable<PlayerRow> q = _allRows;
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var s = Search.Trim();
            // accent-insensitive: "angel hernandez" also finds "Ángel Hernández"
            q = q.Where(r => TextSearch.Contains(r.Name, s) || TextSearch.Contains(r.ClubName, s) ||
                             TextSearch.Contains(r.Player.FullName, s));
        }
        if (!string.IsNullOrWhiteSpace(Nation))
        {
            var n = Nation.Trim();
            q = q.Where(r => string.Equals(r.NationCode, n, StringComparison.OrdinalIgnoreCase) ||
                             TextSearch.StartsWith(r.NationName, n) || TextSearch.StartsWith(r.Player.Nation?.Name, n));
        }
        if (int.TryParse(MinAge, out int minAge)) q = q.Where(r => r.Age >= minAge);
        if (int.TryParse(MaxAge, out int maxAge)) q = q.Where(r => r.Age <= maxAge);
        if (int.TryParse(MinPa, out int minPa)) q = q.Where(r => r.PA >= minPa);
        if (ParseNumber(MaxValue) is double maxMio)
            q = q.Where(r => r.Player.HasValue && r.ValueSort <= maxMio * 1_000_000);
        if (OnlyGenerated) q = q.Where(r => r.Player.IsGenerated);
        if (OnlyWonderkids) q = q.Where(r => r.IsWonderkid);
        if (OnlyHiddenGems) q = q.Where(r => r.IsHiddenGem);
        if (Position.Group != PosGroup.All) { var g = Position.Group; q = q.Where(r => PositionGroups.Plays(r.Player, g)); }
        foreach (var c in AllAttrItems.Where(i => i.IsActive).ToList()) q = q.Where(r => c.Matches(r.Player));
        return q;
    }

    /// <summary>
    /// Finds the year groups (birth years) among the young players the game created, and keeps the
    /// one you had chosen if it still exists. Organising by birth year means every list on the page
    /// shows one year group only, instead of mixing several.
    /// </summary>
    private void RebuildIntakes()
    {
        if (_lastResult == null || _lastResult.GameDate == null)
        {
            _youth = new();
            Cohorts = Array.Empty<CohortChoice>();
            NationRows = Array.Empty<CohortNationRow>();
            NationPlayers = TopTalents = Array.Empty<PlayerRow>();
            return;
        }
        int maxAge = int.TryParse(IntakeMaxAge, out int a) ? a : 17;
        _youth = _allRows.Where(r => r.Player.IsGenerated && r.Age is int age && age <= maxAge).ToList();

        var cohorts = _youth.GroupBy(r => (int)r.Player.RawDateOfBirth.Year)
            .Where(g => g.Count() >= 50)                 // ignore stray birth years
            .OrderByDescending(g => g.Key)
            .Take(4)
            .Select(g =>
            {
                int lo = g.Min(r => r.Age!.Value), hi = g.Max(r => r.Age!.Value);
                return new CohortChoice(g.Key, L.F("{0} · {1} år", g.Key, lo == hi ? $"{lo}" : $"{lo}–{hi}"), g.Count());
            })
            .ToList();
        int? keep = _selectedCohort?.Year;
        Cohorts = cohorts;
        _selectedCohort = null;
        SelectedCohort = cohorts.FirstOrDefault(c => c.Year == keep) ?? cohorts.FirstOrDefault();
        if (SelectedCohort == null)
        {
            NationRows = Array.Empty<CohortNationRow>();
            NationPlayers = TopTalents = Array.Empty<PlayerRow>();
        }
    }

    /// <summary>Builds the nation list, cards and top talents for the chosen year group.</summary>
    private void BuildCohort()
    {
        if (SelectedCohort is not { } cohort) return;
        var players = _youth.Where(r => r.Player.RawDateOfBirth.Year == cohort.Year)
            .OrderByDescending(r => r.Score).ThenByDescending(r => r.PA).ToList();

        // Group by the club's nation (where the academy is), or own nationality without a club.
        var rows = players.Where(r => (r.Player.Club?.Nation ?? r.Player.Nation) != null)
            .GroupBy(r => (r.Player.Club?.Nation ?? r.Player.Nation)!.Address)
            .Select(g => new CohortNationRow((g.First().Player.Club?.Nation ?? g.First().Player.Nation)!, g.ToList()))
            .OrderByDescending(n => n.Quality).ThenByDescending(n => n.AverageScore)
            .ToList();
        for (int i = 0; i < rows.Count; i++) rows[i].Rank = i + 1;
        _allNationRows = rows;
        OnPropertyChanged(nameof(CohortRanking));
        OnPropertyChanged(nameof(CohortTitle));

        CohortCountLabel = L.F("Spillere i årgang {0}", cohort.Year);
        NewTalentsText = players.Count.ToString("N0", L.Culture);
        WorldClassText = players.Count(r => r.Tier == TalentTier.WorldClass).ToString("N0", L.Culture);
        var best = players.FirstOrDefault();
        BiggestTalentText = best == null ? "–" : $"{best.Name} · {best.ScoreText}";
        TopTalents = players.Take(8).ToList();

        var keep = _selectedNation?.Nation.Address;
        ApplyNationSearch();
        _selectedNation = null;
        SelectedNation = NationRows.FirstOrDefault(n => n.Nation.Address == keep) ?? NationRows.FirstOrDefault();
        if (SelectedNation == null) NationPlayers = Array.Empty<PlayerRow>();
    }

    private void ApplyNationSearch()
    {
        var s = NationSearch.Trim();
        NationRows = s.Length == 0 ? _allNationRows
            : _allNationRows.Where(n => TextSearch.Contains(n.NationName, s) || TextSearch.Contains(n.Nation.Name, s) ||
                                        string.Equals(n.Nation.Code, s, StringComparison.OrdinalIgnoreCase)).ToList();
        if (_selectedNation != null && !NationRows.Contains(_selectedNation) && NationRows.Count > 0)
            SelectedNation = NationRows[0];
    }

    private void UpdateNationPlayers()
    {
        if (SelectedNation is not { } n) { NationPlayers = Array.Empty<PlayerRow>(); return; }
        var list = OnlyStarsPlus ? n.Players.Where(p => p.Tier >= TalentTier.Star).ToList() : n.Players.ToList();
        NationPlayers = list;
        NationPlayersNote = OnlyStarsPlus
            ? (list.Count == 0 ? L.T("Ingen stjerne-emner i denne årgang. Vælg \"Alle\" for at se alle spillerne.")
                               : L.F("Viser {0} stjerne-emner og bedre af {1:N0} spillere", list.Count, n.Count))
            : L.F("Viser alle {0:N0} spillere", n.Count);
    }

    private void ResetFilters()
    {
        _search = _nation = _minAge = _maxAge = _minPa = _maxValue = "";
        foreach (var preset in AttrPresets) preset.IsSelected = false;
        _onlyGenerated = _onlyWonderkids = _onlyHiddenGems = false;
        _position = PositionChoices[0];
        OnPropertyChanged(nameof(OnlyWonderkids));
        OnPropertyChanged(nameof(OnlyHiddenGems));
        OnPropertyChanged(nameof(Position));
        _batchingAttrs = true;
        foreach (var item in AllAttrItems) item.Min = 0;
        _batchingAttrs = false;
        foreach (var p in new[] { nameof(Search), nameof(Nation), nameof(MinAge), nameof(MaxAge), nameof(MinPa), nameof(MaxValue), nameof(OnlyGenerated) })
            OnPropertyChanged(p);
        ApplyFilters();
    }

    public RelayCommand ExportReportCommand => _exportReport ??= new RelayCommand(ExportReport, () => Players.Count > 0);
    private RelayCommand? _exportReport;

    /// <summary>The current filters in words, for the top of the report.</summary>
    private string FilterDescription()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Search)) parts.Add(L.F("søgning \"{0}\"", Search.Trim()));
        if (!string.IsNullOrWhiteSpace(Nation)) parts.Add(L.F("nation {0}", Nation.Trim()));
        if (Position.Group != PosGroup.All) parts.Add(Position.Label.ToLower());
        if (int.TryParse(MinAge, out int a0)) parts.Add(L.F("mindst {0} år", a0));
        if (int.TryParse(MaxAge, out int a)) parts.Add(L.F("højst {0} år", a));
        if (int.TryParse(MinPa, out int pa)) parts.Add(L.F("PA mindst {0}", pa));
        if (!string.IsNullOrWhiteSpace(MaxValue)) parts.Add(L.F("værdi højst {0} mio.", MaxValue));
        if (OnlyGenerated) parts.Add(L.T("kun newgens"));
        if (OnlyWonderkids) parts.Add(L.T("kun wonderkids"));
        if (OnlyHiddenGems) parts.Add(L.T("kun skjulte perler"));
        parts.AddRange(ActiveAttrConditions.Select(c => c.ChipText));
        return parts.Count == 0 ? L.T("ingen (alle spillere)") : string.Join(", ", parts);
    }

    /// <summary>Saves an HTML report of the current list (max 2000 players) plus Årets årgang, and opens it.</summary>
    private void ExportReport()
    {
        const int max = 2000;
        var dlg = new SaveFileDialog
        {
            Title = L.T("Gem rapport"),
            Filter = L.T("HTML-rapport") + " (*.html)|*.html",
            FileName = $"fm27-youth-radar-{DateTime.Now:yyyy-MM-dd}.html"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var rows = Players.Take(max).ToList();
            string filters = FilterDescription() + (Players.Count > max ? " " + L.F("(de {0:N0} bedste af {1:N0})", max, Players.Count) : "");
            HtmlReport.Write(dlg.FileName, GameDateText, filters, rows, CohortRanking, CohortTitle);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            Message = "";
        }
        catch (Exception ex)
        {
            Log.Error("Report failed", ex);
            MessageBox.Show(L.T("Rapporten kunne ikke laves:") + " " + ex.Message, L.T("Rapport"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportCsv()
    {
        var dlg = new SaveFileDialog
        {
            Title = L.T("Eksportér spillere"),
            Filter = L.T("CSV-fil") + " (*.csv)|*.csv",
            FileName = $"fm27-spillere-{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            CsvExporter.Write(dlg.FileName, Players.Select(r => r.Player), _currency);
            Message = L.F("{0:N0} spillere gemt i {1}", Players.Count, dlg.FileName);
        }
        catch (Exception ex)
        {
            Log.Error("CSV export failed", ex);
            MessageBox.Show(L.T("Filen kunne ikke gemmes:") + " " + ex.Message, L.T("Eksport"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void Dispose()
    {
        _discord?.Dispose();
        _session.Dispose();
    }
}
