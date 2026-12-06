using ModelContextProtocol;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed partial class McpScanTools
{
    private const string ArchiveTool = "archive_directory";

    internal static Func<string, bool> SupportsRecycleBin { get; set; } = RecycleBin.SupportsRecycleBin;

    public async Task<string> ArchiveDirectoryAsync(string path, bool deleteOriginal, bool dryRun, CancellationToken cancellationToken)
    {
        path = path.Trim();

        if (!dryRun)
        {
            McpGuards.RequireMutations(preferences, logger, ArchiveTool);
        }

        if (deleteOriginal && path.Length > 0)
        {
            await RequireArchiveRecycleBinAsync(path, cancellationToken).ConfigureAwait(false);
        }

        var directory = McpDispatch.Run(() => ResolveArchiveDirectory(path));
        if (deleteOriginal && !string.Equals(path, directory.AbsolutePath, StringComparison.Ordinal))
        {
            await RequireArchiveRecycleBinAsync(directory.AbsolutePath, cancellationToken).ConfigureAwait(false);
        }

        var request = await Task.Run(() => scan.CreateArchiveRequest(directory, deleteOriginal), cancellationToken)
            .WaitAsync(cancellationToken).ConfigureAwait(false);

        if (dryRun)
        {
            logger.McpToolInvoked(ArchiveTool, string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\", dry-run", path));

            McpDispatch.Run(() =>
            {
                RequireCurrentArchiveDirectory(path, directory);
                return true;
            });
            return BuildArchivePlan(request);
        }

        var run = McpDispatch.Run(() => PrepareArchiveRun(path, directory, request, cancellationToken));

        var outcome = await run.ConfigureAwait(false);

        return McpDispatch.Run(() =>
        {
            if (outcome.ArchivePath is null)
            {
                throw new McpException(Strings.English.Format_Mcp_Archive_Failed(outcome.StatusText));
            }

            return McpFormat.Serialize(
                new McpArchiveResult(
                    request.SourcePath,
                    outcome.ArchivePath,
                    request.EstimatedFiles,
                    outcome.OriginalDeleted,
                    outcome.StatusText,
                    state.ReadScanState()));
        });
    }

    private static async Task RequireArchiveRecycleBinAsync(string path, CancellationToken token)
    {
        if (!await Task.Run(() => SupportsRecycleBin(path), token).WaitAsync(token).ConfigureAwait(false))
        {
            throw new McpException(Strings.English.Format_Mcp_Archive_NoRecycleBin(path));
        }
    }

    private static string BuildArchivePlan(ArchiveRequest request)
    {
        return McpFormat.Serialize(
            new McpArchivePlan(
                request.SourcePath,
                request.TargetPath,
                request.EstimatedFiles,
                request.TotalBytes,
                SizeFormatter.FormatEnglish(request.TotalBytes),
                request.DeleteOriginal));
    }

    private Task<ArchiveOutcome> PrepareArchiveRun(
        string path,
        DirectorySpace verifiedDirectory,
        ArchiveRequest request,
        CancellationToken cancellationToken)
    {
        if (scan.IsScanning)
        {
            logger.McpToolRejected(ArchiveTool, BusyReason);
            throw new McpException(ScanBusyMessage);
        }

        RequireCurrentArchiveDirectory(path, verifiedDirectory);
        logger.McpMutationRequested(
            ArchiveTool,
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\" -> \"{1}\", ~{2} files, delete original to Recycle Bin: {3}", request.SourcePath, request.TargetPath, request.EstimatedFiles, request.DeleteOriginal));

        notifier.Notify(Strings.Format_Mcp_Archive_Toast(request.SourcePath), StatusSeverity.Warning);

        return scan.ArchiveFromAutomationAsync(verifiedDirectory, request, cancellationToken);
    }

    private void RequireCurrentArchiveDirectory(string path, DirectorySpace verifiedDirectory)
    {
        if (!ReferenceEquals(ResolveArchiveDirectory(path), verifiedDirectory))
        {
            throw new McpException(Strings.English.Mcp_Archive_TreeChanged);
        }

    }

    private DirectorySpace ResolveArchiveDirectory(string path)
    {
        if (path.Length == 0)
        {
            throw new McpException(Strings.English.Mcp_Archive_PathRequired);
        }

        if (scan.FindForAutomation(path) is not { } space)
        {
            throw new McpException(Strings.English.Format_Mcp_Archive_NotInScan(path));
        }

        if (space is not DirectorySpace dir)
        {
            throw new McpException(Strings.English.Format_Mcp_Archive_NotADirectory(path));
        }

        if (scan.IsScanRoot(space) || dir.Parent is not DirectorySpace)
        {
            throw new McpException(Strings.English.Format_Mcp_Archive_RootRefusal(path));
        }

        return dir;
    }
}
