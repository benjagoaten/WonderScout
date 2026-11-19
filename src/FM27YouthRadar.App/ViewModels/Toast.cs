using System.Windows.Media;

namespace FM27YouthRadar.App.ViewModels;

/// <summary>
/// A notification card in the bottom-right corner: "Ny wonderkid fundet – Name, 16 år, Club · score 81".
/// Clicking it opens the player (if there is one); it disappears by itself after a while.
/// </summary>
public sealed class ToastItem(string title, string text, PlayerRow? player, bool isWonderkid)
{
    public string Title { get; } = title;
    public string Text { get; } = text;
    public PlayerRow? Player { get; } = player;
    public Brush AccentBrush { get; } = isWonderkid ? WonderBrush : GemBrush;
    public string Icon { get; } = isWonderkid ? "" : "";

    private static readonly Brush WonderBrush = Frozen("#C4B5FD"), GemBrush = Frozen("#5EEAD4");

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
