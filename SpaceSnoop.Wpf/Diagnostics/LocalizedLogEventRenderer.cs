using KeepShell.Diagnostics;
using KeepShell.ViewModels;
using Serilog.Events;
using Serilog.Parsing;
using System.Collections.Concurrent;

namespace SpaceSnoop.Wpf.Diagnostics;

internal static class LocalizedLogEventRenderer
{
    private const int MachineProfileEventId = 2302;
    private const int SplashTransactionEventId = 2306;
    private const int SplashSpanSlowEventId = 2307;
    private const int SplashSpanCompletedEventId = 2308;

    private static readonly MessageTemplateParser Parser = new();
    private static readonly ConcurrentDictionary<string, MessageTemplate> TemplateCache = new(StringComparer.Ordinal);

    public static LogRowViewModel Render(LogEvent logEvent, MachineProfile? machine)
    {
        var message = RenderMessage(logEvent, machine);
        var sourceContext = ReadSourceContext(logEvent);
        var exception = logEvent.Exception?.ToString();

        return new LogRowViewModel(logEvent.Timestamp, logEvent.Level, message, sourceContext, exception);
    }

    public static string? ReadSourceContext(LogEvent logEvent)
    {
        return logEvent.Properties.TryGetValue("SourceContext", out var value)
            && value is ScalarValue { Value: string text }
            ? text
            : null;
    }

    private static string RenderMessage(LogEvent logEvent, MachineProfile? machine)
    {
        if (TryGetEventId(logEvent, out var eventId))
        {
            if (eventId == MachineProfileEventId
                && machine is not null
                && AppLog.TryGetTemplate(MachineProfileEventId, out var machineTemplate))
            {
                var props = new Dictionary<string, LogEventPropertyValue>(StringComparer.Ordinal)
                {
                    ["Profile"] = new ScalarValue(DiagnosticsText.MachineProfileLog(machine)),
                };
                return ParseTemplate(machineTemplate).Render(props, CoreLoc.CurrentCulture);
            }

            if (eventId is >= SplashTransactionEventId and <= SplashSpanCompletedEventId
                && AppLog.TryGetTemplate(eventId, out var splashTemplate))
            {
                return RenderSplash(logEvent, splashTemplate);
            }

            if (CoreLog.TryGetTemplate(eventId, out var coreTemplate))
            {
                return ParseTemplate(coreTemplate).Render(logEvent.Properties, CoreLoc.CurrentCulture);
            }

            if (AppLog.TryGetTemplate(eventId, out var appTemplate))
            {
                return ParseTemplate(appTemplate).Render(logEvent.Properties, CoreLoc.CurrentCulture);
            }
        }

        return logEvent.RenderMessage(CoreLoc.CurrentCulture);
    }

    private static string RenderSplash(LogEvent logEvent, string template)
    {
        if (!logEvent.Properties.TryGetValue("Name", out var nameVal)
            || nameVal is not ScalarValue { Value: string name })
        {
            return ParseTemplate(template).Render(logEvent.Properties, CoreLoc.CurrentCulture);
        }

        var localizedName = TranslateSplashName(name);
        if (string.Equals(localizedName, name, StringComparison.Ordinal))
        {
            return ParseTemplate(template).Render(logEvent.Properties, CoreLoc.CurrentCulture);
        }

        var props = new Dictionary<string, LogEventPropertyValue>(logEvent.Properties, StringComparer.Ordinal)
        {
            ["Name"] = new ScalarValue(localizedName),
        };
        return ParseTemplate(template).Render(props, CoreLoc.CurrentCulture);
    }

    private static string TranslateSplashName(string name)
    {
        if (name is "Starting SpaceSnoop" or "Запуск SpaceSnoop")
        {
            return LocalizationSource.Instance.Format("App.SplashStarting", AppInfo.Name);
        }

        if (name is "Preparing services..." or "Подготовка сервисов...")
        {
            return LocalizationSource.Instance.Get("App.SplashPrepareServices");
        }

        if (name is "Opening main window..." or "Открытие главного окна...")
        {
            return LocalizationSource.Instance.Get("App.SplashOpeningWindow");
        }

        return name;
    }

    private static MessageTemplate ParseTemplate(string template)
    {
        return TemplateCache.GetOrAdd(template, static t => Parser.Parse(t));
    }

    private static bool TryGetEventId(LogEvent logEvent, out int eventId)
    {
        if (logEvent.Properties.TryGetValue("EventId", out var value)
            && value is StructureValue structure)
        {
            foreach (var prop in structure.Properties)
            {
                if (string.Equals(prop.Name, "Id", StringComparison.Ordinal)
                    && prop.Value is ScalarValue { Value: int id })
                {
                    eventId = id;
                    return true;
                }
            }
        }

        eventId = 0;
        return false;
    }
}
