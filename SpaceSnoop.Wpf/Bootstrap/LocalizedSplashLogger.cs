using KeepShell.Bootstrap;

namespace SpaceSnoop.Wpf.Bootstrap;

/// <summary>
/// Intercepts structured log calls emitted by <see cref="StartupSplash" /> in <c>KeepShell</c>
/// and re-emits them via <see cref="AppLog" /> so splash logs are bilingual and switchable.
/// </summary>
internal sealed class LocalizedSplashLogger(ILogger inner) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return inner.BeginScope(state);
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return inner.IsEnabled(logLevel);
    }

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (state is IReadOnlyList<KeyValuePair<string, object?>> values
            && TryReadSplash(values, out var format, out var name, out var elapsed))
        {
            if (format.StartsWith("Splash транзакция:", StringComparison.Ordinal))
            {
                inner.SplashTransactionCompleted(name, elapsed);
                return;
            }

            if (format.Contains("(медленно)", StringComparison.Ordinal))
            {
                inner.SplashSpanSlow(name, elapsed);
                return;
            }

            if (format.StartsWith("Splash span:", StringComparison.Ordinal))
            {
                inner.SplashSpanCompleted(name, elapsed);
                return;
            }
        }

        inner.Log(logLevel, eventId, state, exception, formatter);
    }

    private static bool TryReadSplash(
        IReadOnlyList<KeyValuePair<string, object?>> values,
        out string format,
        out string name,
        out double elapsed)
    {
        format = string.Empty;
        name = string.Empty;
        elapsed = 0;

        foreach (var pair in values)
        {
            switch (pair.Key)
            {
                case "{OriginalFormat}" when pair.Value is string f:
                    format = f;
                    break;
                case "Name" when pair.Value is not null:
                    name = pair.Value.ToString() ?? string.Empty;
                    break;
                case "Elapsed":
                    try
                    {
                        elapsed = Convert.ToDouble(pair.Value, System.Globalization.CultureInfo.InvariantCulture);
                    }
                    catch (Exception ex) when (ex is InvalidCastException or FormatException)
                    {
                        return false;
                    }

                    break;
            }
        }

        return format.Length > 0 && name.Length > 0;
    }
}
