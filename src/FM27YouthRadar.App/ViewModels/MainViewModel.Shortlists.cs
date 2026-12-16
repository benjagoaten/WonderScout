using FM27YouthRadar.Core.Localization;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.App.Services;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>One shortlist as the window shows it (name, count, and whether the open player is on it).</summary>
public sealed class ShortlistItem(ShortlistData data, Action changed) : ObservableObject
{
    public ShortlistData Data { get; } = data;

    public string Name
    {
        get => Data.Name;
        set
        {
            var name = (value ?? "").Trim();
            if (name.Length == 0 || name == Data.Name) return;
            Data.Name = name;
            OnPropertyChanged();
            changed();
        }
    }

    public int Count => Data.Players.Count;
    public string CountText => Count == 1 ? L.T("1 spiller") : L.F("{0} spillere", Count);

    public bool Contains(int uid) => Data.Players.Any(p => p.Uid == uid);

    private bool _hasCurrent;
    /// <summary>The player whose profile is open is on this list (the tick in the "+" menu).</summary>
    public bool HasCurrent { get => _hasCurrent; set => Set(ref _hasCurrent, value); }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
    }
}

/// <summary>
/// Shortlists: named lists you add players to from their profile ("+" button), shown on their own page.
/// This is a "partial" class: the same MainViewModel, just split over two files to keep it readable.
/// </summary>
public sealed partial class MainViewModel
{
    public ObservableCollection<ShortlistItem> Shortlists { get; } = new();

    public bool IsShortlistsPage { get => Page == 3; set { if (value) Page = 3; } }

    private void InitShortlists()
    {
        foreach (var data in ShortlistStore.Load()) Shortlists.Add(new ShortlistItem(data, SaveShortlists));
        Core.Logging.Log.Info($"Shortlists loaded: {Shortlists.Count}");
        SelectedShortlist = Shortlists.FirstOrDefault();

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SelectedPlayer))
            {
                IsShortlistPickerOpen = false;
                OnPropertyChanged(nameof(ShortlistButtonText));
                OnPropertyChanged(nameof(IsOnAnyShortlist));
            }
            else if (e.PropertyName == nameof(Page))
                OnPropertyChanged(nameof(IsShortlistsPage));
        };
    }

    private void SaveShortlists()
    {
        ShortlistStore.Save(Shortlists.Select(s => s.Data));
        Core.Logging.Log.Info($"Shortlists saved: {Shortlists.Count} list(s)");
        foreach (var s in Shortlists) s.Refresh();
        OnPropertyChanged(nameof(HasShortlists));
        OnPropertyChanged(nameof(ShortlistButtonText));
        OnPropertyChanged(nameof(IsOnAnyShortlist));
        RefreshShortlistPlayers();
    }

    public bool HasShortlists => Shortlists.Count > 0;

    // ------------------------------------------------------------------ the "+" menu on the profile card

    private bool _isShortlistPickerOpen;
    public bool IsShortlistPickerOpen { get => _isShortlistPickerOpen; set => Set(ref _isShortlistPickerOpen, value); }

    public bool IsOnAnyShortlist => SelectedPlayer is { } p && Shortlists.Any(s => s.Contains(p.Uid));

    /// <summary>Text on the profile's button: "Shortlist" or e.g. "På 2 shortlists".</summary>
    public string ShortlistButtonText
    {
        get
        {
            if (SelectedPlayer is not { } p) return L.T("Shortlist");
            var on = Shortlists.Where(s => s.Contains(p.Uid)).ToList();
            return on.Count switch { 0 => L.T("Shortlist"), 1 => on[0].Name, _ => L.F("På {0} shortlists", on.Count) };
        }
    }

    public ParamCommand OpenShortlistPickerCommand => _openPicker ??= new ParamCommand(_ =>
    {
        int? uid = SelectedPlayer?.Uid;
        foreach (var s in Shortlists) s.HasCurrent = uid is int u && s.Contains(u);
        NewShortlistName = "";
        IsShortlistPickerOpen = true;
    });
    private ParamCommand? _openPicker;

    /// <summary>Tick/untick a list in the "+" menu: adds or removes the open player.</summary>
    public ParamCommand ToggleShortlistCommand => _toggle ??= new ParamCommand(o =>
    {
        if (o is not ShortlistItem list || SelectedPlayer is not { } p) return;
        if (list.Contains(p.Uid)) list.Data.Players.RemoveAll(e => e.Uid == p.Uid);
        else AddTo(list, p);
        list.HasCurrent = list.Contains(p.Uid);
        SaveShortlists();
    });
    private ParamCommand? _toggle;

    private static void AddTo(ShortlistItem list, PlayerRow p)
    {
        if (list.Contains(p.Uid)) return;
        list.Data.Players.Add(new ShortlistEntry { Uid = p.Uid, Name = p.Name, Club = p.ClubName, Added = DateTime.Now });
    }

    // ------------------------------------------------------------------ create / rename / delete

    private string _newShortlistName = "";
    public string NewShortlistName { get => _newShortlistName; set => Set(ref _newShortlistName, value); }

    /// <summary>
    /// Makes a new list from the name box. From the "+" menu the open player goes straight onto it;
    /// on the Shortlists page the new list is selected.
    /// </summary>
    public ParamCommand CreateShortlistCommand => _create ??= new ParamCommand(o =>
    {
        string mode = o as string ?? "";
        bool fromCard = mode.StartsWith("fromCard");
        string name = NewShortlistName.Trim();
        // Enter in an empty name box does nothing; the + / Opret button picks a name for you.
        if (name.Length == 0 && mode.EndsWith("Key")) return;
        if (fromCard && SelectedPlayer == null) return; // the profile was closed meanwhile
        if (name.Length == 0) name = L.F("Shortlist {0}", Shortlists.Count + 1);
        Core.Logging.Log.Info($"Shortlist created: '{name}' ({mode})");
        var item = new ShortlistItem(new ShortlistData { Name = name }, SaveShortlists);
        Shortlists.Add(item);
        if (fromCard && SelectedPlayer is { } p)
        {
            AddTo(item, p);
            item.HasCurrent = true;
        }
        else SelectedShortlist = item;
        NewShortlistName = "";
        SaveShortlists();
    });
    private ParamCommand? _create;

    public ParamCommand DeleteShortlistCommand => _delete ??= new ParamCommand(o =>
    {
        if ((o as ShortlistItem ?? SelectedShortlist) is not { } list) return;
        if (list.Count > 0 && MessageBox.Show(L.F("Slet shortlisten \"{0}\" med {1}?", list.Name, list.CountText) + "\n" + L.T("Det kan ikke fortrydes."),
                L.T("Slet shortlist"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        int index = Shortlists.IndexOf(list);
        Shortlists.Remove(list);
        if (SelectedShortlist == list)
            SelectedShortlist = Shortlists.Count == 0 ? null : Shortlists[Math.Min(index, Shortlists.Count - 1)];
        SaveShortlists();
    });
    private ParamCommand? _delete;

    /// <summary>The ✕ on a row of the Shortlists page.</summary>
    public ParamCommand RemoveFromShortlistCommand => _remove ??= new ParamCommand(o =>
    {
        if (SelectedShortlist is not { } list) return;
        int uid = o switch { PlayerRow r => r.Uid, ShortlistEntry e => e.Uid, _ => 0 };
        if (list.Data.Players.RemoveAll(e => e.Uid == uid) > 0) SaveShortlists();
    });
    private ParamCommand? _remove;

    // ------------------------------------------------------------------ export to FM

    /// <summary>FM's shortlist folder (pasted or picked); saved in the settings.</summary>
    public string FmShortlistFolder
    {
        get => _settings.FmShortlistFolder;
        set
        {
            _settings.FmShortlistFolder = (value ?? "").Trim().Trim('"');
            _settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(FmFolderMissing));
            ExportStatus = "";
        }
    }

    /// <summary>True when the folder in the box doesn't exist (the page then says to create it).</summary>
    public bool FmFolderMissing => !System.IO.Directory.Exists(FmShortlistFolder);

    private string _exportStatus = "";
    public string ExportStatus { get => _exportStatus; private set => Set(ref _exportStatus, value); }

    public ParamCommand BrowseFmFolderCommand => _browse ??= new ParamCommand(_ =>
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Vælg FM's shortlists-mappe") };
        if (System.IO.Directory.Exists(FmShortlistFolder)) dlg.InitialDirectory = FmShortlistFolder;
        if (dlg.ShowDialog() == true) FmShortlistFolder = dlg.FolderName;
    });
    private ParamCommand? _browse;

    public ParamCommand ExportToFmCommand => _exportFm ??= new ParamCommand(_ =>
    {
        OnPropertyChanged(nameof(FmFolderMissing));
        if (SelectedShortlist is not { } list) return;
        if (FmFolderMissing)
        {
            ExportStatus = ""; // the yellow box under the folder already says to create it
            return;
        }
        if (!FmShortlistWriter.IsSupported)
        {
            ExportStatus = L.T("Eksporten er klar, men FM27's filformat mangler: gem én shortlist fra FM i mappen, så jeg kan lære formatet.");
            return;
        }
        string path = System.IO.Path.Combine(FmShortlistFolder, FmShortlistWriter.FileName(list.Name));
        try
        {
            FmShortlistWriter.Write(path, list.Name, list.Data.Players);
            ExportStatus = L.F("Gemt som {0}. I FM: Rekruttering → Shortlists → … → Importér shortlist.", System.IO.Path.GetFileName(path));
            Core.Logging.Log.Info($"Exported shortlist '{list.Name}' ({list.Count}) to {path}");
        }
        catch (Exception ex)
        {
            ExportStatus = L.T("Kunne ikke gemme:") + " " + ex.Message;
            Core.Logging.Log.Warn($"Shortlist export failed: {ex}");
        }
    });
    private ParamCommand? _exportFm;

    // ------------------------------------------------------------------ the Shortlists page

    private ShortlistItem? _selectedShortlist;
    public ShortlistItem? SelectedShortlist
    {
        get => _selectedShortlist;
        set { if (Set(ref _selectedShortlist, value)) { ExportStatus = ""; RefreshShortlistPlayers(); } }
    }

    private IReadOnlyList<PlayerRow> _shortlistPlayers = Array.Empty<PlayerRow>();
    /// <summary>The chosen list's players as they are in the latest scan, best score first.</summary>
    public IReadOnlyList<PlayerRow> ShortlistPlayers { get => _shortlistPlayers; private set => Set(ref _shortlistPlayers, value); }

    private IReadOnlyList<ShortlistEntry> _shortlistMissing = Array.Empty<ShortlistEntry>();
    /// <summary>Players on the list that the latest scan didn't find (FM closed, other save, retired...).</summary>
    public IReadOnlyList<ShortlistEntry> ShortlistMissing { get => _shortlistMissing; private set => Set(ref _shortlistMissing, value); }

    private string _shortlistNote = "";
    public string ShortlistNote { get => _shortlistNote; private set => Set(ref _shortlistNote, value); }

    private void RefreshShortlistPlayers()
    {
        if (SelectedShortlist is not { } list)
        {
            ShortlistPlayers = Array.Empty<PlayerRow>();
            ShortlistMissing = Array.Empty<ShortlistEntry>();
            ShortlistNote = "";
            return;
        }
        var byUid = new Dictionary<int, PlayerRow>();
        foreach (var r in _allRows) byUid.TryAdd(r.Uid, r); // never throws on a duplicate UID
        var found = new List<PlayerRow>();
        var missing = new List<ShortlistEntry>();
        foreach (var e in list.Data.Players)
        {
            if (byUid.TryGetValue(e.Uid, out var row)) found.Add(row);
            else missing.Add(e);
        }
        ShortlistPlayers = found.OrderByDescending(r => r.Score).ToList();
        ShortlistMissing = missing;
        ShortlistNote = list.Count == 0
            ? L.T("Listen er tom. Åbn en spiller og tryk på + Shortlist for at tilføje ham.")
            : _allRows.Count == 0 ? L.T("Scan spillet for at se spillernes data.")
            : missing.Count > 0 ? L.F("{0} af spillerne blev ikke fundet i den seneste scanning (se nederst).", missing.Count) : "";
    }
}
