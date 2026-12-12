using SpaceSnoop.Wpf.Bootstrap.Platform;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static class SyncProfileValidation
{
    internal static string FormatMirrorWarning(bool withoutRecycleBin, bool permanentNetworkDelete)
    {
        if (withoutRecycleBin)
        {
            return permanentNetworkDelete
                ? Strings.Sync_Profile_MirrorNoBinAllowed
                : Strings.Sync_Profile_MirrorNoBinBlocked;
        }

        return permanentNetworkDelete
            ? Strings.Sync_Profile_MirrorBinAllowed
            : Strings.Sync_Profile_MirrorBinAsk;
    }

    internal static async Task<string?> RefuseSchedulingAsync(
        Func<(string Left, string Right, bool TimeInvalid)> capture,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var input = capture();

            if (input.Left.Length == 0 || input.Right.Length == 0)
            {
                return Strings.Sync_Profile_SpecifyBothFolders;
            }

            if (UncPath.IsIncompleteUnc(input.Left) || UncPath.IsIncompleteUnc(input.Right))
            {
                return Strings.Sync_Profile_IncompleteUnc;
            }

            var leftProbe = await PathProbe.CheckAsync(input.Left, timeoutMs, cancellationToken);

            if (leftProbe.Status == PathProbeStatus.Cancelled)
            {
                return null;
            }

            if (input != capture())
            {
                continue;
            }

            if (leftProbe.Status == PathProbeStatus.TimedOut)
            {
                return Strings.Sync_Profile_NetworkTimeout;
            }

            if (leftProbe.Status != PathProbeStatus.Exists)
            {
                return Strings.Sync_Profile_FolderMissing;
            }

            var rightProbe = await PathProbe.CheckAsync(input.Right, timeoutMs, cancellationToken);

            if (rightProbe.Status == PathProbeStatus.Cancelled)
            {
                return null;
            }

            if (input != capture())
            {
                continue;
            }

            if (rightProbe.Status == PathProbeStatus.TimedOut)
            {
                return Strings.Sync_Profile_NetworkTimeout;
            }

            if (rightProbe.Status != PathProbeStatus.Exists)
            {
                return Strings.Sync_Profile_FolderMissing;
            }

            string? refusal;

            try
            {
                refusal = await Task.Run(() => SyncRootsCheck.Refusal(input.Left, input.Right), cancellationToken)
                    .WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, timeoutMs)), cancellationToken);
            }
            catch (TimeoutException)
            {
                return Strings.Sync_Profile_NetworkTimeout;
            }

            if (input != capture())
            {
                continue;
            }

            if (refusal is not null)
            {
                return refusal;
            }

            return input.TimeInvalid ? Strings.Sync_Profile_InvalidTime : null;
        }
    }
}
