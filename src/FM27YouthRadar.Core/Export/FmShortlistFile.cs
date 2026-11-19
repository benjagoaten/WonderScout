using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FM27YouthRadar.Core.Export;

/// <summary>
/// Writes a player shortlist as an FM27 ".fmf" file that FM can load (Rekruttering → Shortlists → Indlæs).
///
/// Layout, worked out from FM27's own .fmf files (tactics, database setups) and the FM26 shortlist reader in
/// github.com/chilliesdev/fmseasonhub-re (lista_fmf.py):
///
///   container  "\x02\x01afe." u16 8, u8 0, u64 sectionSize, 11 00 00 00 00 00 00 00 03      (26 bytes)
///   members    each: u32 16, u32 16, 16-byte AES key, 16-byte IV, AES-128-CTR( zstd(body) )
///              order on disk: _data/details.aom, image.img, &lt;name&gt;.slf
///   index      "\x02\x01fmf." 08 00 00, zstd( str root, u32 n, n×entry, u32 folders,
///              per folder: str name, u32 n, n×entry; u32 0 )
///              entry = str name, str ext, u64 offset, u64 storedSize, u64 plainSize, 16 bytes timestamps
///   .slf body  "\x03\x01fls." u16 version (2), u8 1, u32 saveId (the save game it was made in), str listName, u32 count, count × u32 player UID, u8 0
///   .aom body  "\x03\x01moa." 04 00, str "PLAYER_SHORTLIST_TYPE_HANDLER", str name, str "", ...
///
/// "str" = u32 byte length + UTF-8. The AES key sits right next to the data, so the "encryption" only hides it.
/// Confirmed against a shortlist FM27 saved itself ("test 12.fmf").
/// </summary>
public static class FmShortlistFile
{
    public const ushort DefaultSlfVersion = 2;   // confirmed from a shortlist FM27 saved itself

    private static readonly byte[] Timestamps = Convert.FromHexString("00096e88f1ffffff00096e88f1ffffff");

    public static byte[] Build(string listName, IReadOnlyList<int> playerUids, ushort slfVersion = DefaultSlfVersion, uint saveId = 0)
    {
        var slf = new Buf();
        slf.Bytes(0x03, 0x01, (byte)'f', (byte)'l', (byte)'s', (byte)'.');
        slf.U16(slfVersion); slf.Bytes(1); slf.U32(saveId);   // FM27 writes 02 00 | 01 | save id
        slf.Str(listName);
        slf.U32((uint)playerUids.Count);
        foreach (int uid in playerUids) slf.U32((uint)uid);
        slf.Bytes(0);   // FM27 ends the list with one extra 0 byte (without it FM says "kunne ikke hentes")

        var aom = new Buf();
        aom.Bytes(0x03, 0x01, (byte)'m', (byte)'o', (byte)'a', (byte)'.', 0x04, 0x00);
        aom.Str("PLAYER_SHORTLIST_TYPE_HANDLER");
        aom.Str(listName);
        aom.Str("");
        aom.Bytes(new byte[6]);
        aom.Bytes(Enumerable.Repeat((byte)0xFF, 16).ToArray());
        aom.Str("FM27 Youth Radar");
        aom.Bytes(0x02, 0x00, 0x01, 0x00, 0x02);
        aom.Bytes(0xFB, 0xA1, 0x8D, 0x46);                       // as in FM27's own files
        aom.Bytes(0x01, 0x00, 0x10, 0x01, 0x0B);
        aom.Bytes(RandomNumberGenerator.GetBytes(8));             // per-file id

        var img = new byte[] { 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0 }; // "no picture"

        // members in the order FM writes them
        var parts = new (string Folder, string Name, string Ext, byte[] Body)[]
        {
            ("_data", "details", ".aom", aom.ToArray()),
            ("", "image", ".img", img),
            ("", listName, ".slf", slf.ToArray()),
        };

        var data = new Buf();
        var entries = new List<(string Folder, string Name, string Ext, long Off, long Stored, long Plain)>();
        foreach (var p in parts)
        {
            long off = data.Length;
            byte[] stored = Seal(Zstd.Frame(p.Body));
            data.Bytes(stored);
            entries.Add((p.Folder, p.Name, p.Ext, off, stored.Length, p.Body.Length));
        }

        var index = new Buf();
        index.Str(listName);
        var root = entries.Where(e => e.Folder == "").ToList();
        index.U32((uint)root.Count);
        foreach (var e in root) Entry(index, e.Name, e.Ext, e.Off, e.Stored, e.Plain);
        var folders = entries.Where(e => e.Folder != "").GroupBy(e => e.Folder).ToList();
        index.U32((uint)folders.Count);
        foreach (var f in folders)
        {
            index.Str(f.Key);
            index.U32((uint)f.Count());
            foreach (var e in f) Entry(index, e.Name, e.Ext, e.Off, e.Stored, e.Plain);
            index.U32(0);
        }

        var file = new Buf();
        file.Bytes(0x02, 0x01, (byte)'a', (byte)'f', (byte)'e', (byte)'.', 0x08, 0x00, 0x00);
        file.U64((ulong)(26 + data.Length - 9));
        file.Bytes(0x11, 0, 0, 0, 0, 0, 0, 0, 0x03);
        file.Bytes(data.ToArray());
        file.Bytes(0x02, 0x01, (byte)'f', (byte)'m', (byte)'f', (byte)'.', 0x08, 0x00, 0x00);
        file.Bytes(Zstd.Frame(index.ToArray()));
        return file.ToArray();
    }

    private static void Entry(Buf b, string name, string ext, long off, long stored, long plain)
    {
        b.Str(name); b.Str(ext);
        b.U64((ulong)off); b.U64((ulong)stored); b.U64((ulong)plain);
        b.Bytes(Timestamps);
    }

    /// <summary>u32 16, u32 16, key, IV, then AES-128 in counter mode (big-endian 128-bit counter starting at the IV).</summary>
    private static byte[] Seal(byte[] plain)
    {
        byte[] key = RandomNumberGenerator.GetBytes(16), iv = RandomNumberGenerator.GetBytes(16);
        var outp = new Buf();
        outp.U32(16); outp.U32(16); outp.Bytes(key); outp.Bytes(iv);
        using var aes = Aes.Create();
        aes.Key = key;
        var counter = (byte[])iv.Clone();
        var stream = new byte[16];
        var cipher = new byte[plain.Length];
        for (int i = 0; i < plain.Length; i += 16)
        {
            aes.EncryptEcb(counter, stream, PaddingMode.None);
            for (int j = 0; j < 16 && i + j < plain.Length; j++) cipher[i + j] = (byte)(plain[i + j] ^ stream[j]);
            for (int k = 15; k >= 0 && ++counter[k] == 0; k--) { } // +1, big-endian
        }
        outp.Bytes(cipher);
        return outp.ToArray();
    }

    /// <summary>A minimal, valid zstd frame with the data stored as-is ("raw blocks"); any zstd reader accepts it.</summary>
    private static class Zstd
    {
        public static byte[] Frame(byte[] data)
        {
            var b = new Buf();
            b.Bytes(0x28, 0xB5, 0x2F, 0xFD);
            b.Bytes(0xA0);                      // single segment, 4-byte content size, no checksum
            b.U32((uint)data.Length);
            const int max = 128 * 1024;
            int pos = 0;
            do
            {
                int n = Math.Min(max, data.Length - pos);
                bool last = pos + n >= data.Length;
                uint header = (uint)(n << 3) | (last ? 1u : 0u); // block type 0 = raw
                b.Bytes((byte)header, (byte)(header >> 8), (byte)(header >> 16));
                b.Bytes(data.AsSpan(pos, n).ToArray());
                pos += n;
            } while (pos < data.Length);
            return b.ToArray();
        }
    }

    private sealed class Buf
    {
        private readonly MemoryStream _m = new();
        public long Length => _m.Length;
        public void Bytes(params byte[] b) => _m.Write(b);
        public void U16(ushort v) { Span<byte> s = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(s, v); _m.Write(s); }
        public void U32(uint v) { Span<byte> s = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(s, v); _m.Write(s); }
        public void U64(ulong v) { Span<byte> s = stackalloc byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(s, v); _m.Write(s); }
        public void Str(string s) { var b = Encoding.UTF8.GetBytes(s); U32((uint)b.Length); _m.Write(b); }
        public byte[] ToArray() => _m.ToArray();
    }
}
