using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FM27YouthRadar.App;

/// <summary>true → hidden, false → shown (the opposite of WPF's own BooleanToVisibilityConverter).</summary>
public sealed class InverseBoolToVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Picks one of two icon characters from a true/false value (e.g. ✓ or +).</summary>
public sealed class BoolToGlyph : IValueConverter
{
    public string TrueGlyph { get; set; } = "";
    public string FalseGlyph { get; set; } = "";
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? TrueGlyph : FalseGlyph;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
