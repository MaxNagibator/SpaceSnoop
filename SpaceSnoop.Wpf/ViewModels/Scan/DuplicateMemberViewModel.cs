using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class DuplicateMemberViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<SpaceBase>, bool, int> _mark;

    [ObservableProperty]
    private bool _isMarked;

    public FileSpace Space { get; }

    public string Path { get; }

    public string Name { get; }

    public string Directory { get; }

    public DuplicateMemberKind Kind { get; }

    public bool ReclaimsSpace => Kind == DuplicateMemberKind.Copy;

    public string KindText => Kind switch
    {
        DuplicateMemberKind.HardLink => LocalizationSource.Instance.Get("Scan.Duplicates.KindHardLink"),
        DuplicateMemberKind.SymbolicLink => LocalizationSource.Instance.Get("Scan.Duplicates.KindSymLink"),
        _ => LocalizationSource.Instance.Get("Scan.Duplicates.KindCopy"),
    };

    public string StateText => ReclaimsSpace ? string.Empty : LocalizationSource.Instance.Get("Scan.Duplicates.LinkState");

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(StateText));
    }

    public PackIconLucideKind KindIconKind => Kind switch
    {
        DuplicateMemberKind.HardLink => PackIconLucideKind.Link,
        DuplicateMemberKind.SymbolicLink => PackIconLucideKind.Link2,
        _ => PackIconLucideKind.Copy,
    };

    internal DuplicateMemberViewModel(DuplicateMember member, string? root, Func<IReadOnlyList<SpaceBase>, bool, int> mark)
    {
        _mark = mark;
        Space = member.Space;
        Path = member.Path;
        Kind = member.Kind;
        Name = DuplicateText.Name(member.Path);
        Directory = DuplicateText.Directory(member.Path, root);
        IsMarked = member.Space.IsDeleted;
    }

    [RelayCommand]
    private void ToggleMark()
    {
        var target = !IsMarked;

        if (_mark([Space], target) > 0)
        {
            IsMarked = target;
        }
    }
}
