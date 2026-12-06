using MahApps.Metro.IconPacks;
using System.Collections.ObjectModel;

namespace SpaceSnoop.Wpf.ViewModels.Docker;

public sealed partial class DockerGroupViewModel : ObservableObject
{
    private const int PreviewCount = 3;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleLabel))]
    [NotifyPropertyChangedFor(nameof(ToggleIconKind))]
    private bool _isExpanded;

    private readonly DockerObjectKind _kind;

    public string Title => _kind switch
    {
        DockerObjectKind.Image => LocalizationSource.Instance.Get("Docker.GroupImages"),
        DockerObjectKind.Container => LocalizationSource.Instance.Get("Docker.GroupContainers"),
        DockerObjectKind.Volume => LocalizationSource.Instance.Get("Docker.GroupVolumes"),
        _ => LocalizationSource.Instance.Get("Docker.GroupObjects"),
    };

    public string? SizeExplanation => _kind == DockerObjectKind.Image
        ? LocalizationSource.Instance.Get("Docker.ImagesNote")
        : null;

    public PackIconLucideKind IconKind { get; }

    public int Count => Preview.Count + Rest.Count;

    public long TotalBytes { get; private set; }

    public string TotalSize { get; private set; }

    public ObservableCollection<DockerObjectViewModel> Preview { get; }

    public ObservableCollection<DockerObjectViewModel> Rest { get; }

    public bool HasRest => Rest.Count > 0;

    public string ToggleLabel => IsExpanded
        ? LocalizationSource.Instance.Get("Docker.GroupToggleCollapse")
        : LocalizationSource.Instance.Format("Docker.GroupToggleExpand", Rest.Count);

    public PackIconLucideKind ToggleIconKind => IsExpanded ? PackIconLucideKind.ChevronUp : PackIconLucideKind.ChevronDown;

    public DockerGroupViewModel(DockerObjectKind kind, IReadOnlyList<DockerObject> items)
    {
        _kind = kind;

        IconKind = DockerObjectViewModel.IconFor(kind);

        TotalBytes = items.Sum(i => i.SizeBytes);
        TotalSize = SizeFormatter.Format(TotalBytes);

        var ordered = items
            .OrderByDescending(i => i.SizeBytes)
            .Select(i => new DockerObjectViewModel(i))
            .ToList();

        Preview = new(ordered.Take(PreviewCount));
        Rest = new(ordered.Skip(PreviewCount));
    }

    internal void RefreshLanguage()
    {
        TotalSize = SizeFormatter.Format(TotalBytes);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(SizeExplanation));
        OnPropertyChanged(nameof(TotalSize));
        OnPropertyChanged(nameof(ToggleLabel));

        foreach (var item in Preview)
        {
            item.RefreshLanguage();
        }

        foreach (var item in Rest)
        {
            item.RefreshLanguage();
        }
    }

    public bool Remove(DockerObjectViewModel row)
    {
        if (!Preview.Remove(row) && !Rest.Remove(row))
        {
            return false;
        }

        if (Preview.Count < PreviewCount && Rest.Count > 0)
        {
            Preview.Add(Rest[0]);
            Rest.RemoveAt(0);
        }

        TotalBytes -= row.Model.SizeBytes;
        TotalSize = SizeFormatter.Format(TotalBytes);

        OnPropertyChanged(nameof(TotalSize));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(HasRest));
        OnPropertyChanged(nameof(ToggleLabel));

        return true;
    }

    [RelayCommand]
    private void Toggle()
    {
        IsExpanded = !IsExpanded;
    }
}
