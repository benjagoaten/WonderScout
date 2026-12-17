using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using FM27YouthRadar.App.Services;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App;

/// <summary>
/// "What's new": after an update the patch notes of the new version(s) are shown once (from CHANGELOG.md).
/// On a fresh install the welcome guide comes instead. Indstillinger → Introduktion opens it again.
/// </summary>
public partial class MainWindow
{
    private void ShowWhatsNewIfUpdated()
    {
        if (!Version.TryParse(AppInfo.Version, out var current)) return;
        if (!_vm.WelcomeDone)
        {
            _vm.LastSeenVersion = current.ToString();   // first start: the welcome guide is enough
            return;
        }
        Version? last = Version.TryParse(_vm.LastSeenVersion, out var v) ? v : null;
        if (last != null && last >= current) return;
        // from before this window existed (nothing remembered): only this version's notes
        var entries = last == null
            ? Changelog.All.Where(e => e.Version == current).ToList()
            : Changelog.Since(last, current);
        _vm.LastSeenVersion = current.ToString();
        if (entries.Count > 0) ShowWhatsNew(entries);
    }

    private void ShowWhatsNew(IReadOnlyList<ChangelogEntry> entries)
    {
        WhatsNewBody.Children.Clear();
        WhatsNewSubtitle.Text = entries.Count == 1
            ? L.F("Version {0}", entries[0].Title)
            : L.F("Version {0} til {1}", entries[^1].Title, entries[0].Title);
        bool first = true;
        foreach (var e in entries)
        {
            if (entries.Count > 1 || !first)
            {
                var head = new TextBlock { FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, first ? 0 : 18, 0, 2) };
                head.Inlines.Add(new Run("WonderScout " + e.Title));
                if (e.Date != null) head.Inlines.Add(new Run("   " + e.Date) { FontSize = 12.5, FontWeight = FontWeights.Normal, Foreground = (Brush)FindResource("FaintBrush") });
                WhatsNewBody.Children.Add(head);
            }
            first = false;
            foreach (var b in e.Blocks)
                WhatsNewBody.Children.Add(b.Kind switch
                {
                    NoteKind.Heading => new TextBlock
                    {
                        Text = b.Text.ToUpperInvariant(), FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 4),
                        Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB5, 0x47)),
                    },
                    NoteKind.Item => Bullet(b.Text),
                    _ => Rich(b.Text, new Thickness(0, 4, 0, 4)),
                });
        }
        OpenLayer(WhatsNewLayer, WhatsNewScale);
    }

    /// <summary>"- text" as a bullet line.</summary>
    private UIElement Bullet(string text)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var dot = new TextBlock { Text = "•", Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x68, 0x1F)), FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 10, 0) };
        DockPanel.SetDock(dot, Dock.Left);
        dock.Children.Add(dot);
        dock.Children.Add(Rich(text, new Thickness(0)));
        return dock;
    }

    /// <summary>Text with **bold** and *italic* parts, like the markdown in CHANGELOG.md.</summary>
    private TextBlock Rich(string text, Thickness margin)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = margin, Foreground = (Brush)FindResource("MutedBrush"), LineHeight = 19 };
        foreach (Match m in Regex.Matches(text, @"\*\*(.+?)\*\*|\*(.+?)\*|[^*]+|\*"))
        {
            if (m.Groups[1].Success) tb.Inlines.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextBrush") });
            else if (m.Groups[2].Success) tb.Inlines.Add(new Run(m.Groups[2].Value) { FontStyle = FontStyles.Italic });
            else tb.Inlines.Add(new Run(m.Value));
        }
        return tb;
    }

    private void WhatsNewClose_Click(object sender, RoutedEventArgs e) => CloseLayer(WhatsNewLayer, WhatsNewScale);

    private void WhatsNewBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CloseLayer(WhatsNewLayer, WhatsNewScale);
        e.Handled = true;
    }

    /// <summary>Indstillinger → "Hvad er nyt": the three newest versions.</summary>
    private void ShowWhatsNew_Click(object sender, RoutedEventArgs e)
    {
        var entries = Changelog.All.OrderByDescending(x => x.Version).Take(3).ToList();
        if (entries.Count > 0) ShowWhatsNew(entries);
    }

    /// <summary>Opens a link from a Hyperlink in the browser.</summary>
    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { FM27YouthRadar.Core.Logging.Log.Warn($"Could not open {e.Uri}: {ex.Message}"); }
        e.Handled = true;
    }

    private void WhatsNewAll_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/benjagoaten/WonderScout/blob/main/CHANGELOG.md") { UseShellExecute = true }); }
        catch (Exception ex) { FM27YouthRadar.Core.Logging.Log.Warn($"Could not open the changelog: {ex.Message}"); }
    }
}
