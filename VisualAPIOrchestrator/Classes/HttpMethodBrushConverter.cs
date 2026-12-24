using Avalonia.Data.Converters;
using Avalonia.Media;
using System;
using System.Globalization;
using VisualAPIOrchestrator.Enum;

namespace VisualAPIOrchestrator.Classes;

public sealed class HttpMethodBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ERest method)
        {
            return Brushes.Transparent;
        }

        HttpMethodStyle style = HttpMethodStyles.For(method);
        string color = parameter as string == "Background"
            ? style.Background
            : style.Foreground;
        return new SolidColorBrush(Color.Parse(color));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Avalonia.Data.BindingOperations.DoNothing;
    }
}
