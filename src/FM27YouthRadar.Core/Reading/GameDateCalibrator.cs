using System.Text;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.ProcessAttach;

namespace FM27YouthRadar.Core.Reading;

/// <summary>
/// Finds where the game keeps the current in-game date, the same way you would in Cheat Engine:
///   run 1: "the game says 22/3/2028" -> list every (day-of-year, year) int16 pair that matches,
///          both in the module's global data and on the heap, under both day encodings
///   run 2+: continue in FM, give the new date -> keep only addresses that changed with it
/// Heap addresses are only valid while the same game process runs, so the state remembers the PID.
/// For a heap hit we then report which C++ object (RTTI class) holds the date and at which offset,
/// because that - unlike the address - stays the same between sessions.
/// </summary>
public sealed class GameDateCalibrator
{
    /// <summary>InModule: Address is an RVA in the module; otherwise an absolute heap address.</summary>
    public sealed record Candidate(long Address, bool InModule, int DayBase);

    /// <summary>The object that owns a heap date: its start address, RTTI class and the field offset.</summary>
    public sealed record Owner(nint ObjectAddress, string ClassName, int FieldOffset);

    private sealed record State(string Fingerprint, int Pid, DateOnly Date, List<Candidate> Candidates);

    private const int MaxCandidates = 500_000;
    private readonly GameProcess _game;
    private readonly ModuleInfo _module;
    private readonly string _statePath;
    private readonly string _fingerprint;

    public GameDateCalibrator(GameProcess game, string moduleName, string buildFingerprint, string? statePath = null)
    {
        _game = game;
        _module = game.FindModule(moduleName) ?? throw new InvalidOperationException($"{moduleName} not loaded");
        _fingerprint = buildFingerprint;
        _statePath = statePath ?? Path.Combine(AppContext.BaseDirectory, "date-calibration.json");
    }

    public void Reset() { if (File.Exists(_statePath)) File.Delete(_statePath); }

    /// <summary>Returns the remaining candidates after applying this observation.</summary>
    public List<Candidate> Observe(DateOnly inGameDate, out bool firstRun)
    {
        var state = LoadState();
        firstRun = state == null || state.Fingerprint != _fingerprint || state.Pid != _game.Pid;

        List<Candidate> result;
        if (firstRun)
        {
            result = FullSearch(inGameDate);
        }
        else
        {
            result = state!.Candidates.Where(c => ValueAt(c) == inGameDate).ToList();
            Log.Info($"Date calibration: {state.Candidates.Count} -> {result.Count} candidates (date {state.Date} -> {inGameDate})");
        }

        File.WriteAllText(_statePath, JsonSerializer.Serialize(new State(_fingerprint, _game.Pid, inGameDate, result)));
        return result;
    }

    private List<Candidate> FullSearch(DateOnly date)
    {
        var list = new List<Candidate>();
        var scanner = new MemoryScanner(_game.Memory);
        var all = _game.GetReadableRegions().Where(r => r.IsWritable).ToList();
        var moduleRegions = all.Where(r => r.Kind == RegionKind.Image && InModule(r.BaseAddress)).ToList();
        var heapRegions = all.Where(r => r.Kind == RegionKind.Private).ToList();

        foreach (int dayBase in new[] { 0, 1 })
        {
            short day = (short)(date.DayOfYear - 1 + dayBase);
            var needle = new byte[4];
            BitConverter.GetBytes(day).CopyTo(needle, 0);
            BitConverter.GetBytes((short)date.Year).CopyTo(needle, 2);

            foreach (var a in scanner.FindAll(needle, moduleRegions, MaxCandidates, out _))
                if ((a & 1) == 0) list.Add(new Candidate((long)(a - _module.BaseAddress), true, dayBase));

            foreach (var a in scanner.FindAll(needle, heapRegions, MaxCandidates, out _))
                if ((a & 1) == 0) list.Add(new Candidate(a, false, dayBase));
        }
        Log.Info($"Date calibration: full search for {date} found {list.Count} candidates " +
                 $"({list.Count(c => c.InModule)} in {_module.Name}, {list.Count(c => !c.InModule)} on the heap)");
        return list;
    }

    private bool InModule(nint a) => a >= _module.BaseAddress && a < _module.BaseAddress + _module.Size;

    private DateOnly? ValueAt(Candidate c)
    {
        nint a = c.InModule ? _module.BaseAddress + (nint)c.Address : (nint)c.Address;
        if (!_game.Memory.TryRead(a, out int raw)) return null;
        var d = new Models.FmDate((short)(raw & 0xFFFF), (short)(raw >> 16));
        return d.ToDate(c.DayBase);
    }

    /// <summary>
    /// For a heap address: walk backwards (8-byte steps, up to 16 KB) to the nearest pointer that is a
    /// vtable with valid MSVC RTTI. That's the start of the object that holds the date.
    /// </summary>
    public Owner? FindOwner(nint address)
    {
        var m = _game.Memory;
        nint start = address & ~(nint)7;
        for (nint p = start; p > start - 0x4000; p -= 8)
        {
            nint vt = m.ReadPointer(p);
            if (vt == 0 || !InModule(vt)) continue;
            var name = RttiName(vt);
            if (name == null) continue;
            // With multiple inheritance an object has extra vtables inside it. The COL's "offset"
            // field says how far this vtable is from the start of the complete object.
            int subOffset = m.ReadInt32(m.ReadPointer(vt - 8) + 4);
            nint objectStart = p - subOffset;
            return new Owner(objectStart, name, (int)(address - objectStart));
        }
        return null;
    }

    private string? RttiName(nint vtable)
    {
        var m = _game.Memory;
        nint col = m.ReadPointer(vtable - 8);
        if (col == 0 || !InModule(col) || m.ReadInt32(col) != 1) return null;
        int rvaTd = m.ReadInt32(col + 12);
        if (rvaTd <= 0 || rvaTd >= _module.Size) return null;
        var bytes = m.ReadBytes(_module.BaseAddress + rvaTd + 0x10, 128);
        if (bytes == null || bytes[0] != '.' || bytes[1] != '?') return null;
        int end = Array.IndexOf(bytes, (byte)0);
        return Encoding.ASCII.GetString(bytes, 0, end < 0 ? bytes.Length : end);
    }

    private State? LoadState()
    {
        try { return File.Exists(_statePath) ? JsonSerializer.Deserialize<State>(File.ReadAllText(_statePath)) : null; }
        catch (Exception ex) { Log.Warn($"Ignoring unreadable {_statePath}: {ex.Message}"); return null; }
    }
}
