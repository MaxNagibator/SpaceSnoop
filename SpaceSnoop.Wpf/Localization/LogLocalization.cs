using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;

namespace SpaceSnoop.Wpf.Localization;

public static class LogLocalization
{
    private const string EnglishResourceName = "SpaceSnoop.Wpf.Localization.LogStrings_en.json";
    private const string RussianResourceName = "SpaceSnoop.Wpf.Localization.LogStrings_ru.json";

    private static readonly FrozenDictionary<string, string> English = Load(EnglishResourceName);
    private static readonly FrozenDictionary<string, string> Russian = Load(RussianResourceName);

    public static string Get(int eventId)
    {
        return Get($"Log.{eventId}");
    }

    public static string Get(string key)
    {
        var table = LocalizationSource.Instance.CurrentCode == LanguageResolver.RussianCode ? Russian : English;
        if (table.TryGetValue(key, out var value))
        {
            return value;
        }

        if (English.TryGetValue(key, out var fallback))
        {
            return fallback;
        }

        return key;
    }

    public static string Format(string key, params object?[] args)
    {
        var template = Get(key);
        return args.Length == 0
            ? template
            : string.Format(CoreLoc.CurrentCulture, template, args);
    }

    private static FrozenDictionary<string, string> Load(string resourceName)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded log localization resource: {resourceName}");

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Failed to parse log localization resource: {resourceName}");

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
