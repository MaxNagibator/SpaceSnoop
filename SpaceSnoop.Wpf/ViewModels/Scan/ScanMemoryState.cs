namespace SpaceSnoop.Wpf.ViewModels.Scan;

internal enum ScanMemoryAction
{
    None = 0,
    Compact = 1,
    ReclaimMft = 2,
}

internal enum ScanMemoryReturnOutcome
{
    None = 0,
    Skipped = 1,
    Cancelled = 2,
    Completed = 3,
}

internal sealed class DeferredMemoryReturn
{
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _disposed;

    public DeferredMemoryReturn()
    {
        Token = _cts.Token;
    }

    public CancellationToken Token { get; }

    public void Cancel()
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _cts.Cancel();
            }
        }
    }

    public void Release()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _cts.Dispose();
        }
    }
}
