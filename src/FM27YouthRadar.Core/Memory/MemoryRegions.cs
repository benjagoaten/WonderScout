using FM27YouthRadar.Core.Native;
using Microsoft.Win32.SafeHandles;

namespace FM27YouthRadar.Core.Memory;

public enum RegionKind { Private, Mapped, Image, Other }

/// <summary>
/// One contiguous block of committed memory in the game. "record" = a small immutable data class
/// with value equality and a nice ToString(), roughly a frozen Lua table with fixed fields.
/// </summary>
public sealed record MemoryRegion(nint BaseAddress, long Size, uint Protect, RegionKind Kind)
{
    public nint End => BaseAddress + (nint)Size;
    public bool IsWritable => (Protect & (NativeMethods.PAGE_READWRITE | NativeMethods.PAGE_WRITECOPY |
                                          NativeMethods.PAGE_EXECUTE_READWRITE | NativeMethods.PAGE_EXECUTE_WRITECOPY)) != 0;
}

public static class MemoryRegions
{
    /// <summary>Walks the whole user address space with VirtualQueryEx and returns readable committed regions.</summary>
    internal static List<MemoryRegion> EnumerateReadable(SafeProcessHandle handle)
    {
        var result = new List<MemoryRegion>(4096);
        nint addr = (nint)MemoryReader.MinUserAddress;
        int mbiSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORY_BASIC_INFORMATION>();

        while ((long)addr < MemoryReader.MaxUserAddress)
        {
            if (NativeMethods.VirtualQueryEx(handle, addr, out var mbi, mbiSize) == 0) break;

            if (mbi.State == NativeMethods.MEM_COMMIT && NativeMethods.IsReadable(mbi.Protect))
            {
                var kind = mbi.Type switch
                {
                    NativeMethods.MEM_PRIVATE => RegionKind.Private,
                    NativeMethods.MEM_MAPPED => RegionKind.Mapped,
                    NativeMethods.MEM_IMAGE => RegionKind.Image,
                    _ => RegionKind.Other
                };
                result.Add(new MemoryRegion(mbi.BaseAddress, (long)mbi.RegionSize, mbi.Protect, kind));
            }

            nint next = mbi.BaseAddress + mbi.RegionSize;
            if (next <= addr) break; // safety against infinite loop
            addr = next;
        }
        return result;
    }
}
