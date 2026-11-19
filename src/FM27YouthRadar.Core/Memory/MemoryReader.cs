using System.Text;
using FM27YouthRadar.Core.Native;
using Microsoft.Win32.SafeHandles;

namespace FM27YouthRadar.Core.Memory;

/// <summary>
/// Safe, typed, READ-ONLY access to another process's memory.
/// Every method returns false/null/fallback on failure instead of throwing, because
/// pointers into a live game can become invalid at any moment (the game frees objects).
/// </summary>
public sealed unsafe class MemoryReader
{
    private readonly SafeProcessHandle _handle;

    // User-mode address range on 64-bit Windows. Anything outside is certainly not a valid pointer.
    public const long MinUserAddress = 0x10000;
    public const long MaxUserAddress = 0x7FFF_FFFF_FFFF;

    internal MemoryReader(SafeProcessHandle handle) => _handle = handle;

    public static bool IsPlausiblePointer(nint p) => p >= MinUserAddress && p <= MaxUserAddress;

    // ---------------------------------------------------------------- raw bytes

    /// <summary>
    /// Reads into a caller-supplied buffer. Span&lt;byte&gt; is a "view" onto an array (or part of one)
    /// so we can reuse one big buffer for many reads without allocating.
    /// </summary>
    public bool TryReadBytes(nint address, Span<byte> buffer, out int bytesRead)
    {
        bytesRead = 0;
        if (buffer.Length == 0 || !IsPlausiblePointer(address)) return false;
        fixed (byte* p = buffer) // "fixed" pins the array so the garbage collector can't move it mid-call
        {
            bool ok = NativeMethods.ReadProcessMemory(_handle, address, p, buffer.Length, out nint read);
            bytesRead = (int)read;
            return ok && read == buffer.Length;
        }
    }

    public byte[]? ReadBytes(nint address, int count)
    {
        var buf = new byte[count];
        return TryReadBytes(address, buf, out _) ? buf : null;
    }

    // ---------------------------------------------------------------- primitives

    /// <summary>
    /// Generic read of any fixed-size value type (int, short, byte, long, float, or your own struct).
    /// "where T : unmanaged" = T must be plain data with no references, so we can copy raw bytes into it.
    /// </summary>
    public bool TryRead<T>(nint address, out T value) where T : unmanaged
    {
        T tmp = default;
        bool ok = IsPlausiblePointer(address) &&
                  NativeMethods.ReadProcessMemory(_handle, address, &tmp, sizeof(T), out nint read) &&
                  read == sizeof(T);
        value = ok ? tmp : default;
        return ok;
    }

    public T Read<T>(nint address, T fallback = default) where T : unmanaged
        => TryRead(address, out T v) ? v : fallback;

    public int ReadInt32(nint address, int fallback = 0) => Read(address, fallback);
    public short ReadInt16(nint address, short fallback = 0) => Read(address, fallback);
    public byte ReadByte(nint address, byte fallback = 0) => Read(address, fallback);
    public long ReadInt64(nint address, long fallback = 0) => Read(address, fallback);

    /// <summary>Reads an 8-byte pointer. Returns 0 if unreadable or implausible.</summary>
    public nint ReadPointer(nint address)
    {
        if (!TryRead(address, out long v)) return 0;
        var p = (nint)v;
        return IsPlausiblePointer(p) ? p : 0;
    }

    /// <summary>
    /// Follows a pointer chain like Cheat Engine: [[[base]+o1]+o2]+o3.
    /// Every offset except the last is dereferenced. Returns 0 if any link is broken.
    /// Example: FollowPointerChain(moduleBase + 0x1234, 0x10, 0x28, 0x8)
    /// </summary>
    public nint FollowPointerChain(nint baseAddress, params int[] offsets)
    {
        nint addr = ReadPointer(baseAddress);
        if (addr == 0) return 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            if (i == offsets.Length - 1) return addr + offsets[i];
            addr = ReadPointer(addr + offsets[i]);
            if (addr == 0) return 0;
        }
        return addr;
    }

    // ---------------------------------------------------------------- strings

    public string? ReadUtf16String(nint address, int maxChars)
    {
        if (maxChars <= 0) return string.Empty;
        var bytes = ReadBytes(address, maxChars * 2);
        if (bytes == null) return null;
        var s = Encoding.Unicode.GetString(bytes);
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }

    public string? ReadUtf8String(nint address, int maxBytes)
    {
        var bytes = ReadBytes(address, maxBytes);
        if (bytes == null) return null;
        int nul = Array.IndexOf(bytes, (byte)0);
        return Encoding.UTF8.GetString(bytes, 0, nul >= 0 ? nul : bytes.Length);
    }

    /// <summary>
    /// Reads a managed System.String created by IL2CPP (64-bit layout, standard across Unity versions):
    ///   +0x00 Il2CppClass* klass
    ///   +0x08 void* monitor
    ///   +0x10 int32 length (in UTF-16 chars)
    ///   +0x14 char[length] UTF-16 data
    /// Pass the pointer to the string OBJECT (what a C# field of type string holds).
    /// </summary>
    public string? ReadIl2CppString(nint stringObject, int maxLength = 512)
    {
        if (!IsPlausiblePointer(stringObject)) return null;
        if (!TryRead(stringObject + 0x10, out int len) || len < 0 || len > maxLength) return null;
        if (len == 0) return string.Empty;
        var bytes = ReadBytes(stringObject + 0x14, len * 2);
        return bytes == null ? null : Encoding.Unicode.GetString(bytes);
    }
}
