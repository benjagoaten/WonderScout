using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FM27YouthRadar.Core.Logging;
using FM27YouthRadar.Core.Memory;
using FM27YouthRadar.Core.Native;
using Microsoft.Win32.SafeHandles;

namespace FM27YouthRadar.Core.ProcessAttach;

public sealed record ModuleInfo(string Name, string Path, nint BaseAddress, int Size);

/// <summary>Result of an attach attempt. Either Process is set, or Error explains why not.</summary>
public sealed record AttachResult(GameProcess? Process, string? Error)
{
    public bool Success => Process != null;
}

/// <summary>
/// A read-only connection to the running Football Manager process.
/// IDisposable + "using" = the handle is closed automatically when you're done
/// (like a Lua __gc / __close metamethod, but deterministic).
/// </summary>
public sealed class GameProcess : IDisposable
{
    private readonly SafeProcessHandle _handle;

    public int Pid { get; }
    public string ProcessName { get; }
    public string ExePath { get; }
    public string InstallDirectory => Path.GetDirectoryName(ExePath) ?? "";
    public string? WindowTitle { get; }
    public DateTime? StartTime { get; }
    public IReadOnlyList<ModuleInfo> Modules { get; }
    public MemoryReader Memory { get; }

    private GameProcess(SafeProcessHandle handle, int pid, string name, string exePath,
        string? windowTitle, DateTime? startTime, IReadOnlyList<ModuleInfo> modules)
    {
        _handle = handle;
        Pid = pid;
        ProcessName = name;
        ExePath = exePath;
        WindowTitle = windowTitle;
        StartTime = startTime;
        Modules = modules;
        Memory = new MemoryReader(handle);
    }

    public ModuleInfo? FindModule(string name) =>
        Modules.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>True while the game is still running.</summary>
    public bool IsAlive =>
        !_handle.IsInvalid && !_handle.IsClosed &&
        NativeMethods.GetExitCodeProcess(_handle, out uint code) && code == NativeMethods.STILL_ACTIVE;

    public List<MemoryRegion> GetReadableRegions() => MemoryRegions.EnumerateReadable(_handle);

    public void Dispose() => _handle.Dispose();

    // =====================================================================================
    //  Attach
    // =====================================================================================

    /// <summary>
    /// Finds FM by process name (e.g. "fm"), or by window title as a fallback, or by explicit PID,
    /// then opens it with PROCESS_VM_READ | PROCESS_QUERY_INFORMATION only.
    /// </summary>
    public static AttachResult TryAttach(IEnumerable<string> processNames, string? windowTitleContains, int? pid = null)
    {
        Process? target = null;
        try
        {
            target = pid.HasValue ? FindByPid(pid.Value) : FindByName(processNames) ?? FindByWindowTitle(windowTitleContains);
        }
        catch (Exception ex)
        {
            Log.Error("Error while enumerating processes", ex);
        }

        if (target == null)
        {
            var msg = pid.HasValue
                ? $"No process with PID {pid} was found."
                : $"Football Manager is not running (looked for process names: {string.Join(", ", processNames)}" +
                  (windowTitleContains != null ? $"; window title containing \"{windowTitleContains}\")." : ").");
            Log.Warn(msg);
            return new AttachResult(null, msg);
        }

        using (target)
        {
            Log.Info($"Found candidate process '{target.ProcessName}' PID {target.Id}");

            var handle = NativeMethods.OpenProcess(NativeMethods.ReadOnlyAccess, false, target.Id);
            if (handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                var msg = $"OpenProcess (read-only) failed for PID {target.Id}: {new Win32Exception(err).Message} (code {err}). " +
                          (err == 5 ? "Access denied: if FM runs as Administrator, run this tool as Administrator too." : "");
                Log.Error(msg);
                handle.Dispose();
                return new AttachResult(null, msg);
            }

            if (NativeMethods.IsWow64Process(handle, out bool wow64) && wow64)
            {
                handle.Dispose();
                const string msg = "Target is a 32-bit process. FM27 should be 64-bit - wrong process?";
                Log.Error(msg);
                return new AttachResult(null, msg);
            }

            string exePath = QueryImagePath(handle) ?? "";
            var modules = EnumerateModules(handle);
            string? title = SafeGet(() => target.MainWindowTitle);
            DateTime? start = SafeGet<DateTime?>(() => target.StartTime);

            var gp = new GameProcess(handle, target.Id, target.ProcessName, exePath, title, start, modules);

            if (gp.FindModule("GameAssembly.dll") == null)
                Log.Warn("GameAssembly.dll is not loaded (yet). If the game is still starting, wait for the main menu and try again.");

            Log.Info($"Attached read-only to PID {gp.Pid}, exe='{exePath}', modules={modules.Count}");
            return new AttachResult(gp, null);
        }
    }

    private static Process? FindByPid(int pid)
    {
        try { return Process.GetProcessById(pid); } catch { return null; }
    }

    private static Process? FindByName(IEnumerable<string> names)
    {
        foreach (var raw in names)
        {
            var name = raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? raw[..^4] : raw;
            var procs = Process.GetProcessesByName(name);
            if (procs.Length == 0) continue;
            if (procs.Length > 1) Log.Warn($"{procs.Length} processes named '{name}' found, using the first one with a window.");
            var pick = procs.FirstOrDefault(p => SafeGet(() => p.MainWindowHandle) != 0) ?? procs[0];
            foreach (var p in procs) if (p != pick) p.Dispose();
            return pick;
        }
        return null;
    }

    private static Process? FindByWindowTitle(string? contains)
    {
        if (string.IsNullOrWhiteSpace(contains)) return null;
        Process? found = null;
        foreach (var p in Process.GetProcesses())
        {
            if (found == null && (SafeGet(() => p.MainWindowTitle) ?? "").Contains(contains, StringComparison.OrdinalIgnoreCase))
                found = p;
            else
                p.Dispose();
        }
        return found;
    }

    private static string? QueryImagePath(SafeProcessHandle handle)
    {
        var sb = new StringBuilder(1024);
        uint size = (uint)sb.Capacity;
        return NativeMethods.QueryFullProcessImageName(handle, 0, sb, ref size) ? sb.ToString() : null;
    }

    private static List<ModuleInfo> EnumerateModules(SafeProcessHandle handle)
    {
        // Right after game start the module list can be in flux (ERROR_PARTIAL_COPY), so retry a few times.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (!NativeMethods.EnumProcessModulesEx(handle, null, 0, out uint needed, NativeMethods.LIST_MODULES_ALL))
            {
                Thread.Sleep(100);
                continue;
            }

            var hMods = new nint[needed / (uint)IntPtr.Size + 16];
            if (!NativeMethods.EnumProcessModulesEx(handle, hMods, (uint)(hMods.Length * IntPtr.Size), out needed, NativeMethods.LIST_MODULES_ALL))
            {
                Thread.Sleep(100);
                continue;
            }

            int count = Math.Min(hMods.Length, (int)(needed / (uint)IntPtr.Size));
            var list = new List<ModuleInfo>(count);
            var sb = new StringBuilder(1024);
            for (int i = 0; i < count; i++)
            {
                sb.Clear();
                if (NativeMethods.GetModuleFileNameEx(handle, hMods[i], sb, (uint)sb.Capacity) == 0) continue;
                if (!NativeMethods.GetModuleInformation(handle, hMods[i], out var mi, (uint)Marshal.SizeOf<NativeMethods.MODULEINFO>())) continue;
                var path = sb.ToString();
                list.Add(new ModuleInfo(Path.GetFileName(path), path, mi.lpBaseOfDll, (int)mi.SizeOfImage));
            }
            return list;
        }

        Log.Warn($"EnumProcessModulesEx failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        return new List<ModuleInfo>();
    }

    private static T? SafeGet<T>(Func<T> f)
    {
        try { return f(); } catch { return default; }
    }
}
