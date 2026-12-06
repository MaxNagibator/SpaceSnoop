using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public sealed partial class NuGetCacheViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public NuGetCacheKind Kind { get; }
    public bool Exists { get; } = true;
    public string Path { get; }
    public long Bytes { get; }
    public int Files { get; }
    public bool CanSelect { get; }
    public string ErrorText { get; }
    public bool HasError => ErrorText.Length > 0;
    public bool IsRecommended => Kind is NuGetCacheKind.HttpCache or NuGetCacheKind.PluginsCache;

    public PackIconLucideKind IconKind => Kind switch
    {
        NuGetCacheKind.HttpCache => PackIconLucideKind.Download,
        NuGetCacheKind.Temp => PackIconLucideKind.Clock,
        NuGetCacheKind.PluginsCache => PackIconLucideKind.Plug,
        _ => PackIconLucideKind.Package,
    };

    public string Summary => !Exists
        ? Strings.Cleanup_Dev_NuGetNotCreated
        : Kind switch
        {
            NuGetCacheKind.HttpCache => Strings.Cleanup_Dev_NuGetHttpShort,
            NuGetCacheKind.Temp => Strings.Cleanup_Dev_NuGetTempShort,
            NuGetCacheKind.PluginsCache => Strings.Cleanup_Dev_NuGetPluginsShort,
            NuGetCacheKind.GlobalPackages => Strings.Cleanup_Dev_NuGetGlobalShort,
            _ => string.Empty,
        };

    public string SizeText => SizeFormatter.Format(Bytes);
    public string FilesText => Strings.Format_Cleanup_Dev_FilesLine(Files.ToString("N0"));

    public string Name => Kind switch
    {
        NuGetCacheKind.HttpCache => "NuGet HTTP Cache",
        NuGetCacheKind.Temp => "NuGet Temp",
        NuGetCacheKind.PluginsCache => "NuGet Plugins Cache",
        NuGetCacheKind.GlobalPackages => "NuGet Global Packages",
        _ => string.Empty,
    };

    public string Description => Kind switch
    {
        NuGetCacheKind.HttpCache => Strings.Cleanup_Dev_NuGetHttpDesc,
        NuGetCacheKind.Temp => Strings.Cleanup_Dev_NuGetTempDesc,
        NuGetCacheKind.PluginsCache => Strings.Cleanup_Dev_NuGetPluginsDesc,
        NuGetCacheKind.GlobalPackages => Strings.Cleanup_Dev_NuGetGlobalDesc,
        _ => string.Empty,
    };

    public NuGetCacheViewModel(NuGetCacheScan scan)
        : this(scan.Kind, scan.Path, scan.Bytes, scan.Files, scan.CanClean, string.Join(Environment.NewLine, scan.Errors.Concat(scan.Warnings)))
    {
        Exists = scan.Exists;
    }

    internal NuGetCacheViewModel(NuGetCacheKind kind, string path, long bytes, int files, bool canSelect, string errorText)
    {
        Kind = kind;
        Path = path;
        Bytes = bytes;
        Files = files;
        CanSelect = canSelect;
        ErrorText = errorText;
        IsSelected = CanSelect && IsRecommended;
    }
}
