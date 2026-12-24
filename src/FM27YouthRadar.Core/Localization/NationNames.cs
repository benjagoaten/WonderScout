using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.Core.Localization;

/// <summary>
/// Nation names in the app's language. The game's own database only has them in the language FM runs in, so a
/// Danish FM would show "Spanien" in an English WonderScout. Looked up by FM's nation id in i18n/nations.json
/// (made by tools/i18n/nations.js); a nation that isn't there keeps the game's name.
/// </summary>
public static class NationNames
{
    private static Dictionary<string, int>? _languages;           // language code -> place in each list
    private static Dictionary<int, string[]> _names = new();

    public static string Get(int uid, string gameName)
    {
        if (_languages == null) Load();
        return _names.TryGetValue(uid, out var n) && _languages!.TryGetValue(L.Current.Code, out int i) && i < n.Length && n[i].Length > 0
            ? n[i] : gameName;
    }

    private static void Load()
    {
        var languages = new Dictionary<string, int>();
        try
        {
            string file = Path.Combine(L.Folder, "nations.json");
            if (File.Exists(file))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                int k = 0;
                foreach (var l in doc.RootElement.GetProperty("languages").EnumerateArray()) languages[l.GetString()!] = k++;
                var names = new Dictionary<int, string[]>();
                foreach (var n in doc.RootElement.GetProperty("nations").EnumerateObject())
                    names[int.Parse(n.Name)] = n.Value.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
                _names = names;
            }
        }
        catch (Exception ex) { Log.Warn($"nations.json unreadable: {ex.Message}"); }
        _languages = languages;
    }
}
