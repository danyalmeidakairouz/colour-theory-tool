using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ColorHarmonyPicker;

/// <summary>Turns an <see cref="Hsv"/> into a brush for XAML bindings.</summary>
public sealed class HsvBrushConverter : IValueConverter
{
    public static HsvBrushConverter Instance { get; } = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Hsv hsv ? new SolidColorBrush(hsv.ToColor()) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
