using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using FM27YouthRadar.Core.Localization;

namespace FM27YouthRadar.App;

/// <summary>
/// Tells WPF when the language changed: every {l:T ...} text is bound to Version, so a new language
/// redraws all texts at once without restarting.
/// </summary>
public sealed class LocNotifier : INotifyPropertyChanged
{
    public static readonly LocNotifier Instance = new();
    private LocNotifier() => L.Changed += () => { Version++; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Version))); };
    public int Version { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Turns the Danish key (ConverterParameter) into the current language.</summary>
public sealed class TranslateConverter : IValueConverter
{
    public static readonly TranslateConverter Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => L.T(parameter as string ?? "");
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>
/// XAML: Text="{l:T Spillere}" or Text="{l:T 'Søg efter opdatering'}". The Danish text is the key
/// (see Core/Localization/L.cs); the shown text follows the chosen language live.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) => Key = key;
    [ConstructorArgument("key")] public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(LocNotifier.Version))
        {
            Source = LocNotifier.Instance,
            Mode = BindingMode.OneWay,
            Converter = TranslateConverter.Instance,
            ConverterParameter = Key,
        }.ProvideValue(serviceProvider);
}
