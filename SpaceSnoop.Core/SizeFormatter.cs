using System.Globalization;

namespace SpaceSnoop.Core;

/// <summary>
/// Форматировщик размера файла.
/// </summary>
public static class SizeFormatter
{
    private const decimal SizeUnit = 1024m;
    private static readonly string[] EnglishSuffixes =
        [Strings.English.Size_Bytes, Strings.English.Size_KB, Strings.English.Size_MB, Strings.English.Size_GB, Strings.English.Size_TB];

    /// <summary>
    /// Форматирует размер в виде строки с суффиксом размера.
    /// </summary>
    /// <param name="size">Размер в байтах.</param>
    /// <param name="decimalPlaces">Количество знаков после запятой.</param>
    /// <returns>Строка с форматированным размером.</returns>
    public static string Format(long size, int decimalPlaces = 1)
    {
        return Format(size, decimalPlaces, UiSuffixes.Values, CultureInfo.CurrentCulture);
    }

    internal static string FormatEnglish(long size, int decimalPlaces = 1)
    {
        return Format(size, decimalPlaces, EnglishSuffixes, CultureInfo.InvariantCulture);
    }

    private static string Format(long size, int decimalPlaces, string[] suffixes, CultureInfo culture)
    {
        var i = 0;
        var value = Math.Abs((decimal)size);

        while (value >= SizeUnit && i < suffixes.Length - 1)
        {
            value /= SizeUnit;
            i++;
        }

        value = Math.Round(value, decimalPlaces);

        var sign = size < 0 ? "-" : string.Empty;
        return string.Create(culture, $"{sign}{value} {suffixes[i]}");
    }

    private static class UiSuffixes
    {
        internal static readonly string[] Values = [Strings.Size_Bytes, Strings.Size_KB, Strings.Size_MB, Strings.Size_GB, Strings.Size_TB];
    }
}
