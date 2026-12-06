using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SpaceSnoop.Core.Localization;

public static class CoreLoc
{
    private const string EnglishResourceName = "SpaceSnoop.Core.Localization.CoreStrings_en.json";
    private const string RussianResourceName = "SpaceSnoop.Core.Localization.CoreStrings_ru.json";

    private static readonly FrozenDictionary<string, string> English = Load(EnglishResourceName);
    private static readonly FrozenDictionary<string, string> Russian = Load(RussianResourceName);

    private static volatile string _currentCode = LanguageResolver.ResolveCode(AppLanguage.System);

    public static event EventHandler? LanguageChanged;

    public static string CurrentCode => _currentCode;

    public static CultureInfo CurrentCulture => CultureInfo.GetCultureInfo(_currentCode == LanguageResolver.RussianCode ? "ru-RU" : "en-US");

    public static void SetLanguage(AppLanguage language, CultureInfo? systemUiCulture = null)
    {
        SetLanguageCode(LanguageResolver.ResolveCode(language, systemUiCulture));
    }

    public static void SetLanguageCode(string languageCode)
    {
        var normalized = string.Equals(languageCode, LanguageResolver.RussianCode, StringComparison.OrdinalIgnoreCase)
            ? LanguageResolver.RussianCode
            : LanguageResolver.EnglishCode;

        if (string.Equals(_currentCode, normalized, StringComparison.Ordinal))
        {
            return;
        }

        _currentCode = normalized;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string Get(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        var table = _currentCode == LanguageResolver.RussianCode ? Russian : English;

        if (table.TryGetValue(key, out var value))
        {
            return value;
        }

        return English.TryGetValue(key, out var fallback) ? fallback : key;
    }

    public static string Format(string key, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return string.Format(CurrentCulture, Get(key), args);
    }

    public static string PluralWord(long count, string key)
    {
        var raw = Get(key);
        var forms = raw.Split('|');

        return SelectPluralForm(count, _currentCode, forms) ?? raw;
    }

    public static string PluralFormat(long count, string key)
    {
        return string.Format(CurrentCulture, "{0} {1}", count, PluralWord(count, key));
    }

    internal static IReadOnlyCollection<string> KeysFor(string languageCode)
    {
        return string.Equals(languageCode, LanguageResolver.RussianCode, StringComparison.OrdinalIgnoreCase)
            ? Russian.Keys
            : English.Keys;
    }

    internal static string? SelectPluralForm(long count, string languageCode, IReadOnlyList<string> forms)
    {
        if (forms.Count == 0)
        {
            return null;
        }

        if (string.Equals(languageCode, LanguageResolver.RussianCode, StringComparison.OrdinalIgnoreCase))
        {
            if (forms.Count < 3)
            {
                return forms[Math.Abs(count) == 1 ? 0 : Math.Min(1, forms.Count - 1)];
            }

            var tail = Math.Abs(count) % 100;

            if (tail is >= 11 and <= 14)
            {
                return forms[2];
            }

            return (tail % 10) switch
            {
                1 => forms[0],
                2 or 3 or 4 => forms[1],
                _ => forms[2],
            };
        }

        if (forms.Count < 2)
        {
            return forms[0];
        }

        return Math.Abs(count) == 1 ? forms[0] : forms[1];
    }

    private static FrozenDictionary<string, string> Load(string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded localization resource '{resourceName}' was not found.");
        var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Embedded localization resource '{resourceName}' is empty.");

        return parsed.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
