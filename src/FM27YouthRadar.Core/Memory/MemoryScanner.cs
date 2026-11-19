using System.Diagnostics;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.Core.Memory;

/// <summary>
/// Fast bulk scanning: reads whole regions in big chunks (default 4 MB) into one reused buffer
/// and searches them in-process. This is what makes a 100k-player scan take seconds:
/// thousands of large reads instead of millions of tiny ones.
/// Milestone 2 adds wildcard signature (AOB) scanning on top of this.
/// </summary>
public sealed class MemoryScanner
{
    private readonly MemoryReader _reader;
    public int ChunkSize { get; init; } = 4 * 1024 * 1024; // "init" = can only be set when the object is created

    public MemoryScanner(MemoryReader reader) => _reader = reader;

    public sealed record ScanStats(int RegionsScanned, long BytesScanned, int FailedChunks, TimeSpan Elapsed);

    /// <summary>
    /// Finds every occurrence of an exact byte sequence. Returns absolute addresses in the game process.
    /// </summary>
    public List<nint> FindAll(ReadOnlySpan<byte> needle, IEnumerable<MemoryRegion> regions, int maxHits, out ScanStats stats)
    {
        var hits = new List<nint>();
        var sw = Stopwatch.StartNew();
        int regionCount = 0, failed = 0;
        long scanned = 0;
        int overlap = needle.Length - 1;
        var buffer = new byte[ChunkSize];

        foreach (var region in regions)
        {
            regionCount++;
            nint pos = region.BaseAddress;
            nint end = region.End;

            while (pos < end && hits.Count < maxHits)
            {
                int len = (int)Math.Min(ChunkSize, (long)(end - pos));
                if (len < needle.Length) break;

                var span = buffer.AsSpan(0, len);
                if (!ReadChunkTolerant(pos, span))
                {
                    failed++;
                }
                else
                {
                    scanned += len;
                    int offset = 0;
                    while (offset <= len - needle.Length)
                    {
                        int idx = span[offset..].IndexOf(needle); // vectorized (SIMD) search
                        if (idx < 0) break;
                        hits.Add(pos + offset + idx);
                        if (hits.Count >= maxHits) break;
                        offset += idx + 1;
                    }
                }

                if (pos + len >= end) break;
                pos += len - overlap; // overlap so matches across chunk borders are not missed
            }
            if (hits.Count >= maxHits) break;
        }

        stats = new ScanStats(regionCount, scanned, failed, sw.Elapsed);
        Log.Debug($"FindAll: {hits.Count} hits, {regionCount} regions, {scanned / 1048576} MB, {failed} failed chunks, {sw.ElapsedMilliseconds} ms");
        return hits;
    }

    /// <summary>
    /// Finds every 8-byte-aligned slot holding one of the given values (e.g. vtable addresses = "all objects
    /// of class X"). Regions are scanned in parallel on several threads, each with its own buffer.
    /// Returns value -> list of slot addresses (sorted).
    /// </summary>
    public Dictionary<long, List<nint>> FindQwords(IReadOnlyCollection<long> values, IEnumerable<MemoryRegion> regions, out ScanStats stats)
    {
        var sw = Stopwatch.StartNew();
        long min = values.Min(), max = values.Max();
        var set = values.ToHashSet();
        var results = new System.Collections.Concurrent.ConcurrentBag<(long Value, nint Slot)>();
        long scanned = 0;
        int failed = 0, regionCount = 0;
        int chunk = ChunkSize;

        Parallel.ForEach(
            regions,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) },
            () => new byte[chunk], // one buffer per worker thread
            (region, loopState, buffer) =>
            {
                Interlocked.Increment(ref regionCount);
                for (nint pos = region.BaseAddress; pos < region.End; pos += chunk)
                {
                    int len = (int)Math.Min(chunk, (long)(region.End - pos)) & ~7;
                    if (len <= 0) break;
                    var span = buffer.AsSpan(0, len);
                    if (!ReadChunkTolerant(pos, span)) { Interlocked.Increment(ref failed); continue; }
                    Interlocked.Add(ref scanned, len);
                    var q = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, long>(span);
                    for (int i = 0; i < q.Length; i++)
                    {
                        long v = q[i];
                        if (v < min || v > max || !set.Contains(v)) continue;
                        results.Add((v, pos + i * 8));
                    }
                }
                return buffer;
            },
            _ => { });

        var dict = values.ToDictionary(v => v, _ => new List<nint>());
        foreach (var (v, slot) in results) dict[v].Add(slot);
        foreach (var list in dict.Values) list.Sort();
        stats = new ScanStats(regionCount, scanned, failed, sw.Elapsed);
        Log.Info($"FindQwords: {results.Count} hits for {values.Count} values, {scanned / 1048576} MB in {sw.ElapsedMilliseconds} ms ({failed} failed chunks)");
        return dict;
    }

    /// <summary>
    /// Finds every 8-byte-aligned slot whose value lies in [low, high]. Used to answer
    /// "what points to this object?" (Cheat Engine's "find out what addresses point to this").
    /// Returns (slot address, value) pairs.
    /// </summary>
    public List<(nint Slot, nint Value)> FindPointersInRange(nint low, nint high, IEnumerable<MemoryRegion> regions, int maxHits)
    {
        var hits = new List<(nint, nint)>();
        var buffer = new byte[ChunkSize];
        long lo = low, hi = high;

        foreach (var region in regions)
        {
            nint pos = region.BaseAddress;
            nint end = region.End;
            while (pos < end && hits.Count < maxHits)
            {
                int len = (int)Math.Min(ChunkSize, (long)(end - pos)) & ~7;
                if (len <= 0) break;
                var span = buffer.AsSpan(0, len);
                if (ReadChunkTolerant(pos, span))
                {
                    var values = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, long>(span);
                    for (int i = 0; i < values.Length; i++)
                    {
                        long v = values[i];
                        if (v >= lo && v <= hi)
                        {
                            hits.Add((pos + i * 8, (nint)v));
                            if (hits.Count >= maxHits) break;
                        }
                    }
                }
                pos += len;
            }
            if (hits.Count >= maxHits) break;
        }
        return hits;
    }

    /// <summary>
    /// Reads a chunk; if the big read fails (a page was freed meanwhile), retries in 64 KB pieces
    /// and zero-fills the unreadable parts so the rest of the chunk is still usable.
    /// </summary>
    private bool ReadChunkTolerant(nint address, Span<byte> buffer)
    {
        if (_reader.TryReadBytes(address, buffer, out _)) return true;

        const int sub = 64 * 1024;
        bool any = false;
        for (int off = 0; off < buffer.Length; off += sub)
        {
            var part = buffer.Slice(off, Math.Min(sub, buffer.Length - off));
            if (_reader.TryReadBytes(address + off, part, out _)) any = true;
            else part.Clear();
        }
        return any;
    }
}
