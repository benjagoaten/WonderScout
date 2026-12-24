using FM27YouthRadar.Core.Localization;
using System.Windows.Media;
using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Analysis;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// One player as shown in the app: the data plus ready-to-show texts, colours and pictures.
/// Pictures are loaded lazily (only for rows you actually scroll to) and bound with IsAsync in XAML,
/// so the list never waits on the disk.
/// </summary>
public sealed class PlayerRow : Mvvm.ObservableObject
{
    private readonly Currency? _currency;

    private bool _isChecked;
    /// <summary>Ticked with the little circle at the left of the row (multi-select for shortlists).</summary>
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    public PlayerRow(Player p, Currency? currency, TalentResult talent, double? clubStrength = null)
    {
        Player = p;
        _currency = currency;
        ClubStrength = clubStrength;
        ValueText = MoneyFormat.Value(p, currency);
        ValueSort = MoneyFormat.SortKey(p, currency);
        Talent = talent;
        Tier = Core.Analysis.Talent.TierFromScore(talent.Score);
    }

    // ---- Milestone 5: discoveries and club reputation
    public bool IsWonderkid => Discoveries.IsWonderkid(Player, Talent.Score);
    public bool IsHiddenGem => Discoveries.IsHiddenGem(Player, Talent.Score, ClubStrength);
    /// <summary>Average CA of the club's 15 best players (see Core ClubStrength); null without a club.</summary>
    public double? ClubStrength { get; }
    /// <summary>"Wonderkid", "Skjult perle" or both, for notifications and the card.</summary>
    public string DiscoveryText => L.T((IsWonderkid, IsHiddenGem) switch
    {
        (true, true) => "Wonderkid · skjult perle",
        (true, false) => "Wonderkid",
        (false, true) => "Skjult perle",
        _ => ""
    });
    public string ClubStrengthText => ClubStrength is double s ? $"{Core.Analysis.ClubStrength.Label(s)} ({s:0})" : "–";

    // ---- Milestone 4: talent score
    public TalentResult Talent { get; }
    public double Score => Talent.Score;
    public string ScoreText => Talent.Score.ToString("0");
    /// <summary>The parts of the score for the profile card (bar width out of 150 px).</summary>
    public IReadOnlyList<ScorePartRow> ScoreParts =>
        Talent.Parts.Select(x => new ScorePartRow(x, Talent.Parts.Sum(y => y.Weight))).ToList();

    // ---- Milestone 3: position, body, contract, attributes
    public string PositionText => Player.PositionText;
    /// <summary>Only the best position, for the narrow table column ("OM(V)"); the card shows all.</summary>
    public string MainPosition => Player.PositionText.Split(", ")[0];
    public string HeightText => Player.HeightCm is int h ? $"{h} cm" : "?";
    public string FootText
    {
        get
        {
            if (Player.Attributes is not { } a) return "?";
            int l = a[Attr.LeftFoot], r = a[Attr.RightFoot];
            return l == r ? L.F("Begge: {0}", PlayerAttributes.FootLabel(l))
                 : r > l ? L.F("Højre ({0})", PlayerAttributes.FootLabel(r).ToLower(L.Culture))
                 : L.F("Venstre ({0})", PlayerAttributes.FootLabel(l).ToLower(L.Culture));
        }
    }
    // Academy players without a real contract have an empty date (year 1900) and no wage.
    private bool HasContract => Player.Contract is { } c && c.Expires is { Year: > 1950 };
    public string WageText => HasContract && Player.Contract is { } c && c.WeeklyWageBase > 0
        ? L.F("{0:N0} {1}/md.", (_currency?.FromBase(c.WeeklyWageBase) ?? c.WeeklyWageBase) * 52 / 12, _currency?.Symbol ?? "").Replace("  ", " ")
        : "–";
    public string ContractText => HasContract ? Player.Contract!.Expires!.Value.ToString("d", L.Culture) : L.T("Ingen kontrakt");
    public string QuickFacts => $"{PositionText} · {HeightText} · {FootText}";

    private IReadOnlyList<AttrColumn>? _attrColumns;
    /// <summary>Teknisk / Mental / Fysisk (+ Målmand for keepers) for the player panel.</summary>
    public IReadOnlyList<AttrColumn> AttrColumns => _attrColumns ??= BuildColumns();

    // ---- Udvikling: what to train and which traits suit him (Core DevelopmentAdvisor)
    private DevelopmentPlan? _plan;
    private bool _planDone;
    private DevelopmentPlan? Plan
    {
        get
        {
            if (!_planDone) { _plan = DevelopmentAdvisor.For(Player); _planDone = true; }
            return _plan;
        }
    }
    public IReadOnlyList<TrainingRow> TrainingTips => Plan?.Training.Select(t => new TrainingRow(t)).ToList() ?? new();
    public IReadOnlyList<TraitRow> GoodTraits => Plan?.Traits.Select(t => new TraitRow(t)).ToList() ?? new();
    public IReadOnlyList<TraitRow> AvoidTraits => Plan?.Avoid.Select(t => new TraitRow(t)).ToList() ?? new();
    public bool HasGoodTraits => Plan?.Traits.Count > 0;
    public bool HasAvoidTraits => Plan?.Avoid.Count > 0;
    public string DevelopmentNote => Plan?.Note ?? "";
    private IReadOnlySet<Attr> TrainAttrs => Plan?.TrainAttrs ?? new HashSet<Attr>();

    private IReadOnlyList<AttrCell>? _hidden;
    /// <summary>The hidden attributes (consistency, important matches, injury proneness...).</summary>
    public IReadOnlyList<AttrCell> HiddenAttrs => _hidden ??= Player.Attributes is { } a
        ? AttributeCatalog.All.Where(x => x.Group == AttrGroup.Hidden).Select(x => new AttrCell(x.Name, a[x.Attr])).ToList()
        : Array.Empty<AttrCell>();

    // Set pieces get their own "Dødbolde" block under Teknisk, like in FM.
    private static readonly Attr[] SetPieces = { Attr.Corners, Attr.LongThrows, Attr.FreeKicks, Attr.PenaltyTaking };
    // A keeper's first column in FM: the goalkeeping attributes plus these two.
    private static readonly Attr[] KeeperTechnical = { Attr.FirstTouch, Attr.Passing };

    /// <summary>
    /// The attribute columns laid out like FM's profile: Teknisk (+ Dødbolde), Mental, Fysisk (+ the feet).
    /// Keepers get Målmand instead of Teknisk. Attributes that matter most for the player's best
    /// position are marked (green stripe), like FM's role highlighting.
    /// </summary>
    private IReadOnlyList<AttrColumn> BuildColumns()
    {
        if (Player.Attributes is not { } a) return Array.Empty<AttrColumn>();
        var da = StringComparer.Create(L.Culture, false);
        var best = TalentScorer.BestPosition(Player);
        var key = TalentScorer.KeyAttributesFor(best).ToHashSet();
        var train = TrainAttrs;
        bool keeper = best == Pos.GK;

        List<object> Cells(IEnumerable<AttrInfo> attrs) => attrs.OrderBy(x => x.Name, da)
            .Select(x => (object)new AttrCell(x.Name, a[x.Attr], key.Contains(x.Attr), train.Contains(x.Attr))).ToList();
        IEnumerable<AttrInfo> Group(AttrGroup g) => AttributeCatalog.All.Where(x => x.Group == g);

        var first = keeper
            ? Cells(AttributeCatalog.All.Where(x => x.Group == AttrGroup.Goalkeeping || KeeperTechnical.Contains(x.Attr)))
            : Cells(Group(AttrGroup.Technical).Where(x => !SetPieces.Contains(x.Attr)));
        first.Add(new AttrHeader(L.T("Dødbolde")));
        first.AddRange(Cells(AttributeCatalog.All.Where(x => SetPieces.Contains(x.Attr))));

        var physical = Cells(Group(AttrGroup.Physical));
        physical.Add(new FootRow(a[Attr.LeftFoot], a[Attr.RightFoot]));

        return new[]
        {
            new AttrColumn(L.T(keeper ? "Målmand" : "Teknisk"), first),
            new AttrColumn(L.T("Mental"), Cells(Group(AttrGroup.Mental))),
            new AttrColumn(L.T("Fysisk"), physical),
        };
    }

    public Player Player { get; }
    public string Name => Player.DisplayName;
    public int? Age => Player.Age;
    public string AgeText => L.F("{0} år", Player.Age is int a ? a.ToString() : "?");
    public string NationCode => Player.Nation?.Code ?? "?";
    public string NationName => Player.Nation?.DisplayName ?? "?";
    public string ClubName => Player.Club?.Name ?? L.T("Ingen klub");
    public short CA => Player.CurrentAbility;
    public short PA => Player.PotentialAbility;
    public string ValueText { get; }
    public double ValueSort { get; }
    public int Uid => Player.Uid;
    public string BornText => Player.DateOfBirth?.ToString("d", L.Culture) ?? "?";
    public string SubLine => $"{AgeText} · {NationName}";
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s => char.ToUpper(s[0])));
    public string OriginText => L.T(Player.IsGenerated ? "Lavet af spillet (newgen)" : "Fra spillets database");
    public string? FullNameText => Player.FullName != null && Player.FullName != Name ? Player.FullName : null;

    // Talent tier
    public TalentTier Tier { get; }
    public string TierText => Core.Analysis.Talent.Label(Tier);
    public Brush TierBrush => TierBrushes.ForTier(Tier);
    public Brush TierBackground => TierBrushes.ForTierBackground(Tier);
    public Brush AccentBrush => Tier == TalentTier.None ? TierBrushes.Neutral : TierBrushes.ForTier(Tier);

    // Bars (out of 200) for the table (60 px wide) and the detail panel (240 px wide)
    public double CaBar => CA / 200.0 * 60;
    public double PaBar => PA / 200.0 * 60;
    public double CaBarLarge => CA / 200.0 * 240;
    public double PaBarLarge => PA / 200.0 * 240;

    // Club colours (from the club logo; mint if the club has no logo). Bound with IsAsync in XAML.
    private ClubColors.Pair? Colors => Player.Club is { } c ? ClubColors.For(c.Uid) : null;
    public Brush ClubBrush => Frozen(Colors?.Primary ?? ClubColors.Fallback, 255);
    public Color ClubColor => Colors?.Primary ?? ClubColors.Fallback;
    /// <summary>The tilted plate behind the profile card: club colour 1 into 2, strong.</summary>
    public Brush ClubPlate
    {
        get
        {
            var p = Colors?.Primary ?? ClubColors.Fallback;
            var s = Colors?.Secondary ?? Color.FromRgb(0x3B, 0x82, 0xF6);
            var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(200, p.R, p.G, p.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(120, s.R, s.G, s.B), 0.55));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(40, p.R, p.G, p.B), 1));
            b.Freeze();
            return b;
        }
    }
    public Brush ClubSoftBrush => Frozen(Colors?.Primary ?? ClubColors.Fallback, 46);
    /// <summary>The profile card's banner: club colour 1 into club colour 2, fading into the card.</summary>
    public Brush ClubBanner
    {
        get
        {
            var p = Colors?.Primary ?? ClubColors.Fallback;
            var s = Colors?.Secondary ?? Color.FromRgb(0x3B, 0x82, 0xF6);
            var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0.6) };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(72, p.R, p.G, p.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(40, s.R, s.G, s.B), 0.5));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, s.R, s.G, s.B), 1));
            b.Freeze();
            return b;
        }
    }

    private static Brush Frozen(Color c, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    // Pictures (null = not in your graphics packs; the XAML then shows initials instead)
    public ImageSource? Face => GraphicsLibrary.Current.Get(PictureKind.Person, Player.Uid, 96);
    public ImageSource? FaceLarge => GraphicsLibrary.Current.Get(PictureKind.Person, Player.Uid, 256);
    public ImageSource? Flag => Player.Nation is { } n ? GraphicsLibrary.Current.Get(PictureKind.Nation, n.Uid, 48) : null;
    public ImageSource? ClubLogo => Player.Club is { } c ? GraphicsLibrary.Current.Get(PictureKind.Club, c.Uid, 48) : null;
    public ImageSource? ClubLogoLarge => Player.Club is { } c ? GraphicsLibrary.Current.Get(PictureKind.Club, c.Uid, 128) : null;
}

/// <summary>One attribute line in the player panel: name, value 1..20 and FM-style colour.</summary>
public sealed class AttrCell(string name, int value, bool isKey = false, bool isTrain = false)
{
    /// <summary>One of the attributes the Udvikling tab says to train (gets a small arrow).</summary>
    public bool IsTrain { get; } = isTrain;
    public string Name { get; } = name;
    public int Value { get; } = value;
    public Brush Brush => TierBrushes.ForAttribute(Value);
    /// <summary>One of the most important attributes for the player's best position (FM's green highlight).</summary>
    public bool IsKey { get; } = isKey;
}

/// <summary>One line of "Træn i": priority badge, attribute, its value and why.</summary>
/// <summary>One FM training focus to pick, with its attributes as small chips (the ones he needs are highlighted).</summary>
public sealed class TrainingRow(TrainingTip t)
{
    public string Priority => t.Priority.ToString();
    public string Focus => t.Focus;
    public IReadOnlyList<FocusAttrChip> Attrs { get; } = t.Attrs.Select(x => new FocusAttrChip(x)).ToList();
    public string Reason => t.Reason;
}

public sealed class FocusAttrChip(FocusAttr x)
{
    public string Name { get; } = AttributeCatalog.All.First(i => i.Attr == x.Attr).Name;
    public int Value => x.Value;
    public Brush ValueBrush => TierBrushes.ForAttribute(x.Value);
    /// <summary>A key attribute for his position that is below his level: what this focus is chosen for.</summary>
    public bool Needs => x.Needs;
}

/// <summary>A trait suggestion (or one to avoid) with a fit bar out of 60 px.</summary>
public sealed class TraitRow(TraitTip t)
{
    public string Name => t.Name;
    /// <summary>FM's English name under the translated one; not shown twice when the app is in English.</summary>
    public string FmName => L.Current.Code == "en" ? "" : t.FmName;
    public string Reason => t.Reason;
    // fit is the average of the trait's attributes / 20; 10 -> empty bar, 20 -> full
    public double FitBar => Math.Clamp((t.Fit * 20 - 10) / 10, 0.08, 1) * 60;
}

/// <summary>A small heading inside a column, e.g. "Dødbolde".</summary>
public sealed record AttrHeader(string Title);

/// <summary>Both feet under Fysisk: "Venstreben / Forholdsvis stærk" with a 6-step bar, like FM.</summary>
public sealed class FootRow(int left, int right)
{
    public string LeftLabel { get; } = PlayerAttributes.FootLabel(left);
    public string RightLabel { get; } = PlayerAttributes.FootLabel(right);
    public IReadOnlyList<Brush> LeftBar { get; } = Bar(left);
    public IReadOnlyList<Brush> RightBar { get; } = Bar(right);

    private static IReadOnlyList<Brush> Bar(int v)
    {
        int lit = Math.Clamp((int)Math.Round(v / 20.0 * 6), 1, 6);
        var on = TierBrushes.ForAttribute(v);
        return Enumerable.Range(0, 6).Select(i => i < lit ? on : TierBrushes.Track).ToList();
    }
}

/// <summary>One line of the score breakdown: "Potentiale ████░ 89 (45 %)".</summary>
public sealed class ScorePartRow(ScorePart part, double totalWeight)
{
    public string Name => part.Name;
    public string Explanation => part.Explanation;
    public string ValueText => (part.Value * 100).ToString("0");
    public string WeightText => totalWeight > 0 ? $"{part.Weight / totalWeight * 100:0} %" : "0 %";
    public double Bar => part.Value * 72;
}

/// <summary>A column of attributes (Teknisk, Mental, Fysisk, Målmand).</summary>
/// <summary>One column of the profile's attributes; Items holds AttrCell, AttrHeader and FootRow objects.</summary>
public sealed record AttrColumn(string Title, IReadOnlyList<object> Items);

/// <summary>A year group to pick on the Ungdomsindtag page, e.g. "2012 · 15–16 år".</summary>
public sealed record CohortChoice(int Year, string Label, int Count)
{
    public override string ToString() => Label;
}

/// <summary>
/// One nation's players in the chosen year group (årgang) on the Ungdomsindtag page, with how good the
/// group is: counts per talent tier, average score and the best player. Nations are ranked by Quality
/// (world class counts 3, star 2, good 1). The nation is the club's nation (where the academy is),
/// or the player's own nationality if he has no club.
/// </summary>
public sealed class CohortNationRow(Nation nation, IReadOnlyList<PlayerRow> players)
{
    public Nation Nation { get; } = nation;
    public IReadOnlyList<PlayerRow> Players { get; } = players;   // best score first
    public string NationName => Nation.DisplayName;
    public int Count => Players.Count;
    public int WorldClass { get; } = players.Count(p => p.Tier == TalentTier.WorldClass);
    public int Stars { get; } = players.Count(p => p.Tier == TalentTier.Star);
    public int Good { get; } = players.Count(p => p.Tier == TalentTier.Good);
    public double AverageScore { get; } = players.Count == 0 ? 0 : players.Average(p => p.Score);
    public string AverageScoreText => AverageScore.ToString("0");
    public double Quality => WorldClass * 3 + Stars * 2 + Good;
    public PlayerRow? Best => Players.FirstOrDefault();
    public int Rank { get; set; }
    public string Summary =>
        L.F("{0:N0} spillere · {1} verdensklasse · {2} stjerne-emner · {3} gode talenter · snit-score {4:0}", Count, WorldClass, Stars, Good, AverageScore);
    public ImageSource? Flag => GraphicsLibrary.Current.Get(PictureKind.Nation, Nation.Uid, 48);
    public ImageSource? FlagLarge => GraphicsLibrary.Current.Get(PictureKind.Nation, Nation.Uid, 96);
}

/// <summary>Colours for the talent tiers (same in the whole app).</summary>
public static class TierBrushes
{
    private static SolidColorBrush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze(); // frozen brushes are faster and can be shared between threads
        return b;
    }

    public static readonly Brush Neutral = B("#8B93A7");
    private static readonly Brush WorldClass = B("#C4B5FD"), WorldClassBg = B("#33285A");
    private static readonly Brush Star = B("#5EEAD4"), StarBg = B("#123F3C");
    private static readonly Brush Good = B("#BEF264"), GoodBg = B("#283A10");

    private static readonly Brush AttrLow = B("#7C8494"), AttrMid = B("#F1F3F7"), AttrGood = B("#F5C543"), AttrTop = B("#5EE36A");
    public static readonly Brush Track = B("#2A3344");

    /// <summary>Attribute colours as in FM27: grey (1-6), white (7-9), yellow (10-14), green (15-20).</summary>
    public static Brush ForAttribute(int v) => v switch
    {
        >= 15 => AttrTop,
        >= 10 => AttrGood,
        >= 7 => AttrMid,
        _ => AttrLow
    };

    public static Brush ForTier(TalentTier t) => t switch
    {
        TalentTier.WorldClass => WorldClass,
        TalentTier.Star => Star,
        TalentTier.Good => Good,
        _ => System.Windows.Media.Brushes.Transparent
    };

    public static Brush ForTierBackground(TalentTier t) => t switch
    {
        TalentTier.WorldClass => WorldClassBg,
        TalentTier.Star => StarBg,
        TalentTier.Good => GoodBg,
        _ => System.Windows.Media.Brushes.Transparent
    };
}
