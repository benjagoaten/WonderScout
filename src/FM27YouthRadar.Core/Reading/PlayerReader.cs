using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.Models;
using FM27YouthRadar.Core.ProcessAttach;
using FM27YouthRadar.Core.Signatures;

namespace FM27YouthRadar.Core.Reading;

public sealed class ScanResult
{
    public List<Player> Players { get; init; } = new();
    public int ObjectsFound { get; init; }
    public int Rejected { get; init; }
    public int WomenExcluded { get; init; }
    /// <summary>Average height of the excluded women (proof that the female flag really is that).</summary>
    public double WomenAverageHeight { get; init; }
    public int Duplicates { get; init; }
    public TimeSpan LocateTime { get; init; }
    public TimeSpan HeapScanTime { get; init; }
    public TimeSpan ParseTime { get; init; }
    public long BytesScanned { get; init; }
    public DateOnly? GameDate { get; init; }
    public int? GeneratedUidThreshold { get; init; }
    public IReadOnlyList<Models.Currency> Currencies { get; init; } = Array.Empty<Models.Currency>();
    public List<string> Warnings { get; init; } = new();
}

/// <summary>
/// Reads every player from the running game:
///  1. find the db::ACTUAL_PLAYER vtable by RTTI name (RttiLocator)
///  2. scan the heap for that value -> every player object (fast parallel bulk scan)
///  3. read each object in ONE call (0x3C8 bytes) and decode fields from the local copy
///  4. resolve shared things (nations, clubs, first/second names) through caches, since
///     thousands of players point to the same "Danmark" or "Filip"
/// Read-only throughout.
/// </summary>
public sealed class PlayerReader
{
    private readonly GameProcess _game;
    private readonly GameLayout _l;
    private readonly MemoryReader _m;
    private RttiLocator? _rtti;
    private nint _vtPlayer, _vtClub, _vtNation, _vtGameDate, _vtCurrency;
    private readonly ConcurrentDictionary<nint, Currency?> _currencyCache = new();
    private readonly ConcurrentDictionary<nint, Team?> _teamCache = new();
    private int _womenSkipped;
    private long _womenHeightSum;

    private readonly ConcurrentDictionary<nint, string?> _nameEntryCache = new();
    private readonly ConcurrentDictionary<nint, Nation?> _nationCache = new();
    private readonly ConcurrentDictionary<nint, Club?> _clubCache = new();

    public PlayerReader(GameProcess game, GameProfile profile)
    {
        _game = game;
        _l = new GameLayout(profile);
        _m = game.Memory;
    }

    public GameLayout Layout => _l;

    /// <summary>Resolves the class vtables once per attach (takes ~1 s: reads RTTI sections of the module).</summary>
    public TimeSpan EnsureLocated()
    {
        if (_vtPlayer != 0) return TimeSpan.Zero;
        var sw = Stopwatch.StartNew();
        _rtti = new RttiLocator(_game, _l.Module);
        _vtPlayer = _rtti.FindVtable(_l.RttiPlayer);
        _vtClub = _rtti.FindVtable(_l.RttiClub);
        _vtNation = _rtti.FindVtable(_l.RttiNation);
        _vtCurrency = _rtti.FindVtable(_l.RttiCurrency);
        if (_vtCurrency == 0) Log.Warn($"Currency class {_l.RttiCurrency} not found - values can't be converted.");

        if (_l.GameDateClass != null)
        {
            _vtGameDate = _rtti.FindVtable(_l.GameDateClass);
            if (_vtGameDate == 0) Log.Warn($"Game date class {_l.GameDateClass} not found - ages will be unknown.");
        }

        var missing = new List<string>();
        if (_vtPlayer == 0) missing.Add(_l.RttiPlayer);
        if (_vtClub == 0) missing.Add(_l.RttiClub);
        if (_vtNation == 0) missing.Add(_l.RttiNation);
        if (missing.Count > 0)
            throw new LayoutMismatchException(
                $"Could not find the game classes {string.Join(", ", missing)} in {_l.Module}. " +
                "The game was probably updated and the class names changed. See docs/LOCATING.md.");
        return sw.Elapsed;
    }

    /// <summary>
    /// Reads the in-game date from the date-holding object(s) found in the same heap scan.
    /// If several objects of that class exist, all valid dates must agree, otherwise null.
    /// </summary>
    private DateOnly? ReadGameDate(List<nint> dateObjects)
    {
        if (_l.GameDateOffset is not int off || _l.DayBase is not int dayBase) return null;
        var dates = dateObjects
            .Select(o => new FmDate(_m.ReadInt16(o + off), _m.ReadInt16(o + off + 2)).ToDate(dayBase))
            .Where(d => d != null).Distinct().ToList();
        if (dates.Count == 1) return dates[0];
        if (dates.Count > 1) Log.Warn($"Game date objects disagree: {string.Join(", ", dates)}");
        return null;
    }

    public ScanResult ScanAll()
    {
        var locate = EnsureLocated();
        var warnings = new List<string>();
        if (_l.DayBase == null) warnings.Add("Date format (day 0 or 1 = 1 January) not verified: birth dates may be off by one day.");

        // Caches are only valid for one scan: the game frees and reuses memory between scans.
        _nameEntryCache.Clear(); _nationCache.Clear(); _clubCache.Clear(); _currencyCache.Clear(); _teamCache.Clear();

        // --- 2. heap scan (players and the date-holding object in the same pass) ---
        var regions = _game.GetReadableRegions().Where(r => r.Kind == RegionKind.Private && r.IsWritable).ToList();
        var scanner = new MemoryScanner(_m);
        var wanted = new List<long> { _vtPlayer };
        if (_vtGameDate != 0) wanted.Add(_vtGameDate);
        var found = scanner.FindQwords(wanted, regions, out var stats);
        var objects = found[_vtPlayer];

        var gameDate = _vtGameDate != 0 ? ReadGameDate(found[_vtGameDate]) : null;
        if (gameDate == null) warnings.Add("In-game date unknown: ages are not shown. Run: calibrate-date <in-game date>");

        // --- 3+4. parse in parallel ---
        var sw = Stopwatch.StartNew();
        var players = new ConcurrentBag<Player>();
        int rejected = 0;
        _womenSkipped = 0;
        _womenHeightSum = 0;
        int dayBase = _l.DayBase ?? 0;
        Parallel.ForEach(objects, () => new byte[_l.PlayerSize], (addr, loopState, buf) =>
        {
            if (!_m.TryReadBytes(addr, buf, out _)) { Interlocked.Increment(ref rejected); return buf; }
            var p = Parse(addr, buf, gameDate, dayBase);
            if (p != null) players.Add(p); else Interlocked.Increment(ref rejected);
            return buf;
        }, _ => { });
        int women = _womenSkipped;
        rejected -= women; // skipped women are valid objects, not layout failures

        // Stale copies in freed memory can still carry the vtable: keep one object per UID.
        var unique = players.GroupBy(p => p.Uid).Select(g => g.First()).ToList();
        int dupes = players.Count - unique.Count;

        int? genThreshold = FindGeneratedUidThreshold(unique);
        if (genThreshold is int t)
            foreach (var p in unique) p.IsGenerated = p.Uid >= t;
        sw.Stop();

        // --- layout sanity check ---
        if (objects.Count == 0)
            throw new NoPlayersException("No player objects found. Is a save game loaded?");
        double validRatio = (players.Count + women) / (double)objects.Count;
        if (validRatio < 0.90)
            throw new LayoutMismatchException(
                $"Only {validRatio:P0} of {objects.Count} player objects passed the sanity checks " +
                "(CA/PA range, birth date, nation). The memory layout does not match offsets.json - " +
                "probably a game update. No data is shown to avoid garbage. See docs/LOCATING.md.");
        if (validRatio < 0.98)
            warnings.Add($"{rejected} of {objects.Count} objects rejected - layout may be partly off.");

        Log.Info($"ScanAll: {objects.Count} objects, {unique.Count} players, {women} women excluded, {rejected} rejected, {dupes} duplicates, " +
                 $"heap {stats.Elapsed.TotalMilliseconds:F0} ms, parse {sw.ElapsedMilliseconds} ms, gameDate={gameDate}");

        return new ScanResult
        {
            Players = unique,
            ObjectsFound = objects.Count,
            Rejected = rejected,
            WomenExcluded = women,
            WomenAverageHeight = women == 0 ? 0 : _womenHeightSum / (double)women,
            Duplicates = dupes,
            LocateTime = locate,
            HeapScanTime = stats.Elapsed,
            ParseTime = sw.Elapsed,
            BytesScanned = stats.BytesScanned,
            GameDate = gameDate,
            GeneratedUidThreshold = genThreshold,
            Currencies = Currencies,
            Warnings = warnings
        };
    }

    /// <summary>
    /// Players created by the game during a save (newgens, filler players) get UIDs from a block that
    /// starts above every UID in the shipped database. In the analysed save the database UIDs ended
    /// around 2,000,6xx,xxx and generated ones started at 2,002,0xx,xxx. Rather than hard-coding that,
    /// find the largest gap (at least 500,000) among UIDs above 2,000,000,000. Null if there is none.
    /// </summary>
    private static int? FindGeneratedUidThreshold(List<Player> players)
    {
        var uids = players.Select(p => p.Uid).Where(u => u >= 2_000_000_000).OrderBy(u => u).ToList();
        int bestGap = 0, threshold = 0;
        for (int i = 1; i < uids.Count; i++)
        {
            int gap = uids[i] - uids[i - 1];
            if (gap > bestGap) { bestGap = gap; threshold = uids[i]; }
        }
        if (bestGap < 500_000) return null;
        Log.Info($"Generated-player UID threshold: {threshold} (gap {bestGap:N0})");
        return threshold;
    }

    private Player? Parse(nint addr, byte[] b, DateOnly? gameDate, int dayBase)
    {
        // Deleted people (e.g. removed filler players) keep their vtable for a while but get id -1.
        if (BitConverter.ToInt32(b, _l.PlayerId) < 0) return null;

        // Women's football is not part of this tool: skip female players entirely.
        if ((b[_l.PlayerFemaleByte] & _l.PlayerFemaleMask) != 0)
        {
            Interlocked.Increment(ref _womenSkipped);
            Interlocked.Add(ref _womenHeightSum, BitConverter.ToInt16(b, _l.PlayerHeight));
            return null;
        }

        short ca = BitConverter.ToInt16(b, _l.PlayerCa);
        short pa = BitConverter.ToInt16(b, _l.PlayerPa);
        if (ca < 0 || ca > 200 || pa < -200 || pa > 200 || pa == 0) return null;

        var dob = new FmDate(BitConverter.ToInt16(b, _l.PlayerDobDay), BitConverter.ToInt16(b, _l.PlayerDobYear));
        if (!dob.IsValid) return null;

        var nation = GetNation((nint)BitConverter.ToInt64(b, _l.PlayerNation));
        if (nation == null) return null;

        // Current club: player -> team (first team, B team, U19...) -> club. Null = no club.
        nint teamPtr = (nint)BitConverter.ToInt64(b, _l.PlayerTeam);
        var club = MemoryReader.IsPlausiblePointer(teamPtr) ? GetClub(_m.ReadPointer(teamPtr + _l.TeamClub)) : null;
        var team = club != null ? GetTeam(teamPtr, club) : null;

        int value = BitConverter.ToInt32(b, _l.PlayerValue);

        var dobDate = dob.ToDate(dayBase);
        int? age = null;
        if (gameDate is DateOnly today && dobDate is DateOnly born)
        {
            int a = today.Year - born.Year;
            if (today < born.AddYears(a)) a--;
            age = a;
        }

        return new Player
        {
            Address = addr,
            Uid = BitConverter.ToInt32(b, _l.PlayerUid),
            InternalId = BitConverter.ToInt32(b, _l.PlayerId),
            FirstName = GetNameEntry((nint)BitConverter.ToInt64(b, _l.PlayerFirstName)) ?? "",
            SecondName = GetNameEntry((nint)BitConverter.ToInt64(b, _l.PlayerSecondName)) ?? "",
            CommonName = NullIfEmpty(GetNameEntry((nint)BitConverter.ToInt64(b, _l.PlayerCommonName))),
            FullName = NullIfEmpty(ReadLenString((nint)BitConverter.ToInt64(b, _l.PlayerFullName))),
            RawDateOfBirth = dob,
            DateOfBirth = dobDate,
            Age = age,
            Nation = nation,
            Club = club,
            Team = team,
            CurrentAbility = ca,
            PotentialAbility = pa,
            ValueBase = Math.Max(0, value),
            IsNotForSale = value == _l.ValueNotForSale,
            Attributes = new PlayerAttributes(b.AsSpan(_l.PlayerAttributes, AttributeCatalog.Count).ToArray()),
            PositionRatings = b.AsSpan(_l.PlayerPositions, Positions.Count).ToArray(),
            PersonalityRaw = b.AsSpan(_l.PlayerPersonality, 8).ToArray(),
            HeightCm = BitConverter.ToInt16(b, _l.PlayerHeight) is short h and >= 100 and <= 230 ? h : null,
            Contract = ReadContract((nint)BitConverter.ToInt64(b, _l.PlayerContract), dayBase)
        };
    }

    /// <summary>db::FULL_CONTRACT: weekly wage (base currency) and expiry date. Null if there is none.</summary>
    private Contract? ReadContract(nint p, int dayBase)
    {
        if (!MemoryReader.IsPlausiblePointer(p)) return null;
        int wage = _m.ReadInt32(p + _l.ContractWage, -1);
        if (wage < 0 || wage > 50_000_000) return null;
        var expiry = new FmDate(_m.ReadInt16(p + _l.ContractExpiryDay), _m.ReadInt16(p + _l.ContractExpiryDay + 2));
        return new Contract(wage, expiry.ToDate(dayBase));
    }

    /// <summary>db::TEAM: the team's own name (if FM gave it one) and its age limit (100 or more = none).</summary>
    private Team? GetTeam(nint p, Club club)
    {
        if (_l.TeamAgeLimit is not int ageOff) return null;
        return _teamCache.GetOrAdd(p, ptr =>
        {
            int limit = _m.ReadByte(ptr + ageOff);
            string? name = _l.TeamName is int n ? NullIfEmpty(ReadLenString(_m.ReadPointer(ptr + n))) : null;
            string? shortName = _l.TeamShortName is int s ? NullIfEmpty(ReadLenString(_m.ReadPointer(ptr + s))) : null;
            return new Team(ptr, club, name, shortName, limit is > 10 and < 30 ? limit : null);
        });
    }

    private Nation? GetNation(nint p)
    {
        if (!MemoryReader.IsPlausiblePointer(p)) return null;
        return _nationCache.GetOrAdd(p, ptr =>
        {
            if (_m.ReadPointer(ptr) != _vtNation) return null; // must really be a db::NATION
            var name = ReadLenString(_m.ReadPointer(ptr + _l.NationName));
            if (string.IsNullOrEmpty(name)) return null;
            return new Nation(ptr, _m.ReadInt32(ptr + _l.NationUid), name,
                ReadLenString(_m.ReadPointer(ptr + _l.NationShortName)),
                ReadLenString(_m.ReadPointer(ptr + _l.NationCode)),
                GetCurrency(_m.ReadPointer(ptr + _l.NationCurrency)));
        });
    }

    private Currency? GetCurrency(nint p)
    {
        if (!MemoryReader.IsPlausiblePointer(p) || _vtCurrency == 0) return null;
        return _currencyCache.GetOrAdd(p, ptr =>
        {
            if (_m.ReadPointer(ptr) != _vtCurrency) return null; // must really be a db::CURRENCY_RECORD
            var name = ReadLenString(_m.ReadPointer(ptr + _l.CurrencyName));
            float rate = _m.Read(ptr + _l.CurrencyRate, 0f);
            if (string.IsNullOrEmpty(name) || !(rate > 0f) || rate > 1_000_000f) return null;
            return new Currency(name, ReadLenString(_m.ReadPointer(ptr + _l.CurrencySymbol)), rate);
        });
    }

    /// <summary>All currencies seen in the last scan (via nations), e.g. to convert values to kroner.</summary>
    public IReadOnlyList<Currency> Currencies =>
        _currencyCache.Values.Where(c => c != null).Select(c => c!).Distinct().ToList();

    private Club? GetClub(nint p)
    {
        if (!MemoryReader.IsPlausiblePointer(p)) return null;
        return _clubCache.GetOrAdd(p, ptr =>
        {
            if (_m.ReadPointer(ptr) != _vtClub) return null; // must really be a db::CLUB
            var name = ReadLenString(_m.ReadPointer(ptr + _l.ClubName));
            if (string.IsNullOrEmpty(name)) return null;
            return new Club(ptr, _m.ReadInt32(ptr + _l.ClubUid), name,
                ReadLenString(_m.ReadPointer(ptr + _l.ClubShortName)),
                GetNation(_m.ReadPointer(ptr + _l.ClubNation)));
        });
    }

    /// <summary>First/second/common names are shared "name entry" objects: entry -> string.</summary>
    private string? GetNameEntry(nint entry)
    {
        if (!MemoryReader.IsPlausiblePointer(entry)) return null;
        return _nameEntryCache.GetOrAdd(entry, e => ReadLenString(_m.ReadPointer(e + _l.NameEntryString)));
    }

    /// <summary>
    /// FM's native strings: int32 byte length followed by UTF-8 bytes. One read covers short strings.
    /// </summary>
    private string? ReadLenString(nint p)
    {
        if (!MemoryReader.IsPlausiblePointer(p)) return null;
        Span<byte> head = stackalloc byte[68]; // "stackalloc" = temporary buffer on the stack, no garbage
        if (!_m.TryReadBytes(p, head, out _))
        {
            int len0 = _m.ReadInt32(p, -1);
            if (len0 < 0 || len0 > 1024) return null;
            var b0 = _m.ReadBytes(p + 4, len0);
            return b0 == null ? null : Encoding.UTF8.GetString(b0);
        }
        int len = BitConverter.ToInt32(head);
        if (len < 0 || len > 1024) return null;
        if (len <= 64) return Encoding.UTF8.GetString(head.Slice(4, len));
        var b = _m.ReadBytes(p + 4, len);
        return b == null ? null : Encoding.UTF8.GetString(b);
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
