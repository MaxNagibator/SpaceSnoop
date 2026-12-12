using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace SpaceSnoop.Core.Docker;

public sealed class DockerService
{
    private const string DockerExecutable = "docker";
    private static string CancelledDetail => Strings.Docker_Cancelled;
    private static string WaitStep => Strings.Docker_Step_WaitFree;

    private readonly IDockerProcessRunner _processRunner;
    private readonly IDockerFileSystem _fileSystem;
    private readonly IDockerDesktopSettingsProvider _settingsProvider;
    private readonly IDockerLegacyVhdxProvider _legacyVhdxProvider;
    private readonly DockerCompactOptions _compactOptions;
    private readonly Func<bool> _administratorCheck;

    public bool IsElevated => _administratorCheck();

    public DockerService(
        IDockerProcessRunner? processRunner = null,
        IDockerFileSystem? fileSystem = null,
        IDockerDesktopSettingsProvider? settingsProvider = null,
        DockerCompactOptions? compactOptions = null,
        IDockerLegacyVhdxProvider? legacyVhdxProvider = null,
        Func<bool>? administratorCheck = null)
    {
        _processRunner = processRunner ?? new SystemDockerProcessRunner();
        _fileSystem = fileSystem ?? new WindowsDockerFileSystem();
        _settingsProvider = settingsProvider ?? new DockerDesktopSettingsProvider();
        _legacyVhdxProvider = legacyVhdxProvider ?? new WindowsDockerLegacyVhdxProvider();
        _compactOptions = compactOptions ?? new DockerCompactOptions();
        _administratorCheck = administratorCheck ?? IsAdministrator;
    }

    public async Task<DockerSnapshot> GetSnapshotAsync(CancellationToken cancel = default)
    {
        var run = await RunAsync(DockerExecutable, "system df --format \"{{json .}}\"", cancel: cancel);

        return run.Failed
            ? DockerSnapshot.Unavailable(DescribeFailure(run, "docker system df"))
            : DockerSnapshot.Ok(DockerUsage.Parse(run.StdOut));
    }

    public async Task<IReadOnlyList<DockerObject>> GetInventoryAsync(CancellationToken cancel = default)
    {
        var run = await RunAsync(DockerExecutable, "system df -v --format \"{{json .}}\"", cancel: cancel);
        return run.Failed ? [] : DockerInventory.Parse(run.StdOut);
    }

    public async Task<string> RemoveAsync(DockerObject target, CancellationToken cancel = default)
    {
        if (target.InUse)
        {
            throw new InvalidOperationException(Strings.Docker_InUseError);
        }

        var args = target.Kind switch
        {
            DockerObjectKind.Image => $"image rm {target.Id}",
            DockerObjectKind.Container => $"container rm {target.Id}",
            DockerObjectKind.Volume => $"volume rm {target.Id}",
            _ => throw new ArgumentOutOfRangeException(nameof(target), target.Kind, null),
        };

        var run = await RunAsync(DockerExecutable, args, cancel: cancel);
        return run.Failed ? throw new InvalidOperationException(DescribeFailure(run, $"docker {args}")) : run.StdOut.Trim();
    }

    public (string Path, DockerFileMetrics Metrics)? GetDataDiskUsage()
    {
        var settings = _settingsProvider.Read();
        if (settings is null || !settings.WslEngineEnabled)
        {
            return null;
        }

        var path = LocateDataVhdx(settings);
        return path is null ? null : (path, _fileSystem.GetMetrics(path));
    }

    public async Task<string> PruneAsync(DockerCleanupTarget target, bool allUnused = false, CancellationToken cancel = default)
    {
        var args = target switch
        {
            DockerCleanupTarget.BuildCache => "builder prune -f",
            DockerCleanupTarget.DanglingImages => "image prune -f",
            DockerCleanupTarget.UnusedImages => "image prune -a -f",
            DockerCleanupTarget.StoppedContainers => "container prune -f",
            DockerCleanupTarget.UnusedVolumes => allUnused ? "volume prune -a -f" : "volume prune -f",
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

        var run = await RunAsync(DockerExecutable, args, cancel: cancel);

        return run.Failed ? throw new InvalidOperationException(DescribeFailure(run, $"docker {args}")) : run.StdOut.Trim();
    }

    public async Task<DockerCompactResult> CompactAsync(
        CancellationToken cancel = default,
        bool allowWslShutdownFallback = false,
        IProgress<DockerCompactStage>? progress = null,
        Action<DockerCompactStage>? stageChanged = null)
    {
        var steps = new List<DockerCompactStep>();
        ReportStage(DockerCompactStage.Preparing, progress, stageChanged);

        if (cancel.IsCancellationRequested)
        {
            return Canceled(null, steps);
        }

        var (failure, vhdx) = Prepare(steps);

        if (failure is { } prepared)
        {
            return prepared;
        }

        var (distroFailure, distributions) = await ReadDistributionsAsync(vhdx, steps, cancel);

        if (distroFailure is { } listed)
        {
            return listed;
        }

        // TODO: Проверить отдельным экспериментом fstrim в namespace держателя data-образа перед остановкой Docker.
        ReportStage(DockerCompactStage.Stopping, progress, stageChanged);
        var stop = allowWslShutdownFallback
            ? await HandleFallbackAsync(vhdx, distributions, true, steps, cancel)
            : await StopDockerAsync(vhdx, distributions, steps, cancel);

        if (stop.WasCanceled)
        {
            return Canceled(vhdx, steps, distributions: distributions);
        }

        if (stop.NeedsFallback)
        {
            return new(
                DockerCompactStatus.RequiresWslShutdownConfirmation,
                vhdx,
                null,
                null,
                steps.ToArray(),
                distributions);
        }

        if (!stop.IsReady)
        {
            return Failed(vhdx, null, null, steps, distributions);
        }

        if (!TryMeasure(vhdx, Strings.Docker_Step_MeasureBefore, steps, out var before))
        {
            return Failed(vhdx, null, null, steps, distributions);
        }

        ReportStage(DockerCompactStage.Compacting, progress, stageChanged);

        var (diskpartSucceeded, diskpartCanceled) = await RunDiskpartAsync(vhdx, steps, cancel);

        if (diskpartCanceled)
        {
            return Canceled(vhdx, steps, before, distributions);
        }

        TryMeasure(vhdx, Strings.Docker_Step_MeasureAfter, steps, out var after);

        if (!diskpartSucceeded)
        {
            return Failed(vhdx, before, after, steps, distributions);
        }

        return new(
            DockerCompactStatus.Succeeded,
            vhdx,
            before,
            after,
            steps.ToArray(),
            distributions);
    }

    private (DockerCompactResult? Failure, string Vhdx) Prepare(List<DockerCompactStep> steps)
    {
        var settings = _settingsProvider.Read();

        if (settings is null)
        {
            steps.Add(new(Strings.Docker_Step_DesktopSettings, false, Strings.Docker_Detail_SettingsMissing));
            return (Failed(null, null, null, steps), string.Empty);
        }

        if (!settings.WslEngineEnabled)
        {
            steps.Add(new(Strings.Docker_Step_BackendCheck, false, Strings.Docker_Detail_NotWsl2));
            return (Failed(null, null, null, steps), string.Empty);
        }

        var vhdx = LocateDataVhdx(settings);

        if (vhdx is null)
        {
            steps.Add(
                new(
                    Strings.Docker_Step_FindImage,
                    false,
                    Strings.Docker_Detail_ImageNotFound));

            return (Failed(null, null, null, steps), string.Empty);
        }

        steps.Add(new(Strings.Docker_Step_FindImage, true, vhdx));

        if (!_administratorCheck())
        {
            steps.Add(new(Strings.Docker_Step_AdminCheck, false, Strings.Docker_Detail_AdminRequired));
            return (Failed(null, null, null, steps), string.Empty);
        }

        steps.Add(new(Strings.Docker_Step_AdminCheck, true, Strings.Docker_Detail_AdminOk));

        return (null, vhdx);
    }

    private async Task<(DockerCompactResult? Failure, IReadOnlyList<string> Distributions)> ReadDistributionsAsync(
        string vhdx,
        List<DockerCompactStep> steps,
        CancellationToken cancel)
    {
        var distroResult = await ListDockerDistrosAsync(cancel);

        if (distroResult.IsCanceled)
        {
            steps.Add(new(Strings.Docker_Step_WslCheck, false, CancelledDetail));
            return (Canceled(vhdx, steps), distroResult.Distributions);
        }

        if (distroResult.IsFailed)
        {
            steps.Add(new(Strings.Docker_Step_WslCheck, false, DescribeFailure(distroResult.Run, "wsl --list --quiet")));
            return (Failed(vhdx, null, null, steps, distroResult.Distributions), distroResult.Distributions);
        }

        steps.Add(new(Strings.Docker_Step_WslCheck, true, string.Join(", ", distroResult.Distributions)));

        return (null, distroResult.Distributions);
    }

    private bool TryMeasure(
        string vhdx,
        string step,
        List<DockerCompactStep> steps,
        out DockerCompactMeasurement? measurement)
    {
        try
        {
            var value = ToMeasurement(_fileSystem.GetMetrics(vhdx));

            measurement = value;
            steps.Add(new(step, true, DescribeMeasurement(value)));

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            measurement = null;
            steps.Add(new(step, false, ex.Message));

            return false;
        }
    }

    private async Task<(bool Succeeded, bool Canceled)> RunDiskpartAsync(
        string vhdx,
        List<DockerCompactStep> steps,
        CancellationToken cancel)
    {
        if (cancel.IsCancellationRequested)
        {
            steps.Add(new(Strings.Docker_Step_DiskpartCompact, false, Strings.Docker_CancelledBeforeDiskpart));
            return (false, true);
        }

        var escapedVhdx = vhdx.Replace("\"", "\"\"");
        var script = $"select vdisk file=\"{escapedVhdx}\"\r\ncompact vdisk\r\nexit\r\n";
        var compact = await RunAsync(
            "diskpart",
            string.Empty,
            stdin: script,
            cancel: CancellationToken.None,
            timeout: _compactOptions.CompactTimeout);

        if (compact.Canceled)
        {
            steps.Add(new(Strings.Docker_Step_DiskpartCompact, false, Strings.Docker_CancelledProcessTerminated));
            return (false, true);
        }

        var succeeded = compact.Succeeded && !ContainsDiskpartError(compact);

        steps.Add(
            new(
                Strings.Docker_Step_DiskpartCompact,
                succeeded,
                succeeded ? Strings.Docker_Detail_Compacted : DescribeFailure(compact, "diskpart")));

        return (succeeded, false);
    }

    private async Task<DockerStopResult> StopDockerAsync(
        string vhdx,
        IReadOnlyList<string> distributions,
        List<DockerCompactStep> steps,
        CancellationToken cancel)
    {
        var stop = await RunAsync(DockerExecutable, "desktop stop", cancel: cancel);
        if (stop.Canceled)
        {
            steps.Add(new(Strings.Docker_Step_StopDesktop, false, Strings.Docker_CancelledProcessTerminated));
            return DockerStopResult.CanceledResult;
        }

        if (stop.Failed)
        {
            steps.Add(new(Strings.Docker_Step_StopDesktop, false, DescribeFailure(stop, "docker desktop stop")));
            return await HandleFallbackAsync(vhdx, distributions, false, steps, cancel);
        }

        steps.Add(new(Strings.Docker_Step_StopDesktop, true, Strings.Docker_Detail_CommandDone) { StopsDocker = true });
        var wait = await WaitForDockerReleaseAsync(vhdx, cancel);
        if (wait.WasCanceled)
        {
            steps.Add(new(WaitStep, false, CancelledDetail));
            return DockerStopResult.CanceledResult;
        }

        if (wait.IsReady)
        {
            steps.Add(new(WaitStep, true, Strings.Docker_Detail_DesktopStoppedFree));
            return DockerStopResult.ReadyResult;
        }

        steps.Add(new(WaitStep, false, wait.Detail));
        return await HandleFallbackAsync(vhdx, distributions, false, steps, cancel);
    }

    private static void ReportStage(
        DockerCompactStage stage,
        IProgress<DockerCompactStage>? progress,
        Action<DockerCompactStage>? stageChanged)
    {
        progress?.Report(stage);
        stageChanged?.Invoke(stage);
    }

    private async Task<DockerStopResult> HandleFallbackAsync(
        string vhdx,
        IReadOnlyList<string> distributions,
        bool allowWslShutdownFallback,
        List<DockerCompactStep> steps,
        CancellationToken cancel)
    {
        if (!allowWslShutdownFallback)
        {
            steps.Add(
                new(
                    Strings.Docker_Step_ConfirmWsl,
                    false,
                    Strings.Format_Docker_Detail_WslShutdownNeeded(string.Join(", ", distributions))));

            return DockerStopResult.FallbackResult;
        }

        var shutdown = await RunAsync("wsl", "--shutdown", cancel: cancel);
        if (shutdown.Canceled)
        {
            steps.Add(new(Strings.Docker_Step_StopWsl, false, Strings.Docker_CancelledProcessTerminated));
            return DockerStopResult.CanceledResult;
        }

        if (shutdown.Failed)
        {
            steps.Add(new(Strings.Docker_Step_StopWsl, false, DescribeFailure(shutdown, "wsl --shutdown")));
            return DockerStopResult.FailedResult;
        }

        steps.Add(new(Strings.Docker_Step_StopWsl, true, Strings.Docker_Detail_WslFallbackDone) { StopsDocker = true });
        var wait = await WaitForFileReleaseAsync(vhdx, cancel);
        if (wait.WasCanceled)
        {
            steps.Add(new(WaitStep, false, CancelledDetail));
            return DockerStopResult.CanceledResult;
        }

        if (!wait.IsReady)
        {
            steps.Add(new(WaitStep, false, wait.Detail));
            return DockerStopResult.FailedResult;
        }

        steps.Add(new(WaitStep, true, Strings.Docker_Detail_ImageFree));
        return DockerStopResult.ReadyResult;
    }

    private async Task<DockerWaitResult> WaitForDockerReleaseAsync(string vhdx, CancellationToken cancel)
    {
        var stopwatch = Stopwatch.StartNew();
        string detail;

        do
        {
            var status = await RunAsync(DockerExecutable, "desktop status", cancel: cancel);
            if (status.Canceled)
            {
                return DockerWaitResult.CanceledResult;
            }

            if (status.Failed)
            {
                detail = DescribeFailure(status, "docker desktop status");
            }
            else if (IsDockerStopped(status.StdOut) && _fileSystem.IsAvailable(vhdx))
            {
                return DockerWaitResult.ReadyResult;
            }
            else
            {
                detail = Strings.Docker_Detail_StillBusy;
            }

            try
            {
                await Task.Delay(_compactOptions.StatusPollInterval, cancel);
            }
            catch (OperationCanceledException)
            {
                return DockerWaitResult.CanceledResult;
            }
        } while (stopwatch.Elapsed < _compactOptions.StopTimeout);

        return new(false, false, Strings.Format_Docker_Detail_StopWaitTimeout(_compactOptions.StopTimeout.TotalSeconds, detail));
    }

    private async Task<DockerWaitResult> WaitForFileReleaseAsync(string vhdx, CancellationToken cancel)
    {
        var stopwatch = Stopwatch.StartNew();

        do
        {
            if (_fileSystem.IsAvailable(vhdx))
            {
                return DockerWaitResult.ReadyResult;
            }

            try
            {
                await Task.Delay(_compactOptions.StatusPollInterval, cancel);
            }
            catch (OperationCanceledException)
            {
                return DockerWaitResult.CanceledResult;
            }
        } while (stopwatch.Elapsed < _compactOptions.StopTimeout);

        return new(false, false, Strings.Format_Docker_Detail_WslWaitTimeout(_compactOptions.StopTimeout.TotalSeconds));
    }

    private async Task<DockerDistroResult> ListDockerDistrosAsync(CancellationToken cancel)
    {
        var run = await RunAsync("wsl", "--list --quiet", Encoding.Unicode, cancel);
        if (run.Canceled)
        {
            return DockerDistroResult.CanceledResult;
        }

        if (run.Failed)
        {
            return new([], run, false);
        }

        var distros = run.StdOut
            .Split(['\r', '\n', '\0'], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return distros.Length == 0
            || !distros.Any(x => x.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase))
                ? new([], new(-1, string.Empty, Strings.Docker_Detail_NoWslDistros), false)
                : new(distros, run, false);
    }

    private string? LocateDataVhdx(DockerDesktopSettings settings)
    {
        var candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(settings.CustomWslDistroDir))
        {
            candidates.Add(Path.Combine(NormalizePath(settings.CustomWslDistroDir.Trim()), "disk", "docker_data.vhdx"));
        }

        var localDockerPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localDockerPath))
        {
            candidates.Add(Path.Combine(localDockerPath, "Docker", "wsl", "disk", "docker_data.vhdx"));
        }

        return candidates.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(_fileSystem.FileExists)
            ?? _legacyVhdxProvider.Locate().FirstOrDefault(_fileSystem.FileExists);
    }

    private async Task<DockerProcessResult> RunAsync(
        string fileName,
        string arguments,
        Encoding? outputEncoding = null,
        CancellationToken cancel = default,
        string? stdin = null,
        TimeSpan? timeout = null)
    {
        return await _processRunner.RunAsync(
            fileName,
            arguments,
            new(timeout ?? _compactOptions.ProcessTimeout, outputEncoding, stdin),
            cancel);
    }

    private static DockerCompactMeasurement ToMeasurement(DockerFileMetrics metrics)
    {
        return new(metrics.LogicalBytes, metrics.AllocatedBytes);
    }

    private static string DescribeMeasurement(DockerCompactMeasurement measurement)
    {
        return Strings.Format_Docker_Detail_Measurement(measurement.LogicalText, measurement.AllocatedText);
    }

    private static bool IsDockerStopped(string output)
    {
        var lines = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.Trim())
            .ToArray();

        var statusLine = lines.FirstOrDefault(x => x.StartsWith("Status", StringComparison.OrdinalIgnoreCase));

        if (statusLine is not null)
        {
            var status = statusLine["Status".Length..].Trim().TrimStart(':').Trim();
            return IsStoppedValue(status);
        }

        return lines.Any(x => x.Contains("is not running", StringComparison.OrdinalIgnoreCase)
            || x.Contains("is stopped", StringComparison.OrdinalIgnoreCase)
            // Docker can return these status markers in its own output on Russian installations.
#pragma warning disable KSL005
            || x.Contains("не запущен", StringComparison.OrdinalIgnoreCase)
            || x.Contains("не работает", StringComparison.OrdinalIgnoreCase));
#pragma warning restore KSL005
    }

    private static bool IsStoppedValue(string status)
    {
        return status.Equals("stopped", StringComparison.OrdinalIgnoreCase)
            || status.Equals("not running", StringComparison.OrdinalIgnoreCase)
            || status.Equals("inactive", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsDiskpartError(DockerProcessResult run)
    {
        if (!run.Succeeded)
        {
            return true;
        }

        return $"{run.StdOut}\n{run.StdErr}"
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x.Contains("DiskPart error:", StringComparison.OrdinalIgnoreCase)
                || x.Contains("has encountered an error", StringComparison.OrdinalIgnoreCase)
                || x.Contains("failed to compact", StringComparison.OrdinalIgnoreCase)
                // DiskPart emits these failure markers in its own output on Russian Windows.
#pragma warning disable KSL005
                || x.Contains("не удалось сжать", StringComparison.OrdinalIgnoreCase)
                || x.Contains("обнаружил ошиб", StringComparison.OrdinalIgnoreCase));
#pragma warning restore KSL005
    }

    private static string NormalizePath(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return $@"\\{path[8..]}";
        }

        return path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) ? path[4..] : path;
    }

    private static DockerCompactResult Failed(
        string? vhdx,
        DockerCompactMeasurement? before,
        DockerCompactMeasurement? after,
        IReadOnlyList<DockerCompactStep> steps,
        IReadOnlyList<string>? distributions = null)
    {
        return new(DockerCompactStatus.Failed, vhdx, before, after, steps, distributions ?? []);
    }

    private static DockerCompactResult Canceled(
        string? vhdx,
        IReadOnlyList<DockerCompactStep> steps,
        DockerCompactMeasurement? before = null,
        IReadOnlyList<string>? distributions = null)
    {
        return new(DockerCompactStatus.Canceled, vhdx, before, null, steps, distributions ?? []);
    }

    private static string DescribeFailure(DockerProcessResult run, string command)
    {
        if (run.Canceled)
        {
            return CancelledDetail;
        }

        if (run.TimedOut)
        {
            return Strings.Format_Docker_Command_TimedOut(command);
        }

        if (run.LaunchError is not null)
        {
            var elevation = run.LaunchError.Contains("elevation", StringComparison.OrdinalIgnoreCase)
                || run.LaunchError.Contains("740", StringComparison.Ordinal);

            return elevation
                ? Strings.Format_Docker_Command_AdminToRun(command)
                : Strings.Format_Docker_Command_LaunchError(command, run.LaunchError);
        }

        if (run.ExitCode == 740)
        {
            return Strings.Format_Docker_Command_RequiresAdmin(command);
        }

        var message = run.StdErr.Trim();
        return message.Length > 0 ? message : Strings.Format_Docker_Command_ExitCode(command, run.ExitCode);
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private sealed record DockerStopResult(bool IsReady, bool NeedsFallback, bool WasCanceled)
    {
        public static DockerStopResult ReadyResult { get; } = new(true, false, false);

        public static DockerStopResult FallbackResult { get; } = new(false, true, false);

        public static DockerStopResult FailedResult { get; } = new(false, false, false);

        public static DockerStopResult CanceledResult { get; } = new(false, false, true);
    }

    private sealed record DockerWaitResult(bool IsReady, bool WasCanceled, string Detail)
    {
        public static DockerWaitResult ReadyResult { get; } = new(true, false, string.Empty);

        public static DockerWaitResult CanceledResult { get; } = new(false, true, CancelledDetail);
    }

    private sealed record DockerDistroResult(
        IReadOnlyList<string> Distributions,
        DockerProcessResult Run,
        bool IsCanceled)
    {
        public bool IsFailed => !IsCanceled && !Run.Succeeded;

        public static DockerDistroResult CanceledResult { get; } = new([], new(-1, string.Empty, string.Empty, Canceled: true), true);
    }
}
