using ModelContextProtocol;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed class McpCleanupTools(
    ISettingsStore settings,
    CleanupService cleanup,
    Func<TimeSpan, IReadOnlyList<CleanupTarget>> catalogSource,
    McpPreferences preferences,
    ICleanupAutomation automation,
    McpNavigator navigator,
    ToastNotifier notifier,
    ILogger logger)
{
    private const string RunTool = "cleanup_run";

    public async Task<string> ScanAsync(string[]? targets, CancellationToken cancellationToken)
    {
        var wanted = Normalize(targets);

        logger.McpToolInvoked("cleanup_scan", wanted.Count == 0 ? "all targets" : string.Join(", ", wanted));

        var minAgeHours = MinAgeHours();
        var catalog = catalogSource(TimeSpan.FromHours(minAgeHours));
        var selected = Select(catalog, wanted, targets is not null);
        var measured = await MeasureAllAsync(selected, cancellationToken).ConfigureAwait(false);
        var reclaimable = measured.Where(static item => item.Cleanable).ToList();

        return McpFormat.Serialize(
            new McpCleanupReport(
                minAgeHours,
                measured.Sum(static item => item.Bytes),
                SizeFormatter.FormatEnglish(measured.Sum(static item => item.Bytes)),
                measured.Sum(static item => item.Files),
                reclaimable.Sum(static item => item.Bytes),
                SizeFormatter.FormatEnglish(reclaimable.Sum(static item => item.Bytes)),
                measured));
    }

    public async Task<string> RunAsync(string[]? targets, bool dryRun, CancellationToken cancellationToken)
    {
        var wanted = Normalize(targets);

        logger.McpToolInvoked(RunTool, $"{string.Join(", ", wanted)}, {(dryRun ? "dry-run" : "execute")}");

        var minAgeHours = MinAgeHours();
        var catalog = catalogSource(TimeSpan.FromHours(minAgeHours));

        if (wanted.Count == 0)
        {
            throw new McpException(string.Format(System.Globalization.CultureInfo.InvariantCulture, "No cleanup targets were specified. Available: {0}.", Ids(catalog)));
        }

        var selected = Select(catalog, wanted, true);

        if (!dryRun)
        {
            McpGuards.RequireMutations(preferences, logger, RunTool);
            McpDispatch.Run(EnsureIdle);
        }

        var measured = await MeasureAllAsync(selected, cancellationToken).ConfigureAwait(false);
        var ready = measured.Where(static item => item.Cleanable).ToList();
        var plannedBytes = ready.Sum(static item => item.Bytes);
        var plannedFiles = ready.Sum(static item => item.Files);

        if (dryRun)
        {
            return McpFormat.Serialize(
                new McpCleanupRun(
                    true,
                    CleanupConsent.None,
                    ready.Count == 0
                        ? "Nothing to clean: the specified targets are empty or unavailable."
                        : "Cleanup plan. Running requires dryRun=false and user confirmation in the application window.",
                    minAgeHours,
                    plannedBytes,
                    SizeFormatter.FormatEnglish(plannedBytes),
                    plannedFiles,
                    0,
                    SizeFormatter.FormatEnglish(0),
                    0,
                    0,
                    false,
                    measured));
        }

        if (ready.Count == 0)
        {
            throw new McpException("Nothing to clean: the specified targets are empty or unavailable.");
        }

        List<string> ids = [.. ready.Select(static item => item.Id)];
        var outcome = await McpDispatch.Run(() => StartRun(ids, cancellationToken)).ConfigureAwait(false);

        if (outcome.Consent != CleanupConsent.Granted)
        {
            logger.McpToolRejected(RunTool, outcome.StatusText);

            throw new McpException(outcome.StatusText);
        }

        if (outcome.Failed)
        {
            throw new McpException(outcome.StatusText);
        }

        return McpFormat.Serialize(
            new McpCleanupRun(
                false,
                outcome.Consent,
                outcome.StatusText,
                minAgeHours,
                plannedBytes,
                SizeFormatter.FormatEnglish(plannedBytes),
                plannedFiles,
                outcome.FreedBytes,
                SizeFormatter.FormatEnglish(outcome.FreedBytes),
                outcome.Deleted,
                outcome.Skipped,
                outcome.Cancelled,
                measured));
    }

    private void EnsureIdle()
    {
        if (automation.IsBusy)
        {
            logger.McpToolRejected(RunTool, "page is busy with an operation");

            throw new McpException("The Cleanup page is currently busy with another operation.");
        }

        if (automation.IsModalBusy)
        {
            logger.McpToolRejected(RunTool, "window is busy with a dialog");

            throw new McpException("Another dialog is open in the application window – confirmation cannot be shown.");
        }
    }

    private Task<CleanupOutcome> StartRun(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        EnsureIdle();

        navigator.DeferOrNavigate(SectionKey.Cleanup);
        notifier.Notify(Strings.Mcp_Cleanup_ConfirmToast, StatusSeverity.Warning);

        return automation.CleanFromAutomationAsync(ids, cancellationToken);
    }

    private int MinAgeHours()
    {
        return Math.Clamp(
            settings.GetInt(SettingsKeys.CleanupMinAgeHours, AppDefaults.CleanupMinAgeHoursDefault),
            AppDefaults.CleanupMinAgeHoursMin,
            AppDefaults.CleanupMinAgeHoursMax);
    }

    private async Task<List<McpCleanupTarget>> MeasureAllAsync(List<CleanupTarget> selected, CancellationToken cancellationToken)
    {
        List<McpCleanupTarget> measured = [];

        foreach (var target in selected)
        {
            measured.Add(await MeasureAsync(target, cancellationToken).ConfigureAwait(false));
        }

        return measured;
    }

    private static List<string> Normalize(string[]? targets)
    {
        if (targets is null)
        {
            return [];
        }

        List<string> wanted = [];

        foreach (var target in targets)
        {
            if (target is null)
            {
                continue;
            }

            var id = target.Trim();

            if (id.Length > 0 && !wanted.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                wanted.Add(id);
            }
        }

        return wanted;
    }

    private static List<CleanupTarget> Select(IReadOnlyList<CleanupTarget> catalog, List<string> wanted, bool requested)
    {
        if (wanted.Count == 0)
        {
            return requested
                ? throw new McpException(string.Format(System.Globalization.CultureInfo.InvariantCulture, "No cleanup targets were specified. Available: {0}.", Ids(catalog)))
                : [.. catalog];
        }

        List<CleanupTarget> selected = [];

        foreach (var id in wanted)
        {
            var target = catalog.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpException(string.Format(System.Globalization.CultureInfo.InvariantCulture, "Cleanup target \"{0}\" is unknown. Available: {1}.", id, Ids(catalog)));

            selected.Add(target);
        }

        return selected;
    }

    private static string Ids(IReadOnlyList<CleanupTarget> catalog)
    {
        return string.Join(", ", catalog.Select(static item => item.Id));
    }

    private async Task<McpCleanupTarget> MeasureAsync(CleanupTarget target, CancellationToken cancellationToken)
    {
        try
        {
            var measurement = await cleanup.MeasureAsync(target, cancellationToken).ConfigureAwait(false);

            return Describe(target, measurement, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.CleanupMeasureFailed(exception, target.Id);

            return Describe(target, default, exception.Message);
        }
    }

    private static McpCleanupTarget Describe(CleanupTarget target, CleanupMeasurement measurement, string? error)
    {
        var unreadable = measurement.Unreadable ?? [];
        var reported = unreadable.Take(AppDefaults.McpEntryLimitDefault).ToList();
        var path = string.IsNullOrEmpty(measurement.ResolvedPath) ? target.Path : measurement.ResolvedPath;

        return new(
            target.Id,
            McpCleanupText.Name(target),
            McpCleanupText.Description(target),
            target.Kind,
            path,
            measurement.Availability,
            McpCleanupText.Availability(measurement.Availability),
            measurement.Availability == CleanupAvailability.Available && measurement.Files > 0,
            measurement.Bytes,
            SizeFormatter.FormatEnglish(measurement.Bytes),
            measurement.Files,
            reported,
            unreadable.Count - reported.Count,
            error);
    }
}
