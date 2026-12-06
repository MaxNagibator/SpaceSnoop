using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SpaceSnoop.Wpf.Localization;

public sealed class LocFormatConverter : IMultiValueConverter
{
    public static LocFormatConverter Instance { get; } = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] is not string format || values[0] == DependencyProperty.UnsetValue)
        {
            return string.Empty;
        }

        if (values.Length == 1)
        {
            return format;
        }

        var args = new object?[values.Length - 1];
        for (var i = 1; i < values.Length; i++)
        {
            args[i - 1] = values[i] == DependencyProperty.UnsetValue ? string.Empty : values[i];
        }

        return string.Format(CoreLoc.CurrentCulture, format, args);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
