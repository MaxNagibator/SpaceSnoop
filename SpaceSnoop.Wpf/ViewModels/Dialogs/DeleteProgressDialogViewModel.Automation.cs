using System.Diagnostics;

namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

public sealed partial class DeleteProgressDialogViewModel
{
    private const double AutomationChunkSeconds = 12.4;

    internal void ShowRunningForAutomation(int done)
    {
        IsRunning = true;
        StatusText = RunningStatus;
        DiagnosticsText = LocalizationSource.Instance.Get("Dialog.Delete.DiagDemo");

        long freed = 0;
        long recycled = 0;

        for (var index = 0; index < Items.Count && index < done; index++)
        {
            var row = Items[index];
            var size = row.Space.TotalSize;

            if (row.IsPermanent)
            {
                freed += size;
            }
            else
            {
                recycled += size;
            }

            ApplyTick(new(index, DeleteRowState.Done, null, 0, 0, 0, 0));
        }

        ApplyAggregate(freed, recycled, done, 0);

        if (done < Items.Count)
        {
            ApplyTick(new(done, DeleteRowState.Deleting, null, 0, 0, 0, 0));
            CurrentPath = Items[done].Path;
        }

        if (Items.Count > 0)
        {
            var started = Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * AutomationChunkSeconds);
            ApplyChunk(new(true, 1, 1, 0, Math.Min(Items.Count, FirstChunkSize) - 1, started));
        }
    }

    internal void ShowFinishedForAutomation()
    {
        ShowRunningForAutomation(Items.Count);
        ClearPulse();

        IsRunning = false;
        IsFinished = true;
        HasErrors = HasFailedItems;
        StatusText = BuildSummary();
        DiagnosticsText = null;
    }

    internal void ClearForAutomation()
    {
        IsRunning = false;
        IsFinished = false;
        DiagnosticsText = null;
        CancelRequested = false;
        ApplyAggregate(0, 0, 0, 0);
        ClearPulse();
    }
}
