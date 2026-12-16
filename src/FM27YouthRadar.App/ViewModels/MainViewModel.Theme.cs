using FM27YouthRadar.Core.Localization;
using System.Windows.Media;
using FM27YouthRadar.App.Services;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// Themes (Indstillinger → Udseende). The standard is "Min klub": the colours of the club you picked
/// (Indstillinger or the welcome guide), taken from its logo. The others are fixed colour sets.
/// </summary>
public sealed partial class MainViewModel
{
    private IReadOnlyList<ThemeOption> _themeOptions = Array.Empty<ThemeOption>();
    /// <summary>"Min klub" first (with the club's own colours as its swatch), then the fixed themes.</summary>
    public IReadOnlyList<ThemeOption> ThemeOptions { get => _themeOptions; private set => Set(ref _themeOptions, value); }

    public string ThemeKey
    {
        get => _settings.Theme;
        set
        {
            if (value == null || value == _settings.Theme) return;
            _settings.Theme = value;
            _settings.Save();
            OnPropertyChanged();
            ApplyTheme();
        }
    }

    private Mvvm.RelayCommand? _openTheme;
    /// <summary>The club card in the sidebar opens Indstillinger (where the theme and club are chosen).</summary>
    public Mvvm.RelayCommand OpenThemeCommand => _openTheme ??= new Mvvm.RelayCommand(() => Page = 2);

    // ---- my club, shown at the top of the sidebar
    public string MyClubName => _myClub?.Name ?? L.T("Vælg din klub");
    public ImageSource? MyClubLogo => _myClub is { } c ? GraphicsLibrary.Current.Get(PictureKind.Club, c.Uid, 128) : null;
    public string ThemeName => _settings.Theme == ThemeManager.ClubKey
        ? L.T("Theme: klubfarver")
        : L.F("Theme: {0}", ThemeManager.Presets.FirstOrDefault(p => p.Key == _settings.Theme)?.Name ?? "Nattekamp");

    /// <summary>
    /// Recolours the app for the chosen theme and remembers the colours for the next start.
    /// After a scan (keepUntilKnown) a club whose logo isn't loaded yet keeps last time's colours instead of
    /// flashing to Nattekamp.
    /// </summary>
    public void ApplyTheme(bool keepUntilKnown = false)
    {
        var (a, b) = ThemeManager.Resolve(_settings.Theme, _settings.MyClubUid);
        bool known = _settings.Theme != ThemeManager.ClubKey || ThemeManager.ClubPalette(_settings.MyClubUid) != null;
        if (known || !keepUntilKnown || _settings.ThemeAccent == null)
        {
            if (a != ThemeManager.Accent || b != ThemeManager.Accent2) ThemeManager.Apply(a, b);
            if (known && (_settings.ThemeAccent != a.ToString() || _settings.ThemeAccent2 != b.ToString()))
            {
                _settings.ThemeAccent = a.ToString();
                _settings.ThemeAccent2 = b.ToString();
                _settings.Save();
            }
        }
        BuildThemeOptions();
    }

    private void BuildThemeOptions()
    {
        var club = ThemeManager.ClubPalette(_settings.MyClubUid);
        var mine = new ThemeOption(ThemeManager.ClubKey, "Min klub",
            _myClub != null ? L.F("Farverne fra {0}", _myClub.Name) : "Vælg din klub herunder",
            club?.A ?? ThemeManager.Presets[0].Accent, club?.B ?? ThemeManager.Presets[0].Accent2);
        ThemeOptions = new[] { mine }.Concat(ThemeManager.Presets).ToList();
        OnPropertyChanged(nameof(ThemeKey));
        OnPropertyChanged(nameof(ThemeName));
        OnPropertyChanged(nameof(MyClubName));
        OnPropertyChanged(nameof(MyClubLogo));
    }
}
