using System.Windows.Media;
using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// One team of a club on the Klub page: the first team, a B/II team, U21, U19... Label is the short tab text
/// ("A-trup", "Brøndby IF II", "U19"); Subtitle is FM's full name for the team when it has one.
/// </summary>
public sealed class ClubTeamTab(string label, string? subtitle, IReadOnlyList<PlayerRow> players)
{
    public string Label { get; } = label;
    public string? Subtitle { get; } = subtitle;
    public IReadOnlyList<PlayerRow> Players { get; } = players;
    public int Count => Players.Count;
    public string Summary => Players.Count == 0 ? "" : L.F("{0} spillere · snitalder {1:0.0} · snit-CA {2:0}",
        Players.Count, Players.Where(p => p.Age != null).Select(p => (double)p.Age!.Value).DefaultIfEmpty().Average(),
        Players.Average(p => (double)p.CA));
}

/// <summary>
/// Klub: a club's squads, team by team (A-trup, B-hold, U21/U19...), as FM has them. Starts on "my club";
/// any other club can be picked at the top. Click a player to open his profile.
/// The teams come from db::TEAM (Core: Player.Team): its age limit tells youth teams apart, and among the
/// teams without one the strongest is the first team.
/// </summary>
public sealed partial class MainViewModel
{
    public bool IsClubPage { get => Page == 4; set { if (value) Page = 4; } }

    /// <summary>FM's squad order: keepers, defenders right to left, wing-backs, midfield, attack.</summary>
    private static readonly Pos[] SquadOrder =
        { Pos.GK, Pos.SW, Pos.DR, Pos.DC, Pos.DL, Pos.WBR, Pos.WBL, Pos.DM, Pos.MR, Pos.MC, Pos.ML, Pos.AMR, Pos.AMC, Pos.AML, Pos.ST };

    private ClubChoice? _clubPageClub;
    /// <summary>The club shown on the page (my club until another is picked).</summary>
    public ClubChoice? ClubPageClub
    {
        get => _clubPageClub;
        set { if (value != null && Set(ref _clubPageClub, value)) BuildClubPage(); }
    }

    private IReadOnlyList<ClubTeamTab> _clubTeams = Array.Empty<ClubTeamTab>();
    public IReadOnlyList<ClubTeamTab> ClubTeams { get => _clubTeams; private set => Set(ref _clubTeams, value); }

    private ClubTeamTab? _selectedClubTeam;
    public ClubTeamTab? SelectedClubTeam { get => _selectedClubTeam; set { if (value != null) Set(ref _selectedClubTeam, value); } }

    public bool HasClubPage => _clubPageClub != null;
    public ImageSource? ClubPageLogo => _clubPageClub is { } c ? GraphicsLibrary.Current.Get(PictureKind.Club, c.Uid, 128) : null;
    public string ClubPageName => _clubPageClub?.Name ?? L.T("Vælg en klub");

    private string _clubPageInfo = "";
    public string ClubPageInfo { get => _clubPageInfo; private set => Set(ref _clubPageInfo, value); }

    private void HookClubPage()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Page)) OnPropertyChanged(nameof(IsClubPage));
            // follow "my club" until the user picks another club here
            else if (e.PropertyName == nameof(MyClub) && MyClub != null && (_clubPageClub == null || _clubPageFollowsMine))
            {
                _clubPageClub = MyClub;
                OnPropertyChanged(nameof(ClubPageClub));
                BuildClubPage();
            }
            else if (e.PropertyName == nameof(ClubPageClub)) _clubPageFollowsMine = _clubPageClub?.Uid == MyClub?.Uid;
        };
    }
    private bool _clubPageFollowsMine = true;

    /// <summary>After every scan (and when the club or language changes): the teams and their players.</summary>
    private void BuildClubPage()
    {
        OnPropertyChanged(nameof(HasClubPage));
        OnPropertyChanged(nameof(ClubPageLogo));
        OnPropertyChanged(nameof(ClubPageName));
        if (_clubPageClub is not { } club)
        {
            ClubTeams = Array.Empty<ClubTeamTab>();
            _selectedClubTeam = null;
            OnPropertyChanged(nameof(SelectedClubTeam));
            ClubPageInfo = "";
            return;
        }
        var players = _allRows.Where(r => r.Player.Club?.Uid == club.Uid).ToList();
        var groups = players.GroupBy(r => r.Player.Team?.Address ?? 0).Select(g => (Team: g.First().Player.Team, Rows: g.ToList())).ToList();

        // squad order like FM: goalkeepers first, then defence, midfield, attack; best first within a position
        List<PlayerRow> Sorted(IEnumerable<PlayerRow> rows) =>
            rows.OrderBy(r => Array.IndexOf(SquadOrder, TalentScorer.BestPosition(r.Player))).ThenByDescending(r => r.CA).ToList();

        var seniors = groups.Where(g => g.Team?.AgeLimit == null).OrderByDescending(g => g.Rows.Average(r => (double)r.CA)).ToList();
        var youth = groups.Where(g => g.Team?.AgeLimit != null).OrderByDescending(g => g.Team!.AgeLimit).ToList();
        var tabs = new List<ClubTeamTab>();
        for (int i = 0; i < seniors.Count; i++)
        {
            var (team, rows) = seniors[i];
            string label = i == 0 ? L.T("A-trup") : team?.ShortName ?? team?.Name ?? L.T("B-hold");
            tabs.Add(new ClubTeamTab(label, i == 0 ? club.Name : team?.Name, Sorted(rows)));
        }
        foreach (var (team, rows) in youth)
            tabs.Add(new ClubTeamTab(L.F("U{0}", team!.AgeLimit), team.Name, Sorted(rows)));

        string? keep = _selectedClubTeam?.Label;
        ClubTeams = tabs;
        _selectedClubTeam = tabs.FirstOrDefault(t => t.Label == keep) ?? tabs.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedClubTeam));

        var first = players.FirstOrDefault();
        string nation = first?.Player.Club?.Nation?.DisplayName ?? "";
        string strength = first?.ClubStrengthText ?? "";
        ClubPageInfo = string.Join(" · ", new[] { nation, strength, L.F("{0} spillere", players.Count) }.Where(x => x.Length > 0));
    }
}
