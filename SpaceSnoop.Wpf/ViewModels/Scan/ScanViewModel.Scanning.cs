using System.Diagnostics;
using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanViewModel
{
    private async Task<bool> ScanAsync(string path, CancellationToken external = default)
    {
        path = path?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (UncPath.IsIncompleteUnc(path))
        {
            _dialogs.Warning(
                LocalizationSource.Instance.Get("Scan.Title"),
                LocalizationSource.Instance.Get("Scan.Presentation.IncompleteUncFull"));
            return false;
        }

        DirectoryInfo directory;

        try
        {
            directory = new(path);
        }
        catch (Exception exception)
        {
            var cause = exception.Unwrap();
            _logger.ScanFailed(cause, path);
            _dialogs.Error(LocalizationSource.Instance.Get("Scan.ErrorTitle"), ScanTargetProbe.DescribeScanError(cause, path));
            return false;
        }

        var targetPath = Path.TrimEndingDirectorySeparator(directory.FullName);
        CancelPendingMemoryReturn();
        using var scanCts = new CancellationTokenSource();
        _cts = scanCts;
        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(scanCts.Token, external);
        Interlocked.Increment(ref _scanVersion);
        var token = runCts.Token;
        IsPickerOpen = false;
        IsScanning = true;
        ScanWasCancelled = false;
        ScanTargetPath = targetPath;
        StatusCaption = LocalizationSource.Instance.Format("Scan.Presentation.StatusScanning", targetPath);

        SelectedNode = null;
        var released = false;
        var resultApplied = false;
        var progressFinished = false;
        Task? measurement = null;

        try
        {
            Progress.ReportPhase(LocalizationSource.Instance.Get("Scan.Presentation.StagePreparing"));

            if (_networkDrives is not null)
            {
                await _networkDrives.WaitForPathAsync(
                    targetPath,
                    TimeSpan.FromSeconds(AppDefaults.McpNetworkDriveTimeoutSeconds),
                    token);
            }

            var probe = await ScanTargetProbe.CheckForScanAsync(targetPath, directory, token);

            if (probe.Status == PathProbeStatus.Cancelled)
            {
                throw new OperationCanceledException(token);
            }

            if (probe.Status == PathProbeStatus.TimedOut)
            {
                _uiDispatcher.Invoke(() => _dialogs.Warning(LocalizationSource.Instance.Get("Scan.Title"), ScanTargetProbe.FormatTimeoutMessage(targetPath)));
                return false;
            }

            if (probe.Status != PathProbeStatus.Exists)
            {
                var missingMessage = await ScanTargetProbe.DescribeMissingAsync(targetPath, token);
                _uiDispatcher.Invoke(() => _dialogs.Warning(LocalizationSource.Instance.Get("Scan.Title"), missingMessage));
                return false;
            }

            token.ThrowIfCancellationRequested();

            if (probe.Refusal is not null)
            {
                _logger.ScanRootLinkRejected(targetPath);
                _uiDispatcher.Invoke(() => _dialogs.Warning(LocalizationSource.Instance.Get("Scan.Title"), probe.Refusal));
                return false;
            }

            if (UncPath.IsUnc(targetPath))
            {
                NetworkDiscovery.Remember(targetPath);
            }

            var lastDriveChanged = await _uiDispatcher.InvokeAsync(() =>
            {
                var known = Drives.HasDrive(targetPath);
                Drives.AddDrive(targetPath);

                if (!known)
                {
                    Drives.LoadDriveLabels();
                }

                var changed = !_suppressPersist
                    && !string.Equals(_settings.GetStringValue(SettingsKeys.ScanLastDrive), targetPath, StringComparison.Ordinal);
                if (changed)
                {
                    _settings.SetValue(SettingsKeys.ScanLastDrive, targetPath);
                }

                released = ReleaseBeforeScan(directory);
                return changed;
            });

            var willUseMft = Preferences.MftEnabled
                && (!Preferences.MftRootOnly || ScanRunner.IsVolumeRoot(directory));
            var waitForMftFrame = ShouldWaitForMftFrame(
                willUseMft,
                Preferences.MftRawDisk,
                willUseMft && _runner.HasUsnCacheFor(directory.FullName));

            var customVolumeEstimate = ScanProgressViewModel.HasCustomVolumeUsedReader;
            var flushTask = lastDriveChanged
                ? Task.Run(() => Persist(_settings.Flush), CancellationToken.None)
                : Task.CompletedTask;
            var parallelismTask = Preferences.ResolveParallelismAsync(targetPath).WaitAsync(token);
            var estimateTask = willUseMft && customVolumeEstimate
                ? ScanProgressViewModel.EstimateTotalBytesAsync(directory, token)
                : Task.FromResult<long?>(null);
            var capacityTask = ReadCapacityAsync(directory.FullName, token);
            var frameTask = waitForMftFrame
                ? _performance.WaitForRenderedFrameAsync(token)
                : Task.CompletedTask;

            await Task.WhenAll(flushTask, parallelismTask, estimateTask, capacityTask, frameTask);
            token.ThrowIfCancellationRequested();

            var parallelism = await parallelismTask;
            var prefetchedCapacity = await capacityTask;
            long? estimatedBytes = null;

            if (customVolumeEstimate)
            {
                estimatedBytes = await estimateTask;
            }
            else if (ScanProgressViewModel.TryGetVolumeRoot(directory, out _) && prefetchedCapacity is { UsedBytes: > 0 } capacity)
            {
                estimatedBytes = capacity.UsedBytes;
            }

            var progress = Progress.Begin(
                directory,
                targetPath,
                parallelism,
                estimatedBytes,
                deferTimer: willUseMft,
                probeEstimate: customVolumeEstimate && !willUseMft);

            if (parallelism == 1 && Preferences.UseMultithreading && Preferences.MaxParallelism > 1)
            {
                _logger.ScanMediaLimited(targetPath, Preferences.MaxParallelism);
            }

            _logger.ScanStarted(targetPath, parallelism > 1, parallelism);

            var outcome = await RunTraversalAsync(directory, parallelism, progress, token);
            token.ThrowIfCancellationRequested();

            var elapsed = Progress.Finish(releaseMeasurement: false);
            progressFinished = true;
            var driveCapacity = string.Equals(
                Path.TrimEndingDirectorySeparator(outcome.Root.AbsolutePath),
                targetPath,
                StringComparison.OrdinalIgnoreCase)
                ? prefetchedCapacity
                : await ReadCapacityAsync(outcome.Root.AbsolutePath, token);
            var applied = Stopwatch.StartNew();

            Progress.ReportPhase(LocalizationSource.Instance.Get("Scan.Presentation.StageShowing"));
            _uiDispatcher.Invoke(() =>
            {
                var appliedResult = ApplyScanResultCore(outcome.Root, elapsed, Progress.Traversal, outcome.Notes, driveCapacity);
                var appliedVersion = Volatile.Read(ref _scanVersion);
                resultApplied = true;
                measurement = Progress.CompleteMeasurementAsync();

                if (appliedResult)
                {
                    ScheduleReturnScanMemory(outcome.Root, outcome.Notes.UsedMft, appliedVersion, outcome.Notes.UsedUsn);
                }

                Interlocked.CompareExchange(ref _cts, null, scanCts);
                IsScanning = false;
                StatusCaption = null;

                if (appliedResult)
                {
                    _notifier.Notify(
                        LocalizationSource.Instance.Format("Scan.Presentation.CompletedToast", outcome.Root.AbsolutePath, outcome.Root.TotalSizeText),
                        StatusSeverity.Success);
                }
            });

            _logger.ScanPhases((long)elapsed.TotalMilliseconds, (long)applied.Elapsed.TotalMilliseconds);

            if (resultApplied)
            {
                ScheduleDriveLabelsReload();
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            CancelledPath = path;
            CancelledReleasedPrevious = released;
            ScanWasCancelled = true;
            _logger.ScanCancelled(path);
            return false;
        }
        catch (Exception exception)
        {
            var cause = exception.Unwrap();
            var message = ScanTargetProbe.DescribeScanError(cause, path);
            _logger.ScanFailed(cause, path);
            _uiDispatcher.Invoke(() =>
            {
                _notifier.Notify(LocalizationSource.Instance.Format("Scan.Presentation.FailedToast", message), StatusSeverity.Error);
                _dialogs.Error(LocalizationSource.Instance.Get("Scan.ErrorTitle"), message);
            });
            return false;
        }
        finally
        {
            Interlocked.CompareExchange(ref _cts, null, scanCts);

            if (!progressFinished)
            {
                Progress.Finish(releaseMeasurement: false);
            }

            measurement ??= Progress.CompleteMeasurementAsync();

            if (!resultApplied)
            {
                IsScanning = false;
                StatusCaption = null;
            }

            await measurement;
        }
    }

    internal static bool ShouldWaitForMftFrame(bool willUseMft, bool rawDisk, bool hasUsnCache)
    {
        return willUseMft && !rawDisk && !hasUsnCache;
    }

    private static async Task<DriveCapacity?> ReadCapacityAsync(string path, CancellationToken token)
    {
        try
        {
            return await Task.Run(() => DriveCapacity.TryRead(path), token)
                .WaitAsync(TimeSpan.FromMilliseconds(AppDefaults.PathProbeTimeoutMs), token);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }
}
