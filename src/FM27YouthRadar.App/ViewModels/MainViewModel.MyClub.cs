using System.Globalization;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>A club to pick as "my club".</summary>
public sealed record ClubChoice(int Uid, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// My club (Indstillinger, the welcome guide, the sidebar): its colours are the standard theme.
/// The list of clubs comes from the scan.
/// </summary>
public sealed partial class MainViewModel
{
    private IReadOnlyList<ClubChoice> _clubChoices = Array.Empty<ClubChoice>();
    public IReadOnlyList<ClubChoice> ClubChoices
    {
        get => _clubChoices;
        private set { if (Set(ref _clubChoices, value)) OnPropertyChanged(nameof(HasClubChoices)); }
    }
    /// <summary>False until the first scan (the welcome guide then says where the clubs come from).</summary>
    public bool HasClubChoices => _clubChoices.Count > 0;

    private ClubChoice? _myClub;
    public ClubChoice? MyClub
    {
        get => _myClub;
        set
        {
            if (!Set(ref _myClub, value)) return;
            if (value != null) { _settings.MyClubUid = value.Uid; _settings.Save(); }
            OnPropertyChanged(nameof(HasMyClub));
            ApplyTheme();   // "Min klub" theme follows the club
        }
    }

    public bool HasMyClub => MyClub != null;

    /// <summary>Called after every scan: the clubs to pick from (20+ players, so not the tiny ones), and mine again.</summary>
    private void UpdateClubs()
    {
        if (_lastResult == null) return;
        var cmp = StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), true);
        ClubChoices = _lastResult.Players.Where(p => p.Club != null).GroupBy(p => p.Club!.Uid)
            .Where(g => g.Count() >= 20).Select(g => new ClubChoice(g.Key, g.First().Club!.Name))
            .OrderBy(c => c.Name, cmp).ToList();
        int? uid = _myClub?.Uid ?? _settings.MyClubUid;
        _myClub = uid is int u ? ClubChoices.FirstOrDefault(c => c.Uid == u) : null;
        OnPropertyChanged(nameof(MyClub));
        OnPropertyChanged(nameof(HasMyClub));
        ApplyTheme(keepUntilKnown: true);
    }
}
