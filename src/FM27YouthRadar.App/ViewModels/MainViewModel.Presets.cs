using FM27YouthRadar.Core.Localization;
using FM27YouthRadar.App.Mvvm;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// A ready-made attribute search for one role (shown as a button at the top of the attribute window).
/// Each preset is "at least 12" in the role's core attributes and "at least 10" in the supporting ones,
/// and it sets the age to 15–17, so it finds youngsters who already look like that role.
/// </summary>
public sealed class AttrPreset(string name, Attr[] twelve, Attr[] ten) : ObservableObject
{
    public string Name => L.T(name);
    public IReadOnlyDictionary<Attr, int> Minimums { get; } =
        twelve.Select(a => (a, 12)).Concat(ten.Select(a => (a, 10))).ToDictionary(x => x.a, x => x.Item2);

    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public string Tooltip =>
        L.F("Mindst {0}: {1}", 12, string.Join(", ", Minimums.Where(m => m.Value == 12).Select(m => Danish(m.Key)))) + "\n" +
        L.F("Mindst {0}: {1}", 10, string.Join(", ", Minimums.Where(m => m.Value == 10).Select(m => Danish(m.Key)))) + "\n" +
        L.F("Alder {0}–{1}", 15, 17);

    private static string Danish(Attr a) => AttributeCatalog.All.First(x => x.Attr == a).Name;
}

public sealed partial class MainViewModel
{
    public const int PresetMinAge = 15, PresetMaxAge = 17;

    public IReadOnlyList<AttrPreset> AttrPresets { get; } = new AttrPreset[]
    {
        new("Målmand",
            new[] { Attr.Reflexes, Attr.Agility, Attr.OneOnOnes },
            new[] { Attr.Handling, Attr.AerialReach, Attr.CommandOfArea, Attr.Positioning, Attr.Concentration, Attr.Decisions }),
        new("Midterforsvarer",
            new[] { Attr.Marking, Attr.Tackling, Attr.Positioning },
            new[] { Attr.Heading, Attr.JumpingReach, Attr.Pace, Attr.Anticipation, Attr.Concentration, Attr.Strength }),
        new("Back",
            new[] { Attr.Pace, Attr.Acceleration },
            new[] { Attr.Stamina, Attr.WorkRate, Attr.Tackling, Attr.Marking, Attr.Positioning, Attr.Crossing, Attr.Teamwork }),
        new("Wingback",
            new[] { Attr.Pace, Attr.Acceleration, Attr.Stamina },
            new[] { Attr.Crossing, Attr.Dribbling, Attr.WorkRate, Attr.OffTheBall, Attr.Teamwork, Attr.Tackling }),
        new("Defensiv midtbane",
            new[] { Attr.Positioning, Attr.Anticipation, Attr.Tackling },
            new[] { Attr.Teamwork, Attr.Concentration, Attr.Passing, Attr.WorkRate, Attr.Decisions, Attr.Stamina }),
        new("Central midtbane",
            new[] { Attr.Passing, Attr.FirstTouch, Attr.Vision },
            new[] { Attr.Decisions, Attr.Technique, Attr.Stamina, Attr.WorkRate, Attr.Teamwork, Attr.Composure }),
        new("Offensiv midtbane",
            new[] { Attr.Vision, Attr.Passing, Attr.Technique, Attr.FirstTouch },
            new[] { Attr.Composure, Attr.Flair, Attr.Decisions, Attr.OffTheBall, Attr.Dribbling, Attr.Acceleration }),
        new("Kant",
            new[] { Attr.Acceleration, Attr.Pace, Attr.Dribbling },
            new[] { Attr.Crossing, Attr.Technique, Attr.Flair, Attr.FirstTouch, Attr.OffTheBall, Attr.Agility }),
        new("Inverted kant",
            new[] { Attr.Acceleration, Attr.Dribbling, Attr.Finishing },
            new[] { Attr.Pace, Attr.Technique, Attr.OffTheBall, Attr.Composure, Attr.Flair, Attr.FirstTouch }),
        new("Angriber",
            new[] { Attr.Finishing, Attr.OffTheBall, Attr.Acceleration },
            new[] { Attr.Composure, Attr.Anticipation, Attr.Pace, Attr.FirstTouch, Attr.Technique, Attr.Dribbling }),
    };

    /// <summary>Click a preset: its minimums replace all sliders and the age is set to 15–17. Click it again to clear it.</summary>
    public ParamCommand ApplyPresetCommand => _applyPreset ??= new ParamCommand(o =>
    {
        if (o is not AttrPreset preset) return;
        bool turnOff = preset.IsSelected;

        _batchingAttrs = true;
        foreach (var item in AllAttrItems)
            item.Min = !turnOff && preset.Minimums.TryGetValue(item.Info.Attr, out int min) ? min : 0;
        _batchingAttrs = false;

        foreach (var p in AttrPresets) p.IsSelected = false;
        if (turnOff)
        {
            MinAge = MaxAge = "";
        }
        else
        {
            MinAge = PresetMinAge.ToString();
            MaxAge = PresetMaxAge.ToString();
            preset.IsSelected = true;
        }
        _presetApplying = true;
        AttrSearchChanged();
        _presetApplying = false;
    });
    private ParamCommand? _applyPreset;
    private bool _presetApplying;

    /// <summary>A slider moved by hand: the preset no longer describes the search, so it is un-highlighted.</summary>
    private void PresetEdited()
    {
        if (_presetApplying) return;
        foreach (var p in AttrPresets) p.IsSelected = false;
    }
}
