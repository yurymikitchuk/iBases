using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace IBases.Converters;

public sealed class DepthToMarginConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var depth = value is int d ? d : 0;
        var step = parameter switch
        {
            double dbl => dbl,
            int i => i,
            string s when double.TryParse(s, NumberStyles.Any, culture, out var p) => p,
            _ => 18
        };
        return new Thickness(12 + depth * step, 0, 12, 0);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class BoolToExpandGlyphConverter : IValueConverter
{
    // Segoe MDL2: ChevronDown / ChevronRight — same icon family as list icons
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "\uE70D" : "\uE76C";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}
