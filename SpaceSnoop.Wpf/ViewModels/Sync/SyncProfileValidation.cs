using SpaceSnoop.Wpf.Bootstrap.Platform;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static class SyncProfileValidation
{
    internal static string FormatMirrorWarning(bool withoutRecycleBin, bool permanentNetworkDelete)
    {
        if (withoutRecycleBin)
        {
            return LocalizationSource.Instance.Get(
                permanentNetworkDelete ? "Sync.Profile.MirrorNoBinAllowed" : "Sync.Profile.MirrorNoBinBlocked");
        }

        return LocalizationSource.Instance.Get(
            permanentNetworkDelete ? "Sync.Profile.MirrorBinAllowed" : "Sync.Profile.MirrorBinAsk");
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
                return LocalizationSource.Instance.Get("Sync.Profile.SpecifyBothFolders");
            }

            if (UncPath.IsIncompleteUnc(input.Left) || UncPath.IsIncompleteUnc(input.Right))
            {
                return LocalizationSource.Instance.Get("Sync.Profile.IncompleteUnc");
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
                return LocalizationSource.Instance.Get("Sync.Profile.NetworkTimeout");
            }

            if (leftProbe.Status != PathProbeStatus.Exists)
            {
                return LocalizationSource.Instance.Get("Sync.Profile.FolderMissing");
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
                return LocalizationSource.Instance.Get("Sync.Profile.NetworkTimeout");
            }

            if (rightProbe.Status != PathProbeStatus.Exists)
            {
                return LocalizationSource.Instance.Get("Sync.Profile.FolderMissing");
            }

            string? refusal;

            try
            {
                refusal = await Task.Run(() => SyncRootsCheck.Refusal(input.Left, input.Right), cancellationToken)
                    .WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, timeoutMs)), cancellationToken);
            }
            catch (TimeoutException)
            {
                return LocalizationSource.Instance.Get("Sync.Profile.NetworkTimeout");
            }

            if (input != capture())
            {
                continue;
            }

            if (refusal is not null)
            {
                return refusal;
            }

            return input.TimeInvalid ? LocalizationSource.Instance.Get("Sync.Profile.InvalidTime") : null;
        }
    }
}
