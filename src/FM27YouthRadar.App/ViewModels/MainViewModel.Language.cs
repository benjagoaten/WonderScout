using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// A currency in the currency dropdown. Code is a nation that uses it (stored in settings, e.g. "DEN").
/// A class, not a record: every new list has new items, so the dropdown always shows the new list's text.
/// </summary>
public sealed class CurrencyChoice(string code, string label)
{
    public string Code { get; } = code;
    public string Label { get; } = label;
    public override string ToString() => Label;
}

/// <summary>
/// Language and currency (Indstillinger → Visning). Changing the language redraws the whole app at once:
/// the XAML texts follow by themselves ({l:T ...}), and here the view model rebuilds everything it made
/// from text (rows, lists, labels).
/// </summary>
public sealed partial class MainViewModel
{
    public IReadOnlyList<Language> Languages => L.Languages;

    /// <summary>The version whose "What's new" was last shown.</summary>
    public string? LastSeenVersion
    {
        get => _settings.LastSeenVersion;
        set { if (_settings.LastSeenVersion == value) return; _settings.LastSeenVersion = value; _settings.Save(); }
    }

    /// <summary>The welcome guide has been seen (it shows by itself only until then).</summary>
    public bool WelcomeDone
    {
        get => _settings.WelcomeDone;
        set { if (_settings.WelcomeDone == value) return; _settings.WelcomeDone = value; _settings.Save(); OnPropertyChanged(); }
    }

    public string LanguageCode
    {
        get => L.Current.Code;
        set
        {
            if (value == null || value == L.Current.Code) return;
            _settings.Language = value;
            _settings.Save();
            L.SetLanguage(value);   // raises L.Changed → OnLanguageChanged
        }
    }

    /// <summary>Called once from the constructor.</summary>
    private void HookLanguage() => L.Changed += OnLanguageChanged;

    private void OnLanguageChanged()
    {
        // lists whose items are plain text: new lists, same choices
        var pos = _position?.Group;
        PositionChoices = NewPositionChoices();
        _position = PositionChoices.FirstOrDefault(c => c.Group == pos) ?? PositionChoices[0];
        AttrSearchGroups = BuildAttrSearch();

        if (!IsConnected) ConnectionText = L.T("Ikke forbundet");
        if (_lastOutcome == null) ScanInfo = L.T("Ikke scannet endnu");
        GraphicsText();
        ScanTexts();
        RebuildRows();          // rows, year groups, shortlists, transfer targets
        BuildCurrencyChoices();
        BuildThemeOptions();
        OnPropertyChanged(string.Empty);   // every other text on the view model
    }

    // ---------------------------------------------------------------- currency

    private IReadOnlyList<CurrencyChoice> _currencyChoices = Array.Empty<CurrencyChoice>();
    /// <summary>Before a scan: the common ones. After a scan: every currency in the game.</summary>
    public IReadOnlyList<CurrencyChoice> CurrencyChoices { get => _currencyChoices; private set => Set(ref _currencyChoices, value); }

    private CurrencyChoice? _selectedCurrency;
    /// <summary>The dropdown's choice. Null from the dropdown (while its list is swapped) is ignored.</summary>
    public CurrencyChoice? SelectedCurrency
    {
        get => _selectedCurrency;
        set
        {
            if (value == null || ReferenceEquals(value, _selectedCurrency)) return;
            _selectedCurrency = value;
            OnPropertyChanged();
            CurrencyNation = value.Code;
        }
    }

    /// <summary>New list, then the matching item of the new list is selected (an unknown code gets its own entry).</summary>
    private void SetCurrencyChoices(List<CurrencyChoice> list)
    {
        string current = (CurrencyNation ?? "").Trim();
        var pick = list.FirstOrDefault(c => string.Equals(c.Code, current, StringComparison.OrdinalIgnoreCase));
        if (pick == null && current.Length > 0) list.Insert(0, pick = new CurrencyChoice(current, current));
        CurrencyChoices = list;
        _selectedCurrency = pick ?? list.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedCurrency));
        if (_selectedCurrency != null && _selectedCurrency.Code != current) CurrencyNation = _selectedCurrency.Code;
    }

    private static List<CurrencyChoice> StandardCurrencies() => new()
    {
        new("DEN", L.T("Danske kroner (kr.)")),
        new("ENG", L.T("Britiske pund (£)")),
        new("ESP", L.T("Euro (€)")),
        new("USA", L.T("Amerikanske dollar ($)")),
        new("SWE", L.T("Svenske kroner (kr)")),
        new("NOR", L.T("Norske kroner (kr)")),
    };

    /// <summary>
    /// One choice per currency the game knows (from the scanned players' nations). The stored nation keeps
    /// its own entry, so the choice doesn't jump to another country with the same currency.
    /// </summary>
    private void BuildCurrencyChoices()
    {
        if (_lastResult == null) { SetCurrencyChoices(StandardCurrencies()); return; }
        string current = (CurrencyNation ?? "").Trim();
        var choices = _lastResult.Players.Select(p => p.Nation)
            .Where(n => n?.Code != null && n.Currency != null)
            .DistinctBy(n => n!.Code, StringComparer.OrdinalIgnoreCase)
            .Select(n => n!)
            .GroupBy(n => (n.Currency!.Name, n.Currency.Symbol))
            .Select(g =>
            {
                var n = g.FirstOrDefault(x => string.Equals(x.Code, current, StringComparison.OrdinalIgnoreCase))
                        ?? g.OrderBy(x => x.Code).First();
                string sym = string.IsNullOrWhiteSpace(g.Key.Symbol) ? "" : $" ({g.Key.Symbol!.Trim()})";
                return new CurrencyChoice(n.Code!, g.Key.Name + sym);
            })
            .OrderBy(c => c.Label, StringComparer.Create(L.Culture, true))
            .ToList();
        SetCurrencyChoices(choices.Count > 0 ? choices : StandardCurrencies());
    }

    /// <summary>Numbers typed in boxes: "2,5" and "2.5" both mean two and a half, whatever the language.</summary>
    private static double? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Trim().Replace(" ", "").Replace(',', '.');
        return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
            ? v : null;
    }
}
