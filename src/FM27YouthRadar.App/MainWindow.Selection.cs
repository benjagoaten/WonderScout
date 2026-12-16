using FM27YouthRadar.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FM27YouthRadar.App.ViewModels;

namespace FM27YouthRadar.App;

/// <summary>
/// Multi-select in the player lists (second half of MainWindow, "partial" = same class, other file):
///  - press the circle at the left of a row to tick it; keep the left button down and drag over other
///    rows to tick (or untick) them too, like painting. Near the top/bottom edge the list scrolls along.
///  - right-click the list: put the ticked players on a shortlist, make a new list, or clear the ticks.
/// </summary>
public partial class MainWindow
{
    private DataGrid? _paintGrid;      // the list we are dragging in (null = not dragging)
    private bool _paintValue;          // tick or untick, decided by the first circle you pressed
    private PlayerRow? _lastPainted;
    private System.Windows.Threading.DispatcherTimer? _autoScroll;

    private void SetupSelection()
    {
        foreach (var grid in new[] { PlayersGrid, NationGrid, ShortlistGrid, ClubGrid })
        {
            grid.ContextMenu = new ContextMenu();   // filled in each time it opens
            grid.PreviewMouseLeftButtonDown += Grid_PreviewMouseLeftButtonDown;
            grid.PreviewMouseMove += Grid_PreviewMouseMove;
            grid.PreviewMouseLeftButtonUp += (_, _) => EndPaint();
            // (the event also bubbles up from children, e.g. the scroll bar: only the list's own capture counts)
            grid.LostMouseCapture += (g, e) => { if (ReferenceEquals(e.OriginalSource, g)) EndPaint(); };
            // A right-click must not select the row (that would open the profile); the menu still opens.
            grid.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ click + drag over the circles

    private void Grid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid || e.OriginalSource is not DependencyObject src) return;
        if (!IsInsideSelectCircle(src)) return;              // ordinary click: opens the profile as before
        if (RowAt(src) is not { } row) return;

        e.Handled = true;                                    // don't select the row / open the card
        _paintValue = !row.IsChecked;
        _paintGrid = grid;
        _lastPainted = row;
        _vm.SetChecked(row, _paintValue);
        grid.CaptureMouse();                                 // keep getting mouse moves while dragging
    }

    private void Grid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_paintGrid == null || sender != _paintGrid) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndPaint(); return; }

        var pos = e.GetPosition(_paintGrid);
        PaintAt(pos);

        // Near or beyond the top/bottom edge: keep scrolling while the button is held, faster the further out you are
        double edge = 36, top = HeaderHeight(_paintGrid) + edge, bottom = _paintGrid.ActualHeight - edge;
        double outside = pos.Y < top ? pos.Y - top : pos.Y > bottom ? pos.Y - bottom : 0;
        if (outside == 0) { StopAutoScroll(); return; }
        int lines = Math.Min(8, 1 + (int)(Math.Abs(outside) / 45));
        StartAutoScroll(outside < 0 ? -lines : lines);
    }

    private static double HeaderHeight(DataGrid grid) => FindChild<DataGridColumnHeadersPresenter>(grid)?.ActualHeight ?? 0;

    /// <summary>Ticks the row under the point (horizontal position doesn't matter, so you can drag sloppily).</summary>
    private void PaintAt(Point pos)
    {
        if (_paintGrid == null) return;
        // Outside the list (or the whole window) counts as its first/last visible row.
        double top = HeaderHeight(_paintGrid) + 6, bottom = Math.Max(top, _paintGrid.ActualHeight - 6);
        var probe = new Point(Math.Min(Math.Max(pos.X, 60), _paintGrid.ActualWidth - 20), Math.Clamp(pos.Y, top, bottom));
        var row = _paintGrid.InputHitTest(probe) is DependencyObject hit ? RowAt(hit) : null;
        // A short list doesn't fill the area: below its end means the last player.
        if (row == null && pos.Y > top && _paintGrid.Items.Count > 0 &&
            _paintGrid.ItemContainerGenerator.ContainerFromIndex(_paintGrid.Items.Count - 1) is DataGridRow last &&
            pos.Y >= last.TranslatePoint(new Point(0, 0), _paintGrid).Y)
            row = last.Item as PlayerRow;
        if (row != null && row != _lastPainted)
        {
            // fill any rows skipped by a fast drag between the last painted row and this one
            var items = _paintGrid.Items;
            int a = _lastPainted == null ? -1 : items.IndexOf(_lastPainted), b = items.IndexOf(row);
            if (a >= 0 && b >= 0)
            {
                for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++)
                    if (items[i] is PlayerRow r) _vm.SetChecked(r, _paintValue);
            }
            else _vm.SetChecked(row, _paintValue);
            _lastPainted = row;
        }
    }

    private void StartAutoScroll(int lines)
    {
        if (_autoScroll == null)
        {
            _autoScroll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _autoScroll.Tick += AutoScrollTick;
        }
        _autoScroll.Tag = lines; // negative = up
        _autoScroll.Start();
    }

    private void AutoScrollTick(object? sender, EventArgs e)
    {
        if (_paintGrid == null || FindChild<ScrollViewer>(_paintGrid) is not { } sv) { StopAutoScroll(); return; }
        if (Mouse.LeftButton != MouseButtonState.Pressed) { EndPaint(); return; }
        int lines = (int)_autoScroll!.Tag!;
        for (int n = Math.Abs(lines); n > 0; n--)
            if (lines < 0) sv.LineUp(); else sv.LineDown();
        _paintGrid.UpdateLayout();
        PaintAt(Mouse.GetPosition(_paintGrid));
    }

    private void StopAutoScroll()
    {
        _autoScroll?.Stop();
    }

    private void EndPaint()
    {
        StopAutoScroll();
        if (_paintGrid == null) return;
        var g = _paintGrid;
        _paintGrid = null;
        _lastPainted = null;
        if (g.IsMouseCaptured) g.ReleaseMouseCapture();
    }

    private static bool IsInsideSelectCircle(DependencyObject d)
    {
        for (var x = d; x != null && x is not DataGridRow; x = Parent(x))
            if (x is FrameworkElement { Tag: "select" }) return true;
        return false;
    }

    private static PlayerRow? RowAt(DependencyObject d)
    {
        for (var x = d; x != null; x = Parent(x))
            if (x is DataGridRow r) return r.Item as PlayerRow;
        return null;
    }

    private static DependencyObject? Parent(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    private static T? FindChild<T>(DependencyObject d) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } found) return found;
        }
        return null;
    }

    // ------------------------------------------------------------------ right-click menu

    private void PlayerGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not DataGrid grid || grid.ContextMenu is not { } menu) return;
        menu.Items.Clear();

        // The ticked players; with nothing ticked, the row you right-clicked.
        var rows = _vm.CheckedRows();
        bool usingTicks = rows.Count > 0;
        if (!usingTicks && e.OriginalSource is DependencyObject src && RowAt(src) is { } clicked) rows = new() { clicked };
        if (rows.Count == 0) { e.Handled = true; return; }

        string who = rows.Count == 1 ? rows[0].Name : L.F("{0} spillere", rows.Count);
        menu.Items.Add(new MenuItem { Header = L.F("Tilføj {0} til shortlist", who), IsEnabled = false, Icon = Glyph("") });

        foreach (var list in _vm.Shortlists)
        {
            int already = rows.Count(r => list.Contains(r.Uid));
            var item = new MenuItem
            {
                Header = list.Name,
                InputGestureText = already == rows.Count ? L.T("alle på listen") : already > 0 ? L.F("{0} på listen", already) : list.CountText,
                Icon = Glyph(already == rows.Count ? "" : "", already == rows.Count),
            };
            var target = list;
            item.Click += (_, _) => _vm.AddToShortlist(target, rows);
            menu.Items.Add(item);
        }

        var create = new MenuItem { Header = L.T("Ny shortlist…"), Icon = Glyph("", true) };
        create.Click += (_, _) =>
        {
            if (AskForName(rows.Count) is { } name) _vm.AddToShortlist(_vm.CreateShortlist(name), rows);
        };
        menu.Items.Add(create);

        if (grid == ShortlistGrid && _vm.SelectedShortlist is { } shown)
        {
            menu.Items.Add(new Separator());
            var remove = new MenuItem { Header = L.F("Fjern {0} fra {1}", who, shown.Name), Icon = Glyph("") };
            remove.Click += (_, _) => _vm.RemoveFromCurrentShortlist(rows);
            menu.Items.Add(remove);
        }

        if (usingTicks)
        {
            menu.Items.Add(new Separator());
            var clear = new MenuItem { Header = L.T("Fjern markering"), InputGestureText = "Esc", Icon = Glyph("") };
            clear.Click += (_, _) => _vm.ClearChecks();
            menu.Items.Add(clear);
        }
    }

    private TextBlock Glyph(string glyph, bool accent = false) => new()
    {
        Text = glyph,
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = 12,
        Foreground = (Brush)FindResource(accent ? "AccentBrush" : "MutedBrush"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A small dark window asking for the new list's name; null if cancelled.</summary>
    private string? AskForName(int playerCount)
    {
        var box = new TextBox { Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 12, 0, 16) };
        var ok = new Button { Content = L.T("Opret"), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(18, 7, 18, 7), IsDefault = true };
        var cancel = new Button { Content = L.T("Annuller"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = L.T("Ny shortlist"), FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont") });
        panel.Children.Add(new TextBlock
        {
            Text = playerCount == 1 ? L.T("Spilleren kommer på listen med det samme.") : L.F("De {0} spillere kommer på listen med det samme.", playerCount),
            Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 4, 0, 0),
        });
        panel.Children.Add(box);
        panel.Children.Add(buttons);

        var dlg = new Window
        {
            Owner = this,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Foreground = (Brush)FindResource("TextBrush"),
            FontFamily = (FontFamily)FindResource("UiFont"),
            FontSize = 13,
            Content = new Border
            {
                Width = 380, Padding = new Thickness(22, 20, 22, 20), Margin = new Thickness(20),
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
                Background = (Brush)FindResource("PopupBrush"), BorderBrush = (Brush)FindResource("GlassEdgeBrush"),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.6, Color = Colors.Black },
                Child = panel,
            },
        };
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Loaded += (_, _) => box.Focus();
        return dlg.ShowDialog() == true ? box.Text : null;
    }
}
