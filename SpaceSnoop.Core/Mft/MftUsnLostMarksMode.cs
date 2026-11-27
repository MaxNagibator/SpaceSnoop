using SpaceSnoop.Core.Domain;

namespace SpaceSnoop.Core.Mft;

public enum MftUsnLostMarksMode
{
    None = 0,
    Consume = 1,
    Peek = 2,
}

public readonly struct MftUsnLostMarksReceipt
{
    private readonly WeakReference<MftUsnVolumeIndex>? _index;
    private readonly int _dirIndex;
    private readonly long _slotGeneration;
    private readonly long _watermark;

    public bool HasTarget => _index is not null;

    internal MftUsnLostMarksReceipt(MftUsnVolumeIndex index, int dirIndex, long slotGeneration, long watermark)
    {
        _index = new(index);
        _dirIndex = dirIndex;
        _slotGeneration = slotGeneration;
        _watermark = watermark;
    }

    internal int Acknowledge()
    {
        return _index is not null && _index.TryGetTarget(out var index)
            ? index.AcknowledgeLostMarksForRoot(_dirIndex, _slotGeneration, _watermark)
            : 0;
    }

    internal bool MatchesDirectory(DirectorySpace directory)
    {
        return _index is not null
            && directory.DirIndex == _dirIndex
            && _index.TryGetTarget(out var index)
            && ReferenceEquals(directory.Store, index.Store);
    }
}
