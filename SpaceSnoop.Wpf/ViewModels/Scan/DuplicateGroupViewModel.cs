namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class DuplicateGroupViewModel
{
    public IReadOnlyList<DuplicateMemberViewModel> Members { get; }

    public string SizeText { get; }

    public string ReclaimText { get; }

    public string CountText { get; }

    public string DetailText { get; }

    public string OmittedText { get; }

    public bool HasOmitted => OmittedText.Length > 0;

    internal DuplicateGroup Group { get; }

    internal DuplicateGroupViewModel(DuplicateGroup group, string? root, Func<IReadOnlyList<SpaceBase>, bool, int> mark)
    {
        Group = group;
        Members = [.. group.Members.Select(x => new DuplicateMemberViewModel(x, root, mark))];
        SizeText = SizeFormatter.Format(group.Size);
        ReclaimText = SizeFormatter.Format(group.ReclaimableBytes);
        CountText = $"{group.Members.Count} {Strings.Format_Perf_File(group.Members.Count)}";
        DetailText = Strings.Format_Scan_Duplicates_Detail(CountText, SizeText);
        OmittedText = group.OmittedMembers > 0 ? Strings.Format_Scan_Duplicates_Omitted(group.OmittedMembers.ToString("N0")) : string.Empty;
    }
}
