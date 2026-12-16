using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.App.Services;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// Multi-select: tick players with the circle at the left of a row (or drag over many circles),
/// then right-click to put them all on a shortlist. The ticks are kept by player UID, so they
/// survive a rescan (new PlayerRow objects) and switching pages.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly HashSet<int> _checked = new();

    public int CheckedCount => _checked.Count;
    public bool HasChecked => _checked.Count > 0;
    public string CheckedText => _checked.Count == 1 ? L.T("1 spiller valgt") : L.F("{0} spillere valgt", _checked.Count);

    public void SetChecked(PlayerRow row, bool on)
    {
        if (row.IsChecked == on && _checked.Contains(row.Uid) == on) return;
        row.IsChecked = on;
        if (on) _checked.Add(row.Uid); else _checked.Remove(row.Uid);
        SelectionChanged();
    }

    /// <summary>The ticked players as rows from the latest scan.</summary>
    public List<PlayerRow> CheckedRows() => _allRows.Where(r => _checked.Contains(r.Uid)).ToList();

    public ParamCommand ClearChecksCommand => _clearChecks ??= new ParamCommand(_ => ClearChecks());
    private ParamCommand? _clearChecks;

    public void ClearChecks()
    {
        foreach (var r in _allRows) if (r.IsChecked) r.IsChecked = false;
        _checked.Clear();
        SelectionChanged();
    }

    /// <summary>After a rescan the rows are new objects: tick them again.</summary>
    private void RestoreChecks()
    {
        if (_checked.Count == 0) return;
        foreach (var r in _allRows) if (_checked.Contains(r.Uid)) r.IsChecked = true;
    }

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(HasChecked));
        OnPropertyChanged(nameof(CheckedText));
    }

    /// <summary>Puts the players on the list (skipping the ones already on it) and says how it went.</summary>
    public void AddToShortlist(ShortlistItem list, IReadOnlyList<PlayerRow> rows)
    {
        int added = 0;
        foreach (var r in rows)
            if (!list.Contains(r.Uid)) { AddTo(list, r); added++; }
        SaveShortlists();
        string text = added == rows.Count
            ? L.F("{0} tilføjet til {1}.", Players(added), list.Name)
            : L.F("{0} tilføjet til {1} ({2} var der i forvejen).", Players(added), list.Name, rows.Count - added);
        AddToast(new ToastItem(L.T("Shortlist opdateret"), text, null, false));
        if (rows.Count > 1 || rows.Any(r => r.IsChecked)) ClearChecks();

        static string Players(int n) => n == 1 ? L.T("1 spiller") : L.F("{0} spillere", n);
    }

    public ShortlistItem CreateShortlist(string name)
    {
        name = name.Trim();
        if (name.Length == 0) name = L.F("Shortlist {0}", Shortlists.Count + 1);
        var item = new ShortlistItem(new ShortlistData { Name = name }, SaveShortlists);
        Shortlists.Add(item);
        SaveShortlists();
        Core.Logging.Log.Info($"Shortlist created: '{name}' (right-click menu)");
        return item;
    }

    /// <summary>On the Shortlists page: take the ticked players off the list that is shown.</summary>
    public void RemoveFromCurrentShortlist(IReadOnlyList<PlayerRow> rows)
    {
        if (SelectedShortlist is not { } list) return;
        var uids = rows.Select(r => r.Uid).ToHashSet();
        if (list.Data.Players.RemoveAll(e => uids.Contains(e.Uid)) > 0) SaveShortlists();
        ClearChecks();
    }
}
