using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

public enum PictureKind { Person, Club, Nation }

/// <summary>
/// Finds faces, club logos and flags in your FM graphics folder, the same way FM does:
/// every pack has a config.xml with lines like
///   &lt;record from="face_2000018980" to="graphics/pictures/person/2000018980/portrait"/&gt;
///   &lt;record from="TCM1_496" to="graphics/pictures/club/496/logo"/&gt;
///   &lt;record from="TCM3_764" to="graphics/pictures/nation/764/logo"/&gt;   (flags)
/// "from" is a file in the config's folder, the number is the person/club/nation UID.
///
/// Face packs have ~500,000 lines, so:
///  - the index is compact: per folder we learn the naming pattern ("face_" + id) and store only the
///    folder number; odd names go into a small extra table
///  - the finished index is cached in %LOCALAPPDATA%\FM27YouthRadar\graphics-index.bin and reused
///    until a config.xml changes, so later starts take well under a second
/// Images are loaded on demand, shrunk to the size shown, and cached in memory.
/// </summary>
public sealed class GraphicsLibrary
{
    public static GraphicsLibrary Current { get; } = new();

    private const int CacheVersion = 3; // bump when the indexing rules change, so old caches are rebuilt
    private List<(string Folder, string Prefix)> _folders = new();
    private Dictionary<long, int> _index = new();              // (kind,id) -> folder number
    private Dictionary<long, string> _oddNames = new();        // (kind,id) -> full path without extension
    private readonly ConcurrentDictionary<(long, int), ImageSource?> _cache = new();

    public bool IsLoaded { get; private set; }
    public int Faces { get; private set; }
    public int ClubLogos { get; private set; }
    public int Flags { get; private set; }

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Sports Interactive", "Football Manager 27", "graphics");

    private static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FM27YouthRadar", "graphics-index.bin");

    private static long Key(PictureKind k, int id) => ((long)k << 32) | (uint)id;
    private static PictureKind KindOf(long key) => (PictureKind)(key >> 32);

    private static string ConfigListPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FM27YouthRadar", "graphics-configs.txt");

    /// <summary>
    /// Indexes all config.xml files below root (or loads the cached index if nothing changed).
    /// Walking a graphics folder with a million face files takes seconds, so the list of config files
    /// is remembered too; it is only re-walked when force is set ("Genindlæs") or when one of the top
    /// folders changed (a pack was added or removed).
    /// </summary>
    public void Load(string root, bool force = false)
    {
        var sw = Stopwatch.StartNew();
        var configs = force ? null : TryLoadConfigList(root);
        if (configs == null)
        {
            configs = Directory.Exists(root)
                ? Directory.EnumerateFiles(root, "config.xml", SearchOption.AllDirectories)
                    .Where(f => !Path.GetDirectoryName(f)!.Contains("iconfaces", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList()
                : new List<string>();
            SaveConfigList(root, configs);
        }
        if (configs.Count == 0) Log.Warn($"Graphics: no config.xml found below {root}");

        string signature = Signature(root, configs);
        bool fromCache = TryLoadCache(signature);
        if (!fromCache)
        {
            Build(configs);
            SaveCache(signature);
        }

        _cache.Clear();
        Faces = _index.Keys.Concat(_oddNames.Keys).Count(k => KindOf(k) == PictureKind.Person);
        ClubLogos = _index.Keys.Concat(_oddNames.Keys).Count(k => KindOf(k) == PictureKind.Club);
        Flags = _index.Keys.Concat(_oddNames.Keys).Count(k => KindOf(k) == PictureKind.Nation);
        IsLoaded = true;
        Log.Info($"Graphics: {Faces:N0} faces, {ClubLogos:N0} club logos, {Flags:N0} flags from {root} " +
                 $"in {sw.ElapsedMilliseconds} ms{(fromCache ? " (cached index)" : "")}");
    }

    /// <summary>Parses the config files line by line (much faster than one big regex on 46 MB).</summary>
    private void Build(List<string> configs)
    {
        var folders = new List<(string, string)>();
        var index = new Dictionary<long, int>(600_000);
        var odd = new Dictionary<long, string>();

        foreach (var cfg in configs)
        {
            var dir = Path.GetDirectoryName(cfg)!;
            int folderNo = -1;
            string? prefix = null;
            try
            {
                bool checkedFiles = false;
                foreach (var line in File.ReadLines(cfg))
                {
                    if (!TryParseRecord(line, out var from, out var kind, out var idText, out int id)) continue;

                    // Some packs ship extra configs whose pictures live elsewhere (e.g. the megapack's
                    // Federations\Config\config.xml). Only use a config if its first picture really exists.
                    if (!checkedFiles)
                    {
                        checkedFiles = true;
                        if (!PictureExists(Path.Combine(dir, from)))
                        {
                            Log.Info($"Graphics: skipping {cfg} (its pictures are not in that folder)");
                            break;
                        }
                    }

                    long key = Key(kind, id);
                    if (index.ContainsKey(key) || odd.ContainsKey(key)) continue; // first pack wins

                    // Learn this folder's naming pattern from its first record: prefix + id.
                    if (prefix == null && from.EndsWith(idText, StringComparison.Ordinal))
                    {
                        prefix = from[..^idText.Length];
                        folderNo = folders.Count;
                        folders.Add((dir, prefix));
                    }
                    if (prefix != null && from.Length == prefix.Length + idText.Length &&
                        from.StartsWith(prefix, StringComparison.Ordinal) && from.EndsWith(idText, StringComparison.Ordinal))
                        index[key] = folderNo;
                    else
                        odd[key] = Path.Combine(dir, from);
                }
            }
            catch (Exception ex) { Log.Warn($"Graphics: can't read {cfg}: {ex.Message}"); }
        }
        _folders = folders;
        _index = index;
        _oddNames = odd;
    }

    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp" };

    private static bool PictureExists(string basePath) => Extensions.Any(e => File.Exists(basePath + e));

    /// <summary>Reads one &lt;record from="..." to="graphics/pictures/KIND/ID/..."/&gt; line.</summary>
    private static bool TryParseRecord(string line, out string from, out PictureKind kind, out string idText, out int id)
    {
        from = idText = ""; kind = PictureKind.Person; id = 0;
        int f = line.IndexOf("from=\"", StringComparison.Ordinal);
        if (f < 0) return false;
        f += 6;
        int fEnd = line.IndexOf('"', f);
        int t = line.IndexOf("graphics/pictures/", StringComparison.OrdinalIgnoreCase);
        if (fEnd < 0 || t < 0) return false;
        t += 18;
        int slash = line.IndexOf('/', t);
        if (slash < 0) return false;
        var kindText = line.AsSpan(t, slash - t);
        if (kindText.Equals("person", StringComparison.OrdinalIgnoreCase)) kind = PictureKind.Person;
        else if (kindText.Equals("club", StringComparison.OrdinalIgnoreCase)) kind = PictureKind.Club;
        else if (kindText.Equals("nation", StringComparison.OrdinalIgnoreCase)) kind = PictureKind.Nation;
        else return false;
        int idEnd = line.IndexOf('/', slash + 1);
        if (idEnd < 0) return false;
        idText = line.Substring(slash + 1, idEnd - slash - 1);
        // newgen face packs (NG_Regens / NewGAN) write regens as "r-<uid>"
        if (idText.StartsWith("r-", StringComparison.OrdinalIgnoreCase)) idText = idText[2..];
        // only the main picture: portrait for people, logo for clubs and nations
        var what = line.AsSpan(idEnd + 1);
        if (!(what.StartsWith("portrait") || what.StartsWith("logo"))) return false;
        if (!int.TryParse(idText, out id)) return false;
        from = line.Substring(f, fEnd - f);
        return true;
    }

    // ------------------------------------------------------------------ remembered list of config files

    /// <summary>The root and the folders one and two levels below it (where packs live).</summary>
    private static IEnumerable<string> TopFolders(string root)
    {
        yield return root;
        foreach (var d1 in Directory.EnumerateDirectories(root))
        {
            yield return d1;
            foreach (var d2 in Directory.EnumerateDirectories(d1)) yield return d2;
        }
    }

    private static void SaveConfigList(string root, List<string> configs)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var lines = new List<string> { "v1", "R|" + root };
            lines.AddRange(TopFolders(root).Select(d => $"D|{Directory.GetLastWriteTimeUtc(d).Ticks}|{d}"));
            lines.AddRange(configs.Select(c => "C|" + c));
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigListPath)!);
            File.WriteAllLines(ConfigListPath, lines);
        }
        catch (Exception ex) { Log.Warn($"Could not save graphics config list: {ex.Message}"); }
    }

    /// <summary>The remembered config list, or null if the top folders changed (then a full walk is needed).</summary>
    private static List<string>? TryLoadConfigList(string root)
    {
        try
        {
            if (!File.Exists(ConfigListPath)) return null;
            var lines = File.ReadAllLines(ConfigListPath);
            if (lines.Length < 2 || lines[0] != "v1" || lines[1] != "R|" + root) return null;
            var configs = new List<string>();
            foreach (var line in lines.Skip(2))
            {
                if (line.StartsWith("D|"))
                {
                    var parts = line.Split('|', 3);
                    if (!Directory.Exists(parts[2]) || Directory.GetLastWriteTimeUtc(parts[2]).Ticks.ToString() != parts[1])
                        return null; // a pack folder changed
                }
                else if (line.StartsWith("C|")) configs.Add(line[2..]);
            }
            return configs.All(File.Exists) ? configs : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ disk cache

    private static string Signature(string root, List<string> configs)
    {
        var sb = new StringBuilder().Append(CacheVersion).Append('|').Append(root);
        foreach (var c in configs)
        {
            var fi = new FileInfo(c);
            sb.Append('|').Append(c).Append(':').Append(fi.Length).Append(':').Append(fi.LastWriteTimeUtc.Ticks);
        }
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private bool TryLoadCache(string signature)
    {
        try
        {
            if (!File.Exists(CachePath)) return false;
            using var br = new BinaryReader(File.OpenRead(CachePath), Encoding.UTF8);
            if (br.ReadString() != signature) return false;
            int nf = br.ReadInt32();
            var folders = new List<(string, string)>(nf);
            for (int i = 0; i < nf; i++) folders.Add((br.ReadString(), br.ReadString()));
            int ni = br.ReadInt32();
            var index = new Dictionary<long, int>(ni);
            for (int i = 0; i < ni; i++) index[br.ReadInt64()] = br.ReadInt32();
            int no = br.ReadInt32();
            var odd = new Dictionary<long, string>(no);
            for (int i = 0; i < no; i++) odd[br.ReadInt64()] = br.ReadString();
            (_folders, _index, _oddNames) = (folders, index, odd);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Graphics cache unreadable, rebuilding: {ex.Message}");
            return false;
        }
    }

    private void SaveCache(string signature)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            using var bw = new BinaryWriter(File.Create(CachePath), Encoding.UTF8);
            bw.Write(signature);
            bw.Write(_folders.Count);
            foreach (var (folder, prefix) in _folders) { bw.Write(folder); bw.Write(prefix); }
            bw.Write(_index.Count);
            foreach (var kv in _index) { bw.Write(kv.Key); bw.Write(kv.Value); }
            bw.Write(_oddNames.Count);
            foreach (var kv in _oddNames) { bw.Write(kv.Key); bw.Write(kv.Value); }
        }
        catch (Exception ex) { Log.Warn($"Could not save graphics cache: {ex.Message}"); }
    }

    // ------------------------------------------------------------------ images

    /// <summary>Returns the image at the requested pixel width (cached), or null if there is none.</summary>
    public ImageSource? Get(PictureKind kind, int id, int decodeWidth)
    {
        if (!IsLoaded || id <= 0) return null;
        long key = Key(kind, id);
        return _cache.GetOrAdd((key, decodeWidth), _ => LoadImage(key, decodeWidth));
    }

    /// <summary>The picture's file on disk (for the HTML report), or null if there is none.</summary>
    public string? GetPath(PictureKind kind, int id)
    {
        if (!IsLoaded || id <= 0) return null;
        var basePath = BasePath(Key(kind, id));
        return basePath == null ? null : Extensions.Select(e => basePath + e).FirstOrDefault(File.Exists);
    }

    private string? BasePath(long key)
    {
        if (_index.TryGetValue(key, out int folderNo))
        {
            var (folder, prefix) = _folders[folderNo];
            return Path.Combine(folder, prefix + (uint)(key & 0xFFFFFFFF));
        }
        return _oddNames.TryGetValue(key, out var p) ? p : null;
    }

    private ImageSource? LoadImage(long key, int decodeWidth)
    {
        string? basePath = BasePath(key);
        if (basePath == null) return null;

        foreach (var ext in Extensions)
        {
            var file = basePath + ext;
            if (!File.Exists(file)) continue;
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(file);
                img.DecodePixelWidth = decodeWidth;  // keep memory low: decode at display size
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                img.EndInit();
                img.Freeze(); // frozen = usable from any thread
                return img;
            }
            catch (Exception ex)
            {
                Log.Warn($"Graphics: can't load {file}: {ex.Message}");
                return null;
            }
        }
        return null;
    }
}
