using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App;

/// <summary>
/// Welcome guide (first start: language, what the app does, your club) and the tour that follows it:
/// the window goes dark and one part at a time lights up with a speech bubble that explains it.
/// Both can be started again from Indstillinger.
/// </summary>
public partial class MainWindow
{
    // ------------------------------------------------------------------ welcome guide

    private int _welcomeStep;
    private bool WelcomeOpen => WelcomeLayer.Visibility == Visibility.Visible;

    /// <summary>After the start screen: the guide on the very first start.</summary>
    private void ShowWelcomeIfNew()
    {
        if (!_vm.WelcomeDone) ShowWelcome();
    }

    private void ShowWelcome()
    {
        _vm.SelectedPlayer = null;
        _welcomeStep = 0;
        ShowWelcomeStep();
        OpenLayer(WelcomeLayer, WelcomeScale);
    }

    private void ShowWelcomeStep()
    {
        var steps = new[] { WelcomeStep1, WelcomeStep2, WelcomeStep3 };
        for (int i = 0; i < steps.Length; i++)
            steps[i].Visibility = i == _welcomeStep ? Visibility.Visible : Visibility.Collapsed;
        // the dots: the current one is a wide accent bar
        for (int i = 0; i < WelcomeDots.Children.Count; i++)
            if (WelcomeDots.Children[i] is Border dot)
            {
                dot.Width = i == _welcomeStep ? 26 : 6;
                if (i == _welcomeStep) dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                else dot.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            }
        bool last = _welcomeStep == steps.Length - 1;
        WelcomeBack.Visibility = _welcomeStep == 0 ? Visibility.Hidden : Visibility.Visible;
        WelcomeSkipTour.Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        WelcomeNextText.Text = last ? L.T("Vis mig rundt") : L.T("Næste");

        // the new step slides in a little
        var shown = steps[_welcomeStep];
        if (shown.RenderTransform is not TranslateTransform move) shown.RenderTransform = move = new TranslateTransform();
        shown.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = EaseOut });
    }

    private void WelcomeNext_Click(object sender, RoutedEventArgs e)
    {
        if (_welcomeStep < 2) { _welcomeStep++; ShowWelcomeStep(); return; }
        CloseWelcome();
        StartTour();
    }

    private void WelcomeBack_Click(object sender, RoutedEventArgs e)
    {
        if (_welcomeStep == 0) return;
        _welcomeStep--;
        ShowWelcomeStep();
    }

    private void WelcomeSkipTour_Click(object sender, RoutedEventArgs e) => CloseWelcome();

    private void CloseWelcome()
    {
        _vm.WelcomeDone = true;
        CloseLayer(WelcomeLayer, WelcomeScale);
    }

    private void ShowWelcome_Click(object sender, RoutedEventArgs e) => ShowWelcome();
    private void StartTour_Click(object sender, RoutedEventArgs e) => StartTour();

    // ------------------------------------------------------------------ tour

    /// <summary>One stop: which page, what lights up, and the bubble's title and text (Danish = translation key).</summary>
    private sealed record TourStep(int Page, Func<FrameworkElement> Target, string Title, string Text);

    private TourStep[] TourSteps => new TourStep[]
    {
        new(0, () => TourNav, "Menuen",
            "Her skifter du mellem appens sider. Vi tager dem én ad gangen."),
        new(0, () => TourScan, "Scan dit save",
            "Tryk Scan nu, når FM27 kører med dit save. Appen scanner også selv med jævne mellemrum, og her kan du se, hvornår den sidst har læst spillet."),
        new(0, () => TourFilters, "Find spillere",
            "Søg på navn, nation, alder, PA og værdi. Wonderkids og Skjulte perler er genveje til de største talenter, og Attributter søger som i FM."),
        new(0, () => TourPlayerList, "Spillerlisten",
            "Spillerne står med de største talenter øverst. Klik på en spiller for at se profilen med attributter, træningsråd og traits. Højreklik for at sætte ham på en shortlist."),
        new(1, () => TourIntake, "Ungdomsindtag",
            "Vælg en årgang og se, hvilke lande der har de største talenter. Perfekt til at finde nye regens, før de bliver dyre."),
        new(3, () => TourShortlists, "Shortlists",
            "Dine egne lister over spillere, du holder øje med. Du kan sende dem direkte til FM som en rigtig shortlist."),
        new(3, () => TourMyClub, "Min klub",
            "Din klub og dit theme. Klik her for at skifte klub eller farver: appen bruger din klubs farver som standard."),
        new(2, () => TourSettings, "Indstillinger",
            "Sprog, valuta, farver, talent-score og notifikationer. Herfra kan du også starte rundvisningen igen. God fornøjelse!"),
    };

    private int _tourIndex = -1;
    private bool TourOpen => TourLayer.Visibility == Visibility.Visible;

    private void StartTour()
    {
        _vm.SelectedPlayer = null;
        _vm.WelcomeDone = true;
        _tourIndex = 0;
        TourHole.Rect = new Rect(ActualWidth / 2, ActualHeight / 2, 0, 0);
        TourLayer.Visibility = Visibility.Visible;
        TourLayer.BeginAnimation(OpacityProperty, Anim(1, 260, EaseOut));
        _ = ShowTourStep();
    }

    private void EndTour()
    {
        if (!TourOpen) return;
        _tourIndex = -1;
        var fade = Anim(0, 220, EaseIn);
        fade.Completed += (_, _) => { if (_tourIndex < 0) TourLayer.Visibility = Visibility.Collapsed; };
        TourLayer.BeginAnimation(OpacityProperty, fade);
        _vm.Page = 0;
    }

    private async Task ShowTourStep()
    {
        var steps = TourSteps;
        if (_tourIndex < 0 || _tourIndex >= steps.Length) { EndTour(); return; }
        var step = steps[_tourIndex];
        int shown = _tourIndex;

        TourTitle.Text = L.T(step.Title);
        TourText.Text = L.T(step.Text);
        TourCount.Text = $"{_tourIndex + 1} / {steps.Length}";
        TourBack.Visibility = _tourIndex == 0 ? Visibility.Hidden : Visibility.Visible;
        TourNextText.Text = _tourIndex == steps.Length - 1 ? L.T("Færdig") : L.T("Næste");
        TourBubble.BeginAnimation(OpacityProperty, Anim(0, 120, EaseIn));

        if (_vm.Page != step.Page)
        {
            _vm.Page = step.Page;
            await Task.Delay(380);            // let the page glide into place first (it moves while it fades in)
            if (shown != _tourIndex) return;  // clicked on meanwhile
        }
        PlaceTour(animate: true);
    }

    /// <summary>Moves the hole, the frame and the bubble to the current step's part of the window.</summary>
    private void PlaceTour(bool animate)
    {
        if (_tourIndex < 0) return;
        var target = TourSteps[_tourIndex].Target();
        UpdateLayout();
        Rect r;
        try { r = target.TransformToAncestor(Root).TransformBounds(new Rect(target.RenderSize)); }
        catch (InvalidOperationException) { r = new Rect(ActualWidth / 2 - 100, ActualHeight / 2 - 60, 200, 120); }
        // keep the hole inside the window, with a little air around the part
        r.Inflate(8, 8);
        r.Intersect(new Rect(6, 6, Math.Max(0, ActualWidth - 12), Math.Max(0, ActualHeight - 12)));
        if (r.IsEmpty) r = new Rect(ActualWidth / 2, ActualHeight / 2, 0, 0);

        var dur = TimeSpan.FromMilliseconds(animate ? 420 : 0);
        TourHole.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(r, dur) { EasingFunction = EaseOut });
        Move(TourRing, r.X, r.Y, dur);
        TourRing.BeginAnimation(WidthProperty, new DoubleAnimation(r.Width, dur) { EasingFunction = EaseOut });
        TourRing.BeginAnimation(HeightProperty, new DoubleAnimation(r.Height, dur) { EasingFunction = EaseOut });

        // bubble: right of the part if there is room, else below, above, or left; always inside the window
        TourBubble.Measure(new Size(TourBubble.Width, double.PositiveInfinity));
        double bw = TourBubble.Width, bh = TourBubble.DesiredSize.Height, gap = 18, W = ActualWidth, H = ActualHeight;
        double x, y;
        if (r.Right + gap + bw < W - 12) { x = r.Right + gap; y = r.Top; }
        else if (r.Bottom + gap + bh < H - 12) { x = r.Left; y = r.Bottom + gap; }
        else if (r.Top - gap - bh > 12) { x = r.Left; y = r.Top - gap - bh; }
        else { x = r.Left - gap - bw; y = r.Top; }
        // a part taller than the window (the player list): put the bubble over it, near the top
        if (x < 12 && y < 12 || r.Height > H - 120 && r.Width > W - bw - 60) { x = r.Right - bw - 24; y = r.Top + 70; }
        x = Math.Clamp(x, 12, Math.Max(12, W - bw - 12));
        y = Math.Clamp(y, 48, Math.Max(48, H - bh - 12));
        Move(TourBubble, x, y, dur);
        TourBubble.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)) { BeginTime = TimeSpan.FromMilliseconds(animate ? 200 : 0) });

        double progress = (_tourIndex + 1) / (double)TourSteps.Length;
        TourProgress.BeginAnimation(WidthProperty, new DoubleAnimation(Math.Max(0, (bw - 40) * progress), dur) { EasingFunction = EaseOut });
    }

    private static void Move(UIElement e, double x, double y, TimeSpan dur)
    {
        e.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, dur) { EasingFunction = EaseOut });
        e.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y, dur) { EasingFunction = EaseOut });
    }

    private void TourNext_Click(object sender, RoutedEventArgs e)
    {
        if (_tourIndex >= TourSteps.Length - 1) { EndTour(); return; }
        _tourIndex++;
        _ = ShowTourStep();
    }

    private void TourBack_Click(object sender, RoutedEventArgs e)
    {
        if (_tourIndex <= 0) return;
        _tourIndex--;
        _ = ShowTourStep();
    }

    private void TourSkip_Click(object sender, RoutedEventArgs e) => EndTour();
}
