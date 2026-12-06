namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class DuplicateGroupViewModel : ObservableObject
{
    public IReadOnlyList<DuplicateMemberViewModel> Members { get; }

    public string SizeText => SizeFormatter.Format(Group.Size);

    public string ReclaimText => SizeFormatter.Format(Group.ReclaimableBytes);

    public string CountText => LocalizationSource.Instance.PluralFormat(Group.Members.Count, "Scan.Duplicates.FilePlural");

    public string DetailText => LocalizationSource.Instance.Format("Scan.Duplicates.Detail", CountText, SizeText);

    public string OmittedText => Group.OmittedMembers > 0
        ? LocalizationSource.Instance.Format("Scan.Duplicates.Omitted", Group.OmittedMembers.ToString("N0"))
        : string.Empty;

    public bool HasOmitted => OmittedText.Length > 0;

    internal DuplicateGroup Group { get; }

    internal DuplicateGroupViewModel(DuplicateGroup group, string? root, Func<IReadOnlyList<SpaceBase>, bool, int> mark)
    {
        Group = group;
        Members = [.. group.Members.Select(x => new DuplicateMemberViewModel(x, root, mark))];
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(ReclaimText));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(OmittedText));

        foreach (var member in Members)
        {
            member.RefreshLanguage();
        }
    }
}
