using FM27YouthRadar.Core.Localization;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using FM27YouthRadar.App.ViewModels;

namespace FM27YouthRadar.App;

/// <summary>
/// The main window. All data logic lives in MainViewModel; this file only does window-specific things:
/// the dark title bar and the player profile card (open/close animations, blurred background).
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly BlurEffect _blur = new() { Radius = 0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
    private bool _cardOpen;
    private readonly Services.TrayNotifier _tray = new();

    private void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        SourceInitialized += (_, _) => UseDarkTitleBar();
        // Developer testing: "--secondary-screen" opens the window on another monitor, without taking focus
        if (Environment.GetCommandLineArgs().Contains("--secondary-screen") || Screenshot) OpenOnSecondaryScreen();
        // Start screen while pictures load and the first scan runs (at least ~1.3 s, so it never just flickers).
        Loaded += async (_, _) =>
        {
            StartGlowDrift();
            var minimum = Task.Delay(1300);
            // Newest offsets from GitHub first (max 3 s; after an FM patch this is what makes the scan work again)
            try { await Services.OffsetsUpdater.RefreshAsync(TimeSpan.FromSeconds(3)); await _vm.StartAsync(); }
            finally { await minimum; HideSplash(); }
            if (Screenshot) { await ApplyScreenshotArgs(); return; }
            ShowWelcomeIfNew();
            ShowWhatsNewIfUpdated();
            _vm.StartUpdateChecks();
        };
        StateChanged += (_, _) => OnWindowStateChanged();
        Closed += (_, _) => _vm.Dispose();
        // The card never gets taller than the window (its attribute area scrolls instead).
        SizeChanged += (_, _) =>
        {
            AttrCard.MaxWidth = Math.Max(600, ActualWidth - 60);
            // second light sits bottom right
            System.Windows.Controls.Canvas.SetLeft(GlowB, ActualWidth - 720);
            System.Windows.Controls.Canvas.SetTop(GlowB, ActualHeight - 520);
            if (TourOpen) PlaceTour(animate: false);
        };

        _vm.PropertyChanged += OnViewModelChanged;
        // theme: the background light follows the colours, and the theme list is ready before the first scan
        Services.ThemeManager.Changed += () => TintGlow(_vm.SelectedPlayer);
        TintGlow(null);
        _vm.ApplyTheme(keepUntilKnown: true);
        SetupSelection();
        SetupPlayerClicks();

        // Windows notifications for new wonderkids / hidden gems while the app is in the background.
        _tray.IconClicked += BringToFront;
        _tray.NotificationClicked += tag =>
        {
            BringToFront();
            if (tag is PlayerRow row) _vm.SelectedPlayer = row;
        };
        _vm.Discovery += (title, text, row) =>
        {
            if (_vm.WindowsNotifications && !IsActive && !Screenshot) _tray.Show(title, text, row);
        };
        Closed += (_, _) => _tray.Dispose();
        PreviewKeyDown += (_, e) =>
        {
            if (TourOpen)
            {
                if (e.Key == Key.Escape) EndTour();
                else if (e.Key is Key.Right or Key.Enter or Key.Space) TourNext_Click(this, e);
                else if (e.Key == Key.Left) TourBack_Click(this, e);
                e.Handled = true;   // the window behind is "paused" while the tour runs
                return;
            }
            if (e.Key != Key.Escape) return;
            if (WhatsNewLayer.Visibility == Visibility.Visible) { CloseLayer(WhatsNewLayer, WhatsNewScale); e.Handled = true; }
            else if (_vm.IsFeedbackOpen) { _vm.IsFeedbackOpen = false; e.Handled = true; }
            else if (WelcomeOpen) { CloseWelcome(); e.Handled = true; }
            else if (_vm.IsShortlistPickerOpen) { _vm.IsShortlistPickerOpen = false; e.Handled = true; }
            else if (_vm.IsAttrSearchOpen) { _vm.ApplyAttrSearchCommand.Execute(null); e.Handled = true; }
            else if (_vm.SelectedPlayer != null) { _vm.SelectedPlayer = null; e.Handled = true; }
            else if (_vm.HasChecked) { _vm.ClearChecks(); e.Handled = true; }
        };
    }

    // ------------------------------------------------------------------ profile card + attribute window

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Page)) { AnimatePageIn(); return; }
        if (e.PropertyName == nameof(MainViewModel.IsFeedbackOpen))
        {
            if (_vm.IsFeedbackOpen)
            {
                _vm.SelectedPlayer = null;
                OpenLayer(FeedbackLayer, FeedbackScale);
                Dispatcher.BeginInvoke(() => FeedbackBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
            }
            else CloseLayer(FeedbackLayer, FeedbackScale);
            return;
        }
        if (e.PropertyName == nameof(MainViewModel.IsAttrSearchOpen))
        {
            if (_vm.IsAttrSearchOpen) OpenLayer(AttrOverlay, AttrCardScale);
            else CloseLayer(AttrOverlay, AttrCardScale);
            return;
        }
        if (e.PropertyName != nameof(MainViewModel.SelectedPlayer)) return;
        var player = _vm.SelectedPlayer;
        if (player == null)
        {
            if (_cardOpen) { _cardOpen = false; ClosePanel(); TintGlow(null); }
            return;
        }
        TintGlow(player);
        // The card keeps showing the player while it fades out, so it gets its own DataContext.
        Card.DataContext = player;
        PanelScroll.ScrollToTop();
        if (!_cardOpen)
        {
            _cardOpen = true;
            OpenPanel();
        }
    }

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private static DoubleAnimation Anim(double to, int ms, IEasingFunction ease) =>
        new(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };

    private int _openLayers;

    /// <summary>The player panel glides in from the right; the list behind it stays usable (no blur).</summary>
    private void OpenPanel()
    {
        SetWideColumns(false);
        Overlay.Visibility = Visibility.Visible;
        Overlay.BeginAnimation(OpacityProperty, Anim(1, 180, EaseOut));
        PanelSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(48, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
    }

    private void ClosePanel()
    {
        var fade = Anim(0, 160, EaseIn);
        fade.Completed += (_, _) =>
        {
            if (_cardOpen) return;
            Overlay.Visibility = Visibility.Collapsed;
            SetWideColumns(true);
        };
        Overlay.BeginAnimation(OpacityProperty, fade);
        PanelSlide.BeginAnimation(TranslateTransform.XProperty, Anim(36, 160, EaseIn));
    }

    /// <summary>
    /// While the profile panel takes the right side, the player lists drop their widest columns
    /// (Klub, Værdi, Vurdering) so the rest still fits; they come back when it closes.
    /// </summary>
    private void SetWideColumns(bool visible)
    {
        var tier = (DataTemplate)FindResource("TierCell");
        foreach (var grid in new[] { PlayersGrid, NationGrid, ShortlistGrid, ClubGrid })
            foreach (var col in grid.Columns)
                if (col.SortMemberPath is "ClubName" or "ValueSort" || col is DataGridTemplateColumn t && t.CellTemplate == tier)
                    col.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Blur and dim the window, then let the card zoom softly into place.</summary>
    private void OpenLayer(FrameworkElement layer, ScaleTransform scale)
    {
        if (layer.Visibility == Visibility.Visible && layer.Opacity > 0.99) return;
        _openLayers++;
        MainLayer.Effect = _blur;                 // only while something is shown (blur costs GPU time)
        layer.Visibility = Visibility.Visible;
        layer.BeginAnimation(OpacityProperty, Anim(1, 220, EaseOut));
        _blur.BeginAnimation(BlurEffect.RadiusProperty, Anim(12, 280, EaseOut));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = EaseOut });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = EaseOut });
    }

    /// <summary>Reverse: the card shrinks a little and fades, the blur clears, then everything is hidden.</summary>
    private void CloseLayer(FrameworkElement layer, ScaleTransform scale)
    {
        if (layer.Visibility != Visibility.Visible) return;
        _openLayers = Math.Max(0, _openLayers - 1);
        bool lastOne = _openLayers == 0;
        var fade = Anim(0, 180, EaseIn);
        fade.Completed += (_, _) =>
        {
            if (layer.Opacity > 0.01) return; // reopened meanwhile
            layer.Visibility = Visibility.Collapsed;
            if (_openLayers == 0) MainLayer.Effect = null;
        };
        layer.BeginAnimation(OpacityProperty, fade);
        if (lastOne) _blur.BeginAnimation(BlurEffect.RadiusProperty, Anim(0, 200, EaseIn));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0.96, 180, EaseIn));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(0.96, 180, EaseIn));
    }

    /// <summary>Clicking outside the attribute window applies it and closes it.</summary>
    private void AttrBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _vm.ApplyAttrSearchCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// A player was picked in one of the lists. Only real clicks/keys open the card (not list refreshes),
    /// and the list's own selection is cleared right away, so a refresh can never change the shown player
    /// and clicking the same player again later opens it again.
    /// </summary>
    private void PlayerList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.Selector list) return;
        if (e.AddedItems.Count != 1 || e.AddedItems[0] is not PlayerRow row) return;
        // Only a left click or the arrow keys open a profile (never a right-click or a list refresh).
        if (_leftDown)
        {
            // Mouse: remember the row that was pressed and open it when the button is released (OpenPressedPlayer).
            // Opening it now would make the list narrower and move it down under the mouse, and with the button
            // still held the list then picks the neighbour as well. Later picks in the same press don't count.
            if (_repeatClick) { list.SelectedItem = null; return; }
            _pressedRow ??= row;
            _pressedList ??= list;
            return;
        }
        bool arrowKey = Keyboard.IsKeyDown(Key.Up) || Keyboard.IsKeyDown(Key.Down) || Keyboard.IsKeyDown(Key.PageUp)
                        || Keyboard.IsKeyDown(Key.PageDown) || Keyboard.IsKeyDown(Key.Home) || Keyboard.IsKeyDown(Key.End);
        if (!list.IsKeyboardFocusWithin || !arrowKey) { list.SelectedItem = null; return; }
        OpenFromList(row, list);
    }

    private bool _leftDown;                                            // the left button is held in this window
    private bool _repeatClick;                                         // second click of a double-click
    private PlayerRow? _pressedRow;                                    // the player that was pressed, until release
    private System.Windows.Controls.Primitives.Selector? _pressedList;

    /// <summary>Follows the left button for the player lists; the window sees it before any list does.</summary>
    private void SetupPlayerClicks()
    {
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            _leftDown = true;
            // The first click may just have moved the list, so the second one would hit another player: ignore it.
            _repeatClick = e.ClickCount > 1;
            _pressedRow = null;
            _pressedList = null;
        };
        PreviewMouseLeftButtonUp += (_, _) => OpenPressedPlayer();
        Deactivated += (_, _) => { _leftDown = false; _pressedRow = null; _pressedList = null; };
    }

    private void OpenPressedPlayer()
    {
        _leftDown = false;
        if (_pressedRow is not { } row || _pressedList is not { } list) return;
        _pressedRow = null;
        _pressedList = null;
        // after the list is completely done with this click
        Dispatcher.BeginInvoke(() => OpenFromList(row, list), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OpenFromList(PlayerRow row, System.Windows.Controls.Primitives.Selector list)
    {
        _vm.SelectedPlayer = row;
        // Clear after this event has finished, so the click doesn't leave a stale highlight behind.
        Dispatcher.BeginInvoke(() => list.SelectedItem = null, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>Enter in the shortlist's name box saves the new name.</summary>
    private void RenameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not System.Windows.Controls.TextBox box) return;
        box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    /// <summary>Clicking the dimmed area outside the card closes it.</summary>
    /// <summary>The card's two tabs: Attributter / Udvikling og traits.</summary>
    private void CardTab_Checked(object sender, RoutedEventArgs e)
    {
        if (AttrsView == null || DevView == null) return;   // during load
        bool dev = ReferenceEquals(sender, TabDev);
        AttrsView.Visibility = dev ? Visibility.Collapsed : Visibility.Visible;
        DevView.Visibility = dev ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Copies the open player's name (for FM's search box) and shows "Kopieret" for a moment.</summary>
    private async void CopyName_Click(object sender, RoutedEventArgs e)
    {
        if (Card.DataContext is not PlayerRow p) return;
        try { Clipboard.SetText(p.Name); }
        catch (System.Runtime.InteropServices.ExternalException) { return; }   // clipboard busy in another app
        CopyNameIcon.Text = "\uE73E";
        CopyNameDone.Visibility = Visibility.Visible;
        await Task.Delay(1600);
        CopyNameIcon.Text = "\uE8C8";
        CopyNameDone.Visibility = Visibility.Collapsed;
    }

    private void FeedbackBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _vm.IsFeedbackOpen = false;
        e.Handled = true;
    }

    private void Backdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _vm.SelectedPlayer = null;
        e.Handled = true;
    }

    // ------------------------------------------------------------------ start screen, page changes, background light

    private void HideSplash()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(480)) { EasingFunction = EaseIn };
        fade.Completed += (_, _) => Splash.Visibility = Visibility.Collapsed;
        Splash.BeginAnimation(OpacityProperty, fade);
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1.06, 480, EaseIn));
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1.06, 480, EaseIn));
        AnimatePageIn();
    }

    /// <summary>The page that just became visible glides up a little and fades in.</summary>
    private void AnimatePageIn()
    {
        FrameworkElement page = _vm.Page switch { 1 => IntakePage, 2 => SettingsPage, 3 => ShortlistsPage, 4 => ClubPage, _ => PlayersPage };
        if (page.RenderTransform is not TranslateTransform move)
            page.RenderTransform = move = new TranslateTransform();
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(340)) { EasingFunction = EaseOut });
    }

    /// <summary>The two soft lights behind the glass drift very slowly back and forth.</summary>
    private void StartGlowDrift()
    {
        static void Drift(TranslateTransform t, DependencyProperty prop, double to, double seconds)
        {
            t.BeginAnimation(prop, new DoubleAnimation(0, to, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        }
        Drift(GlowAMove, TranslateTransform.XProperty, 160, 17);
        Drift(GlowAMove, TranslateTransform.YProperty, 110, 23);
        Drift(GlowBMove, TranslateTransform.XProperty, -180, 19);
        Drift(GlowBMove, TranslateTransform.YProperty, -120, 26);
    }

    /// <summary>While a profile is open the background light takes that club's colours; back to the theme's after.</summary>
    private void TintGlow(PlayerRow? player)
    {
        Color a = Services.ThemeManager.Accent, b = Services.ThemeManager.Accent2;
        if (player?.Player.Club is { } club && Services.ClubColors.For(club.Uid) is { } pair)
        {
            a = pair.Primary; b = pair.Secondary;
        }
        void To(GradientStop stop, Color c, byte alpha) =>
            stop.BeginAnimation(GradientStop.ColorProperty,
                new ColorAnimation(Color.FromArgb(alpha, c.R, c.G, c.B), TimeSpan.FromMilliseconds(600)) { EasingFunction = EaseOut });
        To(GlowAColor, a, 0x38); To(GlowAEdge, a, 0);
        To(GlowBColor, b, 0x2C); To(GlowBEdge, b, 0);
    }

    // ------------------------------------------------------------------ own title bar

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// A maximised window with its own title bar sticks out a few pixels past the screen edges,
    /// so the content is moved in by that much; the maximise button switches to "restore".
    /// </summary>
    private void OnWindowStateChanged()
    {
        bool max = WindowState == WindowState.Maximized;
        var edge = SystemParameters.WindowResizeBorderThickness;
        Root.Margin = max ? new Thickness(edge.Left + 4, edge.Top + 4, edge.Right + 4, edge.Bottom + 4) : new Thickness(0);
        MaxButton.Content = max ? "\uE923" : "\uE922";
        MaxButton.ToolTip = max ? L.T("Gendan") : L.T("Maksimer");
    }

    // ------------------------------------------------------------------ dark title bar

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Asks Windows 10/11 to draw the title bar dark, so it matches the app.</summary>
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// Developer screenshots: "--screenshot" (with --page=N, --player=Name, --tab=dev) opens a copy on another monitor,
    /// never takes focus, shows no pop-ups or notifications and never saves settings.
    /// </summary>
    private static bool Screenshot => Environment.GetCommandLineArgs().Contains("--screenshot");

    private static string? Arg(string name) =>
        Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--" + name + "=", StringComparison.OrdinalIgnoreCase))?[(name.Length + 3)..];

    private async Task ApplyScreenshotArgs()
    {
        if (Arg("lang") is { } lang) _vm.LanguageCode = lang;
        if (Arg("theme") is { } theme) _vm.ThemeKey = theme;
        if (int.TryParse(Arg("page"), out int page)) _vm.Page = page;
        await Task.Delay(400);
        if (Arg("player") is { } name && _vm.FindPlayer(name) is { } row) _vm.SelectedPlayer = row;
        if (Arg("tab") == "dev") TabDev.IsChecked = true;
    }

    private void OpenOnSecondaryScreen()
    {
        var other = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(sc => !sc.Primary);
        if (other == null) return;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var wa = other.WorkingArea;
            // pixels: fill the other screen's work area (minus a small margin)
            SetWindowPos(hwnd, IntPtr.Zero, wa.Left + 20, wa.Top + 20, Math.Min(wa.Width - 40, 1600), Math.Min(wa.Height - 40, 960),
                         0x0004 /* NOZORDER */ | 0x0010 /* NOACTIVATE */);
        };
    }

    private void UseDarkTitleBar()
    {
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
        var hwnd = new WindowInteropHelper(this).Handle;
        int on = 1, round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); // Windows 11 rounded corners
    }
}
