using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace VisualAPIOrchestrator.Classes;

/// <summary>
/// Связывает enum модели с индексом ComboBox, порядок которого повторяет enum.
/// </summary>
public sealed class EnumIndexConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is System.Enum enumValue ? System.Convert.ToInt32(enumValue, culture) : 0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || !targetType.IsEnum)
        {
            return Avalonia.Data.BindingOperations.DoNothing;
        }

        return System.Enum.ToObject(targetType, System.Convert.ToInt32(value, culture));
    }
}
