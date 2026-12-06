namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class ScanSortOption : ObservableObject
{
    private readonly Func<string> _nameProvider;

    public ScanSortOption(string name, ScanSortField field)
    {
        _nameProvider = () => name;
        Field = field;
    }

    public ScanSortOption(Func<string> nameProvider, ScanSortField field)
    {
        _nameProvider = nameProvider;
        Field = field;
    }

    public string Name => _nameProvider();

    public ScanSortField Field { get; }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(Name));
    }

    public override string ToString()
    {
        return Name;
    }
}
