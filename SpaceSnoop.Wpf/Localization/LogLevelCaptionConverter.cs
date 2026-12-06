using Serilog.Events;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SpaceSnoop.Wpf.Localization;

/// <summary>
/// Translates <see cref="LogEventLevel" /> values for the Logs view filter dropdown,
/// reacting to <see cref="LocalizationSource.CurrentCode" /> updates when bound via multi-binding.
/// </summary>
public sealed class LogLevelCaptionConverter : IValueConverter, IMultiValueConverter
{
    public static LogLevelCaptionConverter Instance { get; } = new();

    public static string Format(LogEventLevel level)
    {
        return level switch
        {
            LogEventLevel.Verbose => LocalizationSource.Instance.Get("Logs.Level.Verbose"),
            LogEventLevel.Debug => LocalizationSource.Instance.Get("Logs.Level.Debug"),
            LogEventLevel.Information => LocalizationSource.Instance.Get("Logs.Level.Information"),
            LogEventLevel.Warning => LocalizationSource.Instance.Get("Logs.Level.Warning"),
            LogEventLevel.Error => LocalizationSource.Instance.Get("Logs.Level.Error"),
            LogEventLevel.Fatal => LocalizationSource.Instance.Get("Logs.Level.Fatal"),
            _ => level.ToString(),
        };
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is LogEventLevel level ? Format(level) : value?.ToString() ?? string.Empty;
    }

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] == DependencyProperty.UnsetValue)
        {
            return string.Empty;
        }

        return values[0] is LogEventLevel level ? Format(level) : values[0]?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
