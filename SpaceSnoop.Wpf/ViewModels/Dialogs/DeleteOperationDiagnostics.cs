using KeepShell.Diagnostics;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

internal sealed class DeleteOperationDiagnostics
{
    internal static Action<IReadOnlyList<string>> RecycleChunk { get; set; } = RecycleBin.DeleteSilent;

    internal static Action<string> RecycleSingle { get; set; } = RecycleBin.DeleteSilent;
    private readonly bool _permanent;
    private readonly int _totalItems;
    private readonly long _totalBytes;
    private readonly PerformanceMonitor _monitor;
    private readonly PerformanceOperations _operations;
    private readonly ShellPreferences _preferences;

    private PerformanceOperation? _reported;
    private long _started;
    private long _lastDeleteTicks;
    private long _maximumDeleteTicks;
    private long _totalDeleteTicks;
    private int _deleteCalls;
    private int _fallbackCalls;
    private long _totalExistsTicks;
    private int _existsCalls;

    public DeleteOperationDiagnostics(
        bool permanent,
        int totalItems,
        long totalBytes,
        PerformanceMonitor monitor,
        PerformanceOperations operations,
        ShellPreferences preferences)
    {
        _permanent = permanent;
        _totalItems = totalItems;
        _totalBytes = totalBytes;
        _monitor = monitor;
        _operations = operations;
        _preferences = preferences;
    }

    public void Start()
    {
        _monitor.Start();
        _started = Stopwatch.GetTimestamp();
    }

    public void Finish(int processed, long freed, bool succeeded)
    {
        if (_started == 0)
        {
            return;
        }

        if (succeeded)
        {
            _operations.ReportRun(DescribeOperation(processed, freed, Stopwatch.GetElapsedTime(_started), false));
        }

        _operations.Release(_reported);
        _reported = null;
        _started = 0;
    }

    public string? Report(int processed, long freed)
    {
        if (_started == 0)
        {
            return null;
        }

        var operation = DescribeOperation(processed, freed, Stopwatch.GetElapsedTime(_started), true);

        if (_operations.TryReport(operation, _reported))
        {
            _reported = operation;
        }

        return _preferences.ShowPerformanceHud ? Describe(operation) : null;
    }

    public DeleteBatchCallbacks BuildCallbacks()
    {
        return BuildCallbacks(_permanent);
    }

    public DeleteBatchCallbacks BuildCallbacks(bool permanent)
    {
        return permanent
            ? new(TimedPathExists, TimedDeletePermanentChunk, TimedDeletePermanent)
            : new(TimedPathExists, TimedRecycleChunk, TimedRecycleSingle);
    }

    private PerformanceOperation DescribeOperation(int processed, long freed, TimeSpan elapsed, bool includeTotals)
    {
        return new(
            LocalizationSource.Instance.Get("Dialog.Delete.DiagOp"),
            processed,
            freed,
            elapsed,
            includeTotals ? _totalItems : null,
            includeTotals ? _totalBytes : null,
            includeTotals ? EtaBasis.Items : EtaBasis.None,
            LogicalBytes: true);
    }

    private string Describe(PerformanceOperation operation)
    {
        var snapshot = _monitor.Snapshot;
        var parts = new List<string>(5)
        {
            snapshot.SampleCount > 0
                ? PerformanceText.Delay(snapshot.UiDelayMs, snapshot.UiPeakMs)
                : LocalizationSource.Instance.Get("Dialog.Delete.DiagLatencyWait"),
            PerformanceText.Rate(operation) ?? LocalizationSource.Instance.Get("Dialog.Delete.DiagRateWait"),
        };

        if (operation.Remaining() is { } remaining)
        {
            parts.Add(LocalizationSource.Instance.Format("Dialog.Delete.DiagRemaining", PerformanceText.Duration(remaining)));
        }

        var deleteCalls = Volatile.Read(ref _deleteCalls);

        if (deleteCalls > 0)
        {
            parts.Add(
                LocalizationSource.Instance.Format(
                    "Dialog.Delete.DiagDeleteCalls",
                    $"{deleteCalls:N0}",
                    FormatMilliseconds(Volatile.Read(ref _lastDeleteTicks)),
                    FormatMilliseconds(Volatile.Read(ref _maximumDeleteTicks)),
                    FormatMilliseconds(Interlocked.Read(ref _totalDeleteTicks))));
        }

        var existsCalls = Volatile.Read(ref _existsCalls);

        if (existsCalls > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Dialog.Delete.DiagExistsCalls", $"{existsCalls:N0}", FormatMilliseconds(Interlocked.Read(ref _totalExistsTicks))));
        }

        var fallback = Volatile.Read(ref _fallbackCalls);

        if (fallback > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Dialog.Delete.DiagFallback", $"{fallback:N0}"));
        }

        return string.Join(" · ", parts);
    }

    private static bool PathExists(string path)
    {
        if (Directory.Exists(path) || File.Exists(path))
        {
            return true;
        }

        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            return false;
        }
    }

    private static void DeletePermanent(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
            return;
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(LocalizationSource.Instance.Get("Dialog.Delete.PathNotFound"), path);
        }

        File.Delete(path);
    }

    private static void DeletePermanentChunk(IReadOnlyList<string> chunk)
    {
        foreach (var path in chunk)
        {
            DeletePermanent(path);
        }
    }

    private bool TimedPathExists(string path)
    {
        var started = Stopwatch.GetTimestamp();

        try
        {
            return PathExists(path);
        }
        finally
        {
            Interlocked.Increment(ref _existsCalls);
            Interlocked.Add(ref _totalExistsTicks, Stopwatch.GetTimestamp() - started);
        }
    }

    private void TimedRecycleChunk(IReadOnlyList<string> paths)
    {
        MeasureDelete(RecycleChunk, paths);
    }

    private void TimedRecycleSingle(string path)
    {
        Interlocked.Increment(ref _fallbackCalls);
        MeasureDelete(RecycleSingle, path);
    }

    private void TimedDeletePermanentChunk(IReadOnlyList<string> paths)
    {
        MeasureDelete(DeletePermanentChunk, paths);
    }

    private void TimedDeletePermanent(string path)
    {
        Interlocked.Increment(ref _fallbackCalls);
        MeasureDelete(DeletePermanent, path);
    }

    private void MeasureDelete<T>(Action<T> action, T argument)
    {
        var started = Stopwatch.GetTimestamp();

        try
        {
            action(argument);
        }
        finally
        {
            var elapsed = Stopwatch.GetTimestamp() - started;

            Interlocked.Add(ref _totalDeleteTicks, elapsed);
            Volatile.Write(ref _lastDeleteTicks, elapsed);
            UpdateMaximum(ref _maximumDeleteTicks, elapsed);
            Interlocked.Increment(ref _deleteCalls);
        }
    }

    private static void UpdateMaximum(ref long target, long value)
    {
        while (true)
        {
            var current = Volatile.Read(ref target);

            if (value <= current || Interlocked.CompareExchange(ref target, value, current) == current)
            {
                return;
            }
        }
    }

    private static string FormatMilliseconds(long stopwatchTicks)
    {
        return Stopwatch.GetElapsedTime(0, stopwatchTicks).TotalMilliseconds.ToString("N0");
    }
}
