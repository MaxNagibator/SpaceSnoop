using System.Globalization;

namespace SpaceSnoop.Core.Localization;

public static class LanguageResolver
{
    public const string EnglishCode = "en";
    public const string RussianCode = "ru";

    private static readonly CultureInfo InitialSystemUiCulture = CaptureSystemUiCulture();

    public static CultureInfo SystemUiCulture => InitialSystemUiCulture;

    public static string ResolveCode(AppLanguage language, CultureInfo? systemUiCulture = null)
    {
        return language switch
        {
            AppLanguage.English => EnglishCode,
            AppLanguage.Russian => RussianCode,
            AppLanguage.System => IsRussianCulture(systemUiCulture ?? InitialSystemUiCulture) ? RussianCode : EnglishCode,
            _ => EnglishCode,
        };
    }

    public static CultureInfo ResolveCulture(AppLanguage language, CultureInfo? systemUiCulture = null)
    {
        var code = ResolveCode(language, systemUiCulture);
        return CultureInfo.GetCultureInfo(code == RussianCode ? "ru-RU" : "en-US");
    }

    private static bool IsRussianCulture(CultureInfo culture)
    {
        return culture.TwoLetterISOLanguageName.Equals(RussianCode, StringComparison.OrdinalIgnoreCase);
    }

    private static CultureInfo CaptureSystemUiCulture()
    {
        return CultureInfo.CurrentUICulture;
    }
}
