using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SpaceSnoop.Wpf.Localization;

public sealed class LocalizationSource : ObservableObject
{
    private const string EnglishResourceName = "SpaceSnoop.Wpf.Localization.Strings_en.json";
    private const string RussianResourceName = "SpaceSnoop.Wpf.Localization.Strings_ru.json";

    private static readonly FrozenDictionary<string, string> English = Load(EnglishResourceName);
    private static readonly FrozenDictionary<string, string> Russian = Load(RussianResourceName);

    public static LocalizationSource Instance { get; } = new();

    private readonly Lock _weakGate = new();
    private readonly List<(WeakReference<object> Target, Action<object> Handler)> _weakListeners = [];

    private AppLanguage _currentSetting = AppLanguage.System;

    private LocalizationSource()
    {
    }

    public event EventHandler? LanguageChanged;

    public string CurrentCode => CoreLoc.CurrentCode;

    public AppLanguage CurrentSetting => _currentSetting;

    public string this[string key] => Get(key);

    public void Apply(AppLanguage language, CultureInfo? systemUiCulture = null)
    {
        var previousCode = CoreLoc.CurrentCode;
        var previousSetting = _currentSetting;
        var resolvedCulture = LanguageResolver.ResolveCulture(language, systemUiCulture);

        CultureInfo.DefaultThreadCurrentCulture = resolvedCulture;
        CultureInfo.DefaultThreadCurrentUICulture = resolvedCulture;
        Thread.CurrentThread.CurrentCulture = resolvedCulture;
        Thread.CurrentThread.CurrentUICulture = resolvedCulture;

        _currentSetting = language;
        CoreLoc.SetLanguage(language, systemUiCulture);

        if (!string.Equals(previousCode, CoreLoc.CurrentCode, StringComparison.Ordinal))
        {
            OnPropertyChanged("Item[]");
            OnPropertyChanged(nameof(CurrentCode));
            OnPropertyChanged(nameof(CurrentSetting));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
            NotifyWeakListeners();
        }
        else if (previousSetting != _currentSetting)
        {
            OnPropertyChanged(nameof(CurrentSetting));
        }
    }

    public void SubscribeWeak<TTarget>(TTarget target, Action<TTarget> handler)
        where TTarget : class
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(handler);

        lock (_weakGate)
        {
            _weakListeners.Add((new WeakReference<object>(target), obj => handler((TTarget)obj)));
        }
    }

    private void NotifyWeakListeners()
    {
        List<Action> alive;

        lock (_weakGate)
        {
            alive = new List<Action>(_weakListeners.Count);

            for (var index = _weakListeners.Count - 1; index >= 0; index--)
            {
                var entry = _weakListeners[index];

                if (entry.Target.TryGetTarget(out var target))
                {
                    alive.Add(() => entry.Handler(target));
                }
                else
                {
                    _weakListeners.RemoveAt(index);
                }
            }
        }

        for (var index = alive.Count - 1; index >= 0; index--)
        {
            alive[index]();
        }
    }

    public string Get(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        var table = CoreLoc.CurrentCode == LanguageResolver.RussianCode ? Russian : English;

        if (table.TryGetValue(key, out var value))
        {
            return value;
        }

        if (English.TryGetValue(key, out var fallback))
        {
            return fallback;
        }

        return CoreLoc.Get(key);
    }

    public string Format(string key, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return string.Format(CoreLoc.CurrentCulture, Get(key), args);
    }

    public string PluralWord(long count, string key)
    {
        var raw = Get(key);
        var forms = raw.Split('|');
        return CoreLoc.SelectPluralForm(count, CurrentCode, forms) ?? raw;
    }

    public string PluralFormat(long count, string key)
    {
        return string.Format(CoreLoc.CurrentCulture, "{0} {1}", count, PluralWord(count, key));
    }

    internal static IReadOnlyCollection<string> KeysFor(string languageCode)
    {
        return string.Equals(languageCode, LanguageResolver.RussianCode, StringComparison.OrdinalIgnoreCase)
            ? Russian.Keys
            : English.Keys;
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
