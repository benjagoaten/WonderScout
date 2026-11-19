using System.IO;
using System.Text.Json;
using System.Windows;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>One line of the regen test: a retired legend and the new regen that looks most like him.</summary>
public sealed class RegenMatchRow(RegenTest.Match m, PlayerRow? regen)
{
    public string LegendName { get; } = m.Legend.Name;
    public string LegendFacts { get; } = $"{m.Legend.Age} år · CA {m.Legend.Ca} · {Positions.Danish[(int)m.Legend.BestPosition]} · {m.Legend.NationCode}";
    public PlayerRow? Regen { get; } = regen;
    public string RegenName { get; } = m.Regen.DisplayName;
    public string RegenFacts { get; } =
        $"{m.Regen.Age} år · PA {m.Regen.PotentialAbility} · {Positions.Danish[(int)TalentScorer.BestPosition(m.Regen)]} · {m.Regen.Nation?.Code ?? "?"} · {m.Regen.Club?.Name ?? "Ingen klub"}";
    public double Similarity { get; } = m.Similarity;
    public string SimilarityText { get; } = $"{Math.Max(0, m.Similarity) * 100:0} %";
    public double SimilarityBar { get; } = Math.Max(0, m.Similarity) * 90;
    public string Extras { get; } = string.Join(" · ", new[] { m.SamePosition ? "samme position" : null, m.SameNation ? "samme land" : null }.Where(x => x != null));
}

/// <summary>
/// The regen-theory test (see Core/Analysis/RegenTest.cs). The snapshot of legends is a small file
/// (%APPDATA%\FM27YouthRadar\regen-test.json, ~30 KB) because the test needs to remember them across seasons.
/// </summary>
public sealed partial class MainViewModel
{
    private static string RegenFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FM27YouthRadar", "regen-test.json");

    private RegenTest.Snapshot? _regenSnapshot;
    private bool _regenLoaded;

    private string _regenStatus = "Venter på første scanning …";
    public string RegenStatus { get => _regenStatus; private set => Set(ref _regenStatus, value); }

    private string _regenVerdict = "";
    public string RegenVerdict { get => _regenVerdict; private set => Set(ref _regenVerdict, value); }

    private IReadOnlyList<RegenMatchRow> _regenMatches = Array.Empty<RegenMatchRow>();
    public IReadOnlyList<RegenMatchRow> RegenMatches { get => _regenMatches; private set => Set(ref _regenMatches, value); }

    public ParamCommand OpenPlayerCommand => _openPlayer ??= new ParamCommand(o => { if (o is PlayerRow r) SelectedPlayer = r; });
    private ParamCommand? _openPlayer;

    public ParamCommand NewRegenSnapshotCommand => _newSnap ??= new ParamCommand(_ =>
    {
        if (_lastResult == null) return;
        if (_regenSnapshot != null && MessageBox.Show(
                "Tag et nyt snapshot af legenderne nu?\nDen nuværende test starter forfra.",
                "Regen-test", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        TakeRegenSnapshot();
        UpdateRegenTest();
    });
    private ParamCommand? _newSnap;

    /// <summary>Called after every scan/rebuild: loads or takes the snapshot, then runs the comparison.</summary>
    private void UpdateRegenTest()
    {
        if (_lastResult == null || _lastResult.GameDate == null) return;
        if (!_regenLoaded) { _regenSnapshot = LoadRegenSnapshot(); _regenLoaded = true; }
        if (_regenSnapshot == null) TakeRegenSnapshot();
        if (_regenSnapshot is not { } snap) return;

        var players = _lastResult.Players;
        var result = RegenTest.Run(snap, players);
        var rowsByUid = new Dictionary<int, PlayerRow>();
        foreach (var r in _allRows) rowsByUid.TryAdd(r.Uid, r);

        RegenStatus = $"Snapshot fra {snap.GameDate} (taget {snap.TakenAt:dd-MM-yyyy}): {snap.Legends.Count} legender på mindst {RegenTest.MinAge} år med CA {RegenTest.MinCa}+. " +
                      $"Stoppet siden: {result.Retired}. Nye regens siden: {result.NewRegens:N0}.";
        RegenMatches = result.RetiredMatches.Select(m => new RegenMatchRow(m, rowsByUid.GetValueOrDefault(m.Regen.Uid))).ToList();
        RegenVerdict = Verdict(result);
    }

    private static string Verdict(RegenTest.Result r)
    {
        if (r.Retired == 0)
            return "Ingen af legenderne er stoppet endnu. Spil videre: svaret kommer efter sæsonskiftet, når der også har været ungdomsindtag.";
        if (r.NewRegens == 0)
            return $"{r.Retired} legender er stoppet, men der er ikke kommet nye regens siden snapshottet. Vent til næste ungdomsindtag.";
        if (r.RetiredMatches.Count < 5 || r.ControlCount < 5)
            return $"Kun {r.RetiredMatches.Count} stoppede legender indtil videre: for få til en sikker konklusion. " +
                   $"Bedste match i snit {r.RetiredAverage * 100:0} % mod {r.ControlAverage * 100:0} % for legender, der ikke er stoppet.";
        double diff = r.RetiredAverage - r.ControlAverage;
        string numbers = $"Stoppede legenders bedste match: {r.RetiredAverage * 100:0} % i snit. Kontrol (legender der spiller endnu): {r.ControlAverage * 100:0} %.";
        return diff > 0.05
            ? numbers + " De stoppede får tydeligt bedre \"kopier\" end kontrollen – det støtter din teori."
            : numbers + " Ingen reel forskel: de nye regens ligner ikke de stoppede legender mere end dem, der stadig spiller. Det taler imod teorien.";
    }

    private void TakeRegenSnapshot()
    {
        if (_lastResult == null) return;
        _regenSnapshot = RegenTest.TakeSnapshot(_lastResult.Players, GameDateText);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RegenFile)!);
            File.WriteAllText(RegenFile, JsonSerializer.Serialize(_regenSnapshot));
            Log.Info($"Regen test: snapshot of {_regenSnapshot.Legends.Count} legends saved (max UID {_regenSnapshot.MaxUid})");
        }
        catch (Exception ex) { Log.Warn($"Regen test: could not save snapshot: {ex.Message}"); }
    }

    private static RegenTest.Snapshot? LoadRegenSnapshot()
    {
        try
        {
            if (File.Exists(RegenFile)) return JsonSerializer.Deserialize<RegenTest.Snapshot>(File.ReadAllText(RegenFile));
        }
        catch (Exception ex) { Log.Warn($"Regen test: snapshot unreadable: {ex.Message}"); }
        return null;
    }
}
