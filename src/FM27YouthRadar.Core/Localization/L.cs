using System.Globalization;
using System.Text.Json;

namespace FM27YouthRadar.Core.Localization;

/// <summary>A language the app can be shown in: its code and its own name ("Deutsch", "中文").</summary>
public sealed record Language(string Code, string NativeName, string Culture)
{
    public override string ToString() => NativeName;
}

/// <summary>
/// Translations. The Danish text itself is the key: code writes L.T("Spillere"), XAML writes {l:T Spillere},
/// and i18n/&lt;code&gt;.json next to the .exe maps each Danish text to the chosen language.
/// Missing texts fall back to English, then to the Danish original, so nothing is ever blank.
/// Texts with numbers use .NET placeholders: L.F("{0} spillere", n).
/// </summary>
public static class L
{
    public static readonly IReadOnlyList<Language> Languages = new Language[]
    {
        new("en", "English", "en-GB"),   // the standard language: first in every list
        new("da", "Dansk", "da-DK"),
        new("es", "Español", "es-ES"),
        new("pt", "Português", "pt-BR"),
        new("de", "Deutsch", "de-DE"),
        new("fr", "Français", "fr-FR"),
        new("it", "Italiano", "it-IT"),
        new("tr", "Türkçe", "tr-TR"),
        new("zh", "中文（简体）", "zh-CN"),
        new("ru", "Русский", "ru-RU"),
    };

    private static Dictionary<string, string> _map = new();
    private static Dictionary<string, string> _english = new();

    public static Language Current { get; private set; } = Languages.First(l => l.Code == "da");
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("da-DK");
    public static bool IsDanish => Current.Code == "da";

    /// <summary>Raised after the language changed; the app then redraws every text.</summary>
    public static event Action? Changed;

    /// <summary>Folder with the translation files (i18n next to the .exe).</summary>
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "i18n");

    public static void SetLanguage(string? code)
    {
        var lang = Languages.FirstOrDefault(l => l.Code == code) ?? Languages[0];   // unknown or none: English
        _english = lang.Code == "da" ? new() : Load("en");
        _map = lang.Code switch { "da" => new(), "en" => _english, _ => Load(lang.Code) };
        Current = lang;
        Culture = CultureInfo.GetCultureInfo(lang.Culture);
        Changed?.Invoke();
    }

    private static Dictionary<string, string> Load(string code)
    {
        try
        {
            string file = Path.Combine(Folder, code + ".json");
            if (File.Exists(file))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? new();
        }
        catch (Exception ex) { Logging.Log.Warn($"Translations {code} unreadable: {ex.Message}"); }
        return new();
    }

    /// <summary>The text in the current language (the Danish text if there is no translation).</summary>
    public static string T(string danish)
    {
        if (_map.Count == 0 && _english.Count == 0) return danish;
        if (_map.TryGetValue(danish, out var t) && t.Length > 0) return t;
        if (_english.TryGetValue(danish, out var e) && e.Length > 0) return e;
        return danish;
    }

    /// <summary>A text with placeholders, filled in with the language's number format.</summary>
    public static string F(string danish, params object?[] args) => string.Format(Culture, T(danish), args);
}
