using KeepShell.Diagnostics;
using SpaceSnoop.Core.Localization;
using System.Globalization;
using System.Text;

namespace SpaceSnoop.Wpf.Diagnostics;

internal static class DiagnosticsText
{
    public static string PageDescription(DiagnosticsOptions options)
    {
        return LocalizationSource.Instance.Format(
            "Diag.Page.Description",
            PerformanceText.Duration(options.HistorySpan),
            options.HitchThresholdMs);
    }

    public static string Delay(PerformanceSnapshot snapshot)
    {
        return snapshot.SampleCount == 0
            ? LocalizationSource.Instance.Get("Diag.Metric.NoSamples")
            : PerformanceText.Delay(snapshot.UiDelayMs, snapshot.UiPeakMs);
    }

    public static string DelayHint(PerformanceSnapshot snapshot)
    {
        if (snapshot.SampleCount == 0)
        {
            return LocalizationSource.Instance.Get("Diag.Metric.JustStarted");
        }

        var culture = CoreLoc.CurrentCulture;
        return LocalizationSource.Instance.Format(
            "Diag.Metric.DelayHint",
            Math.Round(snapshot.UiDelayMs).ToString("N0", culture),
            Math.Round(snapshot.UiAverageMs).ToString("N0", culture));
    }

    public static string Memory(PerformanceSnapshot snapshot)
    {
        return SizeFormatter.Format(snapshot.PrivateBytes);
    }

    public static string MemoryHint(PerformanceSnapshot snapshot)
    {
        return LocalizationSource.Instance.Format(
            "Diag.Metric.MemoryHint",
            SizeFormatter.Format(snapshot.ManagedBytes),
            SizeFormatter.Format(snapshot.WorkingSetBytes));
    }

    public static string MemoryPeak(PerformanceSnapshot snapshot)
    {
        return snapshot.SampleCount == 0
            ? LocalizationSource.Instance.Get("Diag.Metric.SessionPeakEmpty")
            : LocalizationSource.Instance.Format("Diag.Metric.SessionPeak", SizeFormatter.Format(snapshot.PrivatePeakBytes));
    }

    public static string Children(ChildProcessUsage? children)
    {
        if (children is null || children.Count == 0)
        {
            return LocalizationSource.Instance.Get("Diag.Metric.NoChildren");
        }

        var countText = LocalizationSource.Instance.PluralFormat(children.Count, "Diag.Metric.ChildWord");
        if (children.Items.Count == 0)
        {
            return countText;
        }

        var top = children.Items[0];
        var topText = top.Count > 1
            ? $"{top.Name} ×{top.Count} ({SizeFormatter.Format(top.PrivateBytes)})"
            : $"{top.Name} ({SizeFormatter.Format(top.PrivateBytes)})";
        return LocalizationSource.Instance.Format("Diag.Metric.LargestChild", countText, topText);
    }

    public static string Runtime(PerformanceSnapshot snapshot)
    {
        if (snapshot.ThreadCount <= 0 && snapshot.HandleCount <= 0)
        {
            return LocalizationSource.Instance.Get("Diag.Metric.ProcessUnavailable");
        }

        var threads = LocalizationSource.Instance.PluralFormat(snapshot.ThreadCount, "Diag.Metric.ThreadWord");
        var handles = LocalizationSource.Instance.PluralFormat(snapshot.HandleCount, "Diag.Metric.HandleWord");
        return $"{threads} / {handles}";
    }

    public static string Collections(PerformanceSnapshot snapshot)
    {
        return PerformanceText.Collections(snapshot.Gen0Collections, snapshot.Gen1Collections, snapshot.Gen2Collections);
    }

    public static string CollectionsWindow(PerformanceSnapshot snapshot)
    {
        var history = snapshot.History;
        return PerformanceText.Collections(history.Gen0Collections, history.Gen1Collections, history.Gen2Collections);
    }

    public static string Frame(PerformanceSnapshot snapshot)
    {
        return snapshot.FrameCount == 0
            ? LocalizationSource.Instance.Get("Diag.Metric.NoFrames")
            : PerformanceText.Delay(snapshot.FrameLastMs, snapshot.FramePeakMs);
    }

    public static string FrameHint(PerformanceSnapshot snapshot, double slowThresholdMs)
    {
        if (snapshot.FrameCount == 0)
        {
            return LocalizationSource.Instance.Get("Diag.Metric.FramesHintEmpty");
        }

        var avgText = Math.Round(snapshot.FrameAverageMs).ToString("N0", CoreLoc.CurrentCulture);
        if (snapshot.SlowFrameCount <= 0)
        {
            return LocalizationSource.Instance.Format("Diag.Metric.FramesNoSlow", avgText, slowThresholdMs);
        }

        var slowText = LocalizationSource.Instance.PluralFormat(snapshot.SlowFrameCount, "Diag.Metric.LongFrameWord");
        return LocalizationSource.Instance.Format("Diag.Metric.FramesHint", avgText, slowText, slowThresholdMs);
    }

    public static string Startup(PerformanceSnapshot snapshot)
    {
        return snapshot.StartupSeconds > 0
            ? snapshot.StartupSeconds.ToString("N2", CoreLoc.CurrentCulture) + " " + LocalizationSource.Instance.Get("Ui.Diag.Canvas.SecondsUnit")
            : LocalizationSource.Instance.Get("Diag.Metric.StartupUnknown");
    }

    public static string StartupHint(PerformanceSnapshot snapshot)
    {
        return snapshot.StartupSeconds > 0
            ? LocalizationSource.Instance.Get("Diag.Metric.StartupHint")
            : LocalizationSource.Instance.Get("Diag.Metric.StartupNotReported");
    }

    public static string Window(PerformanceSnapshot snapshot, DiagnosticsOptions options)
    {
        if (snapshot.SampleCount == 0)
        {
            return LocalizationSource.Instance.Get("Diag.Metric.WindowMetricsEmpty");
        }

        var samples = LocalizationSource.Instance.PluralFormat(snapshot.SampleCount, "Diag.Metric.SampleWord");
        var span = PerformanceText.Duration(TimeSpan.FromSeconds(snapshot.ObservedSpanSeconds));
        var metrics = LocalizationSource.Instance.Format("Diag.Metric.WindowMetrics", samples, span);

        if (snapshot.History.SpanSeconds <= snapshot.ObservedSpanSeconds + 1)
        {
            return $"{metrics} · {LocalizationSource.Instance.Format("Diag.Metric.WindowFull", PerformanceText.Duration(TimeSpan.FromSeconds(snapshot.History.SpanSeconds)))}";
        }

        var maxSpan = PerformanceText.Duration(TimeSpan.FromSeconds(options.WindowSamples * options.SampleInterval.TotalSeconds));
        return $"{metrics} ({LocalizationSource.Instance.Format("Diag.Metric.WindowLast", maxSpan)})";
    }

    public static string Stale(PerformanceSnapshot snapshot, DiagnosticsOptions options)
    {
        if (snapshot.CapturedAtUtc == DateTime.MinValue)
        {
            return string.Empty;
        }

        var age = DateTime.UtcNow - snapshot.CapturedAtUtc;
        if (age <= options.SampleInterval * 4)
        {
            return string.Empty;
        }

        return LocalizationSource.Instance.Format("Diag.Metric.Stale", PerformanceText.Duration(age));
    }

    public static string HitchesCaption(PerformanceHitches hitches, DiagnosticsOptions options)
    {
        var span = PerformanceText.Duration(TimeSpan.FromSeconds(Math.Max(0, hitches.SpanSeconds)));
        if (hitches.Total == 0)
        {
            return hitches.SpanSeconds < 1
                ? LocalizationSource.Instance.Format("Diag.Hitch.EmptyStart", options.HitchThresholdMs)
                : LocalizationSource.Instance.Format("Diag.Hitch.EmptyPeriod", options.HitchThresholdMs, span);
        }

        var word = LocalizationSource.Instance.PluralFormat(hitches.Total, "Diag.Hitch.Word");
        return LocalizationSource.Instance.Format("Diag.Hitch.Summary", word, options.HitchThresholdMs, span);
    }

    public static string HitchesHint(DiagnosticsOptions options)
    {
        return LocalizationSource.Instance.Format("Diag.Hitch.RingHint", options.HitchRowsMax);
    }

    public static PerformanceHitchText FormatHitch(PerformanceHitchRow row)
    {
        var time = row.TimeUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var delay = $"{Math.Round(row.DelayMs).ToString("N0", CoreLoc.CurrentCulture)} {LocalizationSource.Instance.Get("Ui.Diag.Canvas.MillisecondsUnit")}";
        var phase = string.IsNullOrWhiteSpace(row.Phase)
            ? LocalizationSource.Instance.Get("Diag.Hitch.NoPhase")
            : row.Phase;
        return new(time, delay, phase);
    }

    public static string ChartVerdict(PerformanceChartData data)
    {
        if (!data.HasData)
        {
            return LocalizationSource.Instance.Get("Diag.Chart.EmptyVerdict");
        }

        return data.HasHitches
            ? LocalizationSource.Instance.Format("Diag.Chart.PeakAtThreshold", Math.Round(data.PeakDelayMs), data.HitchThresholdMs)
            : LocalizationSource.Instance.Format("Diag.Chart.NoHitchesPeak", Math.Round(data.PeakDelayMs));
    }

    public static string ChartMemory(PerformanceChartData data)
    {
        if (!data.HasData || data.Points.Count == 0)
        {
            return string.Empty;
        }

        var latest = data.Points[^1].ManagedBytes;
        return LocalizationSource.Instance.Format(
            "Diag.Chart.MemoryRange",
            SizeFormatter.Format(data.MemoryMinBytes),
            SizeFormatter.Format(data.MemoryMaxBytes),
            SizeFormatter.Format(latest));
    }

    public static string ChartWindow(PerformanceChartData data, PerformanceChartWindow window)
    {
        var spanText = window switch
        {
            PerformanceChartWindow.Seconds30 => LocalizationSource.Instance.Get("Ui.Diag.Chart.Window30s"),
            PerformanceChartWindow.Seconds60 => LocalizationSource.Instance.Get("Ui.Diag.Chart.Window1m"),
            _ => LocalizationSource.Instance.Get("Ui.Diag.Chart.Window5m"),
        };

        if (!data.HasData)
        {
            return spanText;
        }

        var points = LocalizationSource.Instance.PluralFormat(data.Points.Count, "Diag.Chart.PointWord");
        return $"{spanText} · {points}";
    }

    public static string ChartPhases(PerformanceChartData data)
    {
        if (!data.HasData || data.Bands.Count == 0)
        {
            return string.Empty;
        }

        var names = data.Bands
            .Select(static band => band.Name)
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal);
        var joined = string.Join(", ", names);
        return joined.Length == 0
            ? string.Empty
            : LocalizationSource.Instance.Format("Diag.Chart.PhasesActive", joined);
    }

    public static string ChartDescription(PerformanceChartData data, DiagnosticsOptions options)
    {
        return LocalizationSource.Instance.Format("Ui.Diag.Chart.LegendDesc", options.HitchThresholdMs);
    }

    public static string BuildSummaryText(
        PerformanceSnapshot snapshot,
        DiagnosticsOptions options,
        IReadOnlyList<IDiagnosticsCard> cards)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Header", options.AppName, options.AppVersion));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Captured", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CoreLoc.CurrentCulture)));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.UiDelay", Delay(snapshot)));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Window", Window(snapshot, options)));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Memory", $"{Memory(snapshot)} ({MemoryHint(snapshot)})"));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Process", Runtime(snapshot)));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Collections", Collections(snapshot)));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Startup", $"{Startup(snapshot)} ({StartupHint(snapshot)})"));
        sb.AppendLine(LocalizationSource.Instance.Format("Diag.Summary.Frames", $"{Frame(snapshot)} ({FrameHint(snapshot, options.FrameSlowMs)})"));

        foreach (var card in cards)
        {
            sb.AppendLine();
            sb.AppendLine($"[{card.Title}]");
            foreach (var row in card.Rows)
            {
                if (row.HasColumns && row.Columns is { Count: > 0 })
                {
                    sb.AppendLine($"  {row.Key}: {string.Join(" · ", row.Columns)}");
                }
                else
                {
                    sb.AppendLine($"  {row.Key}: {row.Value}");
                }
            }
        }

        return sb.ToString();
    }

    public static string MachineProfileLog(MachineProfile machine)
    {
        var bitLabel = LogLocalization.Get(machine.Is64BitOperatingSystem ? "Log.Machine.Bit64" : "Log.Machine.Bit32");
        var gcKind = LogLocalization.Get(machine.ServerGarbageCollector ? "Log.Machine.GcServer" : "Log.Machine.GcWorkstation");
        var sessionKind = LogLocalization.Get(machine.RemoteSession ? "Log.Machine.SessionRemote" : "Log.Machine.SessionLocal");
        var animState = LogLocalization.Get(machine.ClientAreaAnimation ? "Log.Machine.AnimEnabled" : "Log.Machine.AnimDisabled");
        var privilege = LogLocalization.Get(machine.Elevated ? "Log.Machine.Admin" : "Log.Machine.Standard");
        var storage = LogLocalization.Get(machine.PortableStorage ? "Log.Machine.StoragePortable" : "Log.Machine.StorageProfile");

        return string.Join(
            " · ",
            LogLocalization.Format("Log.Machine.Version", machine.AppVersion, machine.Runtime, machine.Culture),
            LogLocalization.Format("Log.Machine.OS", machine.OperatingSystem, bitLabel),
            LogLocalization.Format(
                "Log.Machine.Cpu",
                machine.ProcessorCount,
                SizeFormatter.Format(machine.TotalMemoryBytes),
                SizeFormatter.Format(machine.GcMemoryLimitBytes)),
            LogLocalization.Format("Log.Machine.Gc", gcKind, machine.GcLatencyMode),
            LogLocalization.Format(
                "Log.Machine.Render",
                machine.RenderTier,
                machine.RenderMode,
                machine.DpiScale.ToString("0.##", CoreLoc.CurrentCulture)),
            LogLocalization.Format("Log.Machine.Session", sessionKind, animState),
            LogLocalization.Format("Log.Machine.Privileges", privilege, storage));
    }
}
