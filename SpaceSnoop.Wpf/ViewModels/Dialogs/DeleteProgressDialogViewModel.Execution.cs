using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

public sealed partial class DeleteProgressDialogViewModel
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        var progress = new DeleteProgressState(Items.Count);
        _progress = progress;
        var deletedItems = new List<SpaceBase>(Items.Count);
        DeletedItems = deletedItems;

        try
        {
            await Task.Run(() => RunDeletion(deletedItems, progress, token), token);
        }
        finally
        {
            await _progressPoller.StopAsync();
            _progress = null;
            ClearPulse();
        }
    }

    protected override void OnStarting()
    {
        ExcludeCommand.NotifyCanExecuteChanged();
        SelectPreviousCommand.NotifyCanExecuteChanged();
        SelectNextCommand.NotifyCanExecuteChanged();
        _diagnostics = new(_allPermanent, Items.Count, _totalBytes, _monitor, _operations, _preferences);
        _diagnostics.Start();
        _progressPoller.Start();
        _logger.DeletionStarted(_runId, Items.Count, SizeFormatter.Format(_totalBytes), _permanentCount > 0);
    }

    protected override void OnFinished()
    {
        _progressPoller.Stop();

        _diagnostics.Finish(_processed, _freedBytes + _recycledBytes, !Cancelled && Failure is null);
        DiagnosticsText = null;

        if (Failure is { } failure)
        {
            _logger.DeletionFailed(failure, _runId, _processed, Items.Count);
        }

        _logger.DeletionFinished(_runId, Cancelled, _deleted, _failed, SizeFormatter.Format(_freedBytes));
    }

    protected override string BuildSummary()
    {
        if (Failure is { } failure)
        {
            return LocalizationSource.Instance.Format("Dialog.Cleanup.Error", failure.Message);
        }

        var head = LocalizationSource.Instance.Get(Cancelled ? "Dialog.Delete.ResultCancelled" : "Dialog.Delete.ResultDone");
        if (!Cancelled && _failed > 0)
        {
            head = LocalizationSource.Instance.Get("Dialog.Delete.ResultWithErrors");
        }

        var errors = _failed > 0 ? LocalizationSource.Instance.Format("Dialog.Delete.ResultErrorsSuffix", _failed) : string.Empty;
        var partial = Items.Any(static row => row.IsPermanent && row.IsDirectory && row.State == DeleteRowState.Failed)
            ? LocalizationSource.Instance.Get("Dialog.Delete.ResultPartialSuffix")
            : string.Empty;

        if (IsMixed)
        {
            var recycledDone = Items.Count(static row => !row.IsPermanent && row.State == DeleteRowState.Done);
            var permanentDone = Items.Count(static row => row.IsPermanent && row.State == DeleteRowState.Done);
            return LocalizationSource.Instance.Format(
                "Dialog.Delete.SummaryMixed",
                head,
                recycledDone,
                _recycleCount,
                permanentDone,
                _permanentCount,
                SizeFormatter.Format(_freedBytes),
                errors,
                partial);
        }

        if (_allPermanent)
        {
            return LocalizationSource.Instance.Format(
                "Dialog.Delete.SummaryPerm",
                head,
                _deleted,
                Items.Count,
                SizeFormatter.Format(_freedBytes),
                errors,
                partial);
        }

        return LocalizationSource.Instance.Format(
            "Dialog.Delete.SummaryBin",
            head,
            _deleted,
            Items.Count,
            SizeFormatter.Format(_recycledBytes),
            errors,
            partial);
    }

    private static string DescribeRange(in DeleteChunkInfo chunk)
    {
        return chunk.FirstIndex == chunk.LastIndex
            ? $"{chunk.FirstIndex + 1}"
            : $"{chunk.FirstIndex + 1}–{chunk.LastIndex + 1}";
    }

    private List<DeleteBatchSegment> BuildSegments(
        in DeleteBatchCallbacks recycleCallbacks,
        in DeleteBatchCallbacks permanentCallbacks)
    {
        var segments = new List<DeleteBatchSegment>();
        var index = 0;

        while (index < Items.Count)
        {
            var start = index;
            var permanent = Items[index].IsPermanent;
            index++;

            while (index < Items.Count && Items[index].IsPermanent == permanent)
            {
                index++;
            }

            segments.Add(new(
                start,
                index - start,
                permanent ? 1 : AppDefaults.DeleteRecycleChunkSize,
                permanent ? permanentCallbacks : recycleCallbacks));
        }

        return segments;
    }

    private void RunDeletion(List<SpaceBase> deletedItems, DeleteProgressState progress, CancellationToken token)
    {
        var logPath = Path.Combine(AppStorage.DataDirectory, AppInfo.DeletionLogFileName);
        long freed = 0;
        long recycled = 0;
        var completed = 0;
        var failed = 0;
        var journalBroken = false;
        var isMixed = IsMixed;
        var paths = new string[Items.Count];

        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = Items[i].Path;
        }

        var recycleCallbacks = _diagnostics.BuildCallbacks(false);
        var permanentCallbacks = _diagnostics.BuildCallbacks(true);
        var segments = BuildSegments(recycleCallbacks, permanentCallbacks);
        var writer = new StreamWriter(logPath, true);

        try
        {
            var modeLabel = isMixed
                ? LocalizationSource.Instance.Format("Dialog.Delete.JournalMixed", _recycleCount, _permanentCount)
                : LocalizationSource.Instance.Get(_allPermanent ? "Dialog.Delete.JournalPerm" : "Dialog.Delete.JournalBin");
            Journal(LocalizationSource.Instance.Format("Dialog.Delete.JournalHeader", $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}", Items.Count, modeLabel));

            DeleteBatch.RunSegments(
                paths,
                segments,
                new(OnStarting, OnResult, OnChunkStarting, OnChunkFinished),
                token);
        }
        finally
        {
            try
            {
                writer.Dispose();
            }
            catch (Exception exception)
            {
                ReportJournalFailure(exception);
            }
        }

        void Journal(string line)
        {
            if (journalBroken)
            {
                return;
            }

            try
            {
                writer.WriteLine(line);
            }
            catch (Exception exception)
            {
                ReportJournalFailure(exception);
            }
        }

        void ReportJournalFailure(Exception exception)
        {
            if (journalBroken)
            {
                return;
            }

            journalBroken = true;

            try
            {
                _logger.DeletionLogWriteFailed(exception, logPath);
            }
            catch (Exception)
            {
            }
        }

        void OnStarting(int index)
        {
            progress.Report(new(index, DeleteRowState.Deleting, null, freed, recycled, completed, failed));
        }

        void OnChunkStarting(DeleteChunkInfo chunk)
        {
            progress.ReportChunkStarted(chunk);
            _logger.DeleteChunkStarted(_runId, chunk.Ordinal, chunk.Total, DescribeRange(chunk));
        }

        void OnChunkFinished(DeleteChunkOutcome outcome)
        {
            progress.ReportChunkFinished();

            var chunk = outcome.Chunk;
            var range = DescribeRange(chunk);

            _logger.DeleteChunkFinished(_runId, chunk.Ordinal, chunk.Total, range, outcome.ElapsedMs, outcome.RetriedOneByOne);

            if (outcome.ElapsedMs >= AppDefaults.DeleteChunkWarnMs)
            {
                _logger.DeleteChunkSlow(_runId, chunk.Ordinal, chunk.Total, range, outcome.ElapsedMs, AppDefaults.DeleteChunkWarnMs);
            }
        }

        void OnResult(DeleteItemResult result)
        {
            var path = paths[result.Index];

            switch (result.Status)
            {
                case DeleteItemStatus.Removed:
                    var row = Items[result.Index];
                    Journal(isMixed ? $"{LocalizationSource.Instance.Get(row.IsPermanent ? "Dialog.Delete.JournalRowPerm" : "Dialog.Delete.JournalRowBin")} {path}" : path);
                    completed++;
                    var size = row.Space.TotalSize;

                    if (row.IsPermanent)
                    {
                        freed += size;
                    }
                    else
                    {
                        recycled += size;
                    }

                    deletedItems.Add(row.Space);
                    progress.Report(new(result.Index, DeleteRowState.Done, null, freed, recycled, completed, failed));
                    break;

                case DeleteItemStatus.Missing:
                    Journal(LocalizationSource.Instance.Format("Dialog.Delete.JournalSkipped", path));
                    _logger.DeleteItemMissing(path);
                    failed++;
                    progress.Report(new(result.Index, DeleteRowState.Failed, LocalizationSource.Instance.Get("Dialog.Delete.PathNotFound"), freed, recycled, completed, failed));
                    break;

                case DeleteItemStatus.Failed when result.Failure is { } failure:
                    Journal(LocalizationSource.Instance.Format("Dialog.Delete.JournalError", path, failure.Message));
                    _logger.DeleteItemFailed(failure, path);
                    failed++;
                    progress.Report(new(result.Index, DeleteRowState.Failed, failure.Message, freed, recycled, completed, failed));
                    break;

                default:
                    progress.Report(new(result.Index, DeleteRowState.Pending, null, freed, recycled, completed, failed));
                    break;
            }
        }
    }
}
