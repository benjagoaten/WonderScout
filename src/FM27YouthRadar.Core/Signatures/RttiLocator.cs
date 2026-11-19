using System.Text;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.ProcessAttach;

namespace FM27YouthRadar.Core.Signatures;

/// <summary>
/// Finds C++ vtables in a native module by class NAME, using MSVC Run-Time Type Information (RTTI).
///
/// Why this is patch resilient: every polymorphic C++ class compiled by MSVC carries its mangled name,
/// e.g. ".?AVACTUAL_PLAYER@db@@" (= class db::ACTUAL_PLAYER). Addresses move with every patch,
/// the names almost never do. The chain we follow (all inside the module image):
///
///   TypeDescriptor   { void* vftable; void* spare; char name[] }       name found by text search
///   CompleteObjectLocator (COL, x64)
///       +0  int signature (=1)    +4 int offset (0 = primary base)
///       +12 int rva(TypeDescriptor)   +20 int rva(COL itself)
///   vtable[-1] = &COL   ->   vtable address = (address of that pointer) + 8
///
/// Every object of that class starts with the vtable address, so it can then be found on the heap.
/// </summary>
public sealed class RttiLocator
{
    private readonly GameProcess _game;
    private readonly ModuleInfo _module;
    private readonly List<(int Rva, byte[] Data, string Name)> _sections = new();

    public RttiLocator(GameProcess game, string moduleName)
    {
        _game = game;
        _module = game.FindModule(moduleName)
                  ?? throw new InvalidOperationException($"Module {moduleName} is not loaded in the game process.");
        LoadSections();
    }

    public ModuleInfo Module => _module;

    /// <summary>Returns the absolute vtable address for a mangled class name, or 0 if not found.</summary>
    public nint FindVtable(string mangledName)
    {
        nint vt = FindVtableInLoadedSections(mangledName);
        if (vt == 0 && !_executableLoaded)
        {
            Log.Info($"RTTI: {mangledName} not in data sections, also searching executable sections");
            _executableLoaded = true;
            LoadSections(executable: true);
            vt = FindVtableInLoadedSections(mangledName);
        }
        return vt;
    }

    private nint FindVtableInLoadedSections(string mangledName)
    {
        var nameBytes = Encoding.ASCII.GetBytes(mangledName + "\0");

        bool nameSeen = false;
        foreach (var (secRva, data, _) in _sections)
        {
            var span = data.AsSpan();
            for (int pos = 0; ;)
            {
                int k = span[pos..].IndexOf(nameBytes);
                if (k < 0) break;
                pos += k;
                nameSeen = true;

                // The name must be preceded by a zero byte (it is the start of the string, not a suffix).
                if (pos == 0 || data[pos - 1] == 0)
                {
                    int tdRva = secRva + pos - 0x10;
                    nint col = FindCompleteObjectLocator(tdRva);
                    nint vt = col == 0 ? 0 : FindPointerTo(col);
                    if (vt != 0)
                    {
                        nint vtable = vt + 8;
                        Log.Info($"RTTI: {mangledName} -> vtable {_module.Name}+0x{(long)(vtable - _module.BaseAddress):X}");
                        return vtable;
                    }
                }
                pos += 1;
            }
        }
        Log.Warn(nameSeen
            ? $"RTTI: class name {mangledName} found in {_module.Name}, but no vtable could be resolved"
            : $"RTTI: class name {mangledName} not found in {_module.Name}");
        return 0;
    }

    /// <summary>Reads the RTTI class name for any vtable address (diagnostics).</summary>
    public string? GetClassName(nint vtable)
    {
        nint col = _game.Memory.ReadPointer(vtable - 8);
        if (col == 0) return null;
        int tdRva = _game.Memory.ReadInt32(col + 12);
        return _game.Memory.ReadUtf8String(_module.BaseAddress + tdRva + 0x10, 256);
    }

    private nint FindCompleteObjectLocator(int tdRva)
    {
        var needle = BitConverter.GetBytes(tdRva);
        foreach (var (secRva, data, _) in _sections)
        {
            var span = data.AsSpan();
            for (int pos = 0; ;)
            {
                int k = span[pos..].IndexOf(needle);
                if (k < 0) break;
                pos += k;
                int c = pos - 12; // rvaTypeDescriptor sits at COL+12
                if (c >= 0 && (c & 3) == 0 && c + 24 <= data.Length &&
                    BitConverter.ToInt32(data, c) == 1 &&            // signature (x64)
                    BitConverter.ToInt32(data, c + 4) == 0 &&        // primary vtable
                    BitConverter.ToInt32(data, c + 20) == secRva + c) // self rva
                    return _module.BaseAddress + secRva + c;
                pos += 4;
            }
        }
        return 0;
    }

    private nint FindPointerTo(nint target)
    {
        var needle = BitConverter.GetBytes((long)target);
        foreach (var (secRva, data, _) in _sections)
        {
            var span = data.AsSpan();
            for (int pos = 0; ;)
            {
                int k = span[pos..].IndexOf(needle);
                if (k < 0) break;
                pos += k;
                if ((pos & 7) == 0) return _module.BaseAddress + secRva + pos;
                pos += 1;
            }
        }
        return 0;
    }

    /// <summary>
    /// Reads the PE section table and loads the sections where RTTI can live.
    /// FM27's game_plugin.dll has non-standard section names (the code is protected), so sections are
    /// chosen by their flags, not their names: all readable, non-executable sections first, and the
    /// executable ones only as a fallback if a class wasn't found there.
    /// </summary>
    private void LoadSections(bool executable = false)
    {
        const uint IMAGE_SCN_MEM_EXECUTE = 0x20000000;
        const uint IMAGE_SCN_MEM_READ = 0x40000000;
        var m = _game.Memory;
        nint b = _module.BaseAddress;
        int lfanew = m.ReadInt32(b + 0x3C);
        short numSections = m.ReadInt16(b + lfanew + 6);
        short optSize = m.ReadInt16(b + lfanew + 20);
        nint sec = b + lfanew + 24 + optSize;

        for (int i = 0; i < numSections; i++, sec += 40)
        {
            var nameBytes = m.ReadBytes(sec, 8);
            if (nameBytes == null) continue;
            string name = Encoding.ASCII.GetString(nameBytes).TrimEnd('\0');
            int vSize = m.ReadInt32(sec + 8);
            int vRva = m.ReadInt32(sec + 12);
            uint flags = (uint)m.ReadInt32(sec + 36);
            if ((flags & IMAGE_SCN_MEM_READ) == 0) continue;
            if (((flags & IMAGE_SCN_MEM_EXECUTE) != 0) != executable) continue;
            if (vSize <= 0) continue;

            var data = new byte[vSize];
            const int step = 1 << 20;
            for (int off = 0; off < vSize; off += step)
            {
                int n = Math.Min(step, vSize - off);
                if (!m.TryReadBytes(b + vRva + off, data.AsSpan(off, n), out _))
                    for (int p = 0; p < n; p += 4096) // tolerate unreadable pages
                        m.TryReadBytes(b + vRva + off + p, data.AsSpan(off + p, Math.Min(4096, n - p)), out _);
            }
            _sections.Add((vRva, data, name));
            Log.Info($"RTTI: loaded section '{name}' rva 0x{vRva:X} size {vSize / 1048576.0:F1} MB{(executable ? " (executable)" : "")}");
        }
        if (_sections.Count == 0) throw new InvalidOperationException($"No readable sections found in {_module.Name}");
    }

    private bool _executableLoaded;
}
