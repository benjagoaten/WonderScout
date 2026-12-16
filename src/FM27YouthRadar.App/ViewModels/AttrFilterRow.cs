using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// One attribute in the "Søg efter attributter" window: a minimum from 0 to 20 set with a slider.
/// 0 means "doesn't matter". Like FM's own player search.
/// </summary>
public sealed class AttrSearchItem : ObservableObject
{
    private readonly Action _changed;

    public AttrSearchItem(AttrInfo info, Action changed)
    {
        Info = info;
        _changed = changed;
    }

    public AttrInfo Info { get; }
    public string Name => Info.Name;

    private double _min;
    /// <summary>The slider value (0..20). Double because sliders work in doubles; always whole numbers.</summary>
    public double Min
    {
        get => _min;
        set
        {
            if (!Set(ref _min, Math.Round(Math.Clamp(value, 0, 20)))) return;
            OnPropertyChanged(nameof(MinText));
            OnPropertyChanged(nameof(IsActive));
            OnPropertyChanged(nameof(ChipText));
            _changed();
        }
    }

    public int MinValue => (int)_min;
    public bool IsActive => _min > 0;
    public string MinText => IsActive ? MinValue.ToString() : "–";
    public string ChipText => $"{Name} {MinValue}+";

    public bool Matches(Player p) => !IsActive || (p.Attributes is { } a && a[Info.Attr] >= MinValue);
}

/// <summary>A column in the attribute search window (Teknisk, Mental, Fysisk, Målmand, Skjulte).</summary>
public sealed record AttrSearchGroup(string Title, IReadOnlyList<AttrSearchItem> Items);
