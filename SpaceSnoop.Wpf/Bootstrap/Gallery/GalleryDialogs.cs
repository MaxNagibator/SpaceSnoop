using Microsoft.Extensions.DependencyInjection;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.Bootstrap.Gallery;

public static class GalleryDialogs
{
    public const string Confirm = "confirm";
    public const string Diff = "diff";
    public const string Delete = "delete";
    public const string Archive = "archive";
    public const string Git = "git";
    public const string Batch = "batch";

    private const int GitFolderSample = 3;
    private const string TextSample = "notes.md";

    public static IReadOnlyList<string> All { get; } = [Confirm, Diff, Delete, Archive, Git, Batch];

    public static string Section(string key)
    {
        return key switch
        {
            Delete or Archive => SectionKey.Scan,
            Batch => SectionKey.Schedule,
            _ => SectionKey.Sync,
        };
    }

    public static void Open(string key, IServiceProvider services, GalleryFixture fixture, ModalHostViewModel modals)
    {
        switch (key)
        {
            case Confirm:
                Run(services.GetRequiredService<SyncViewModel>().Operations.SyncCommand, "Sync is unavailable because the comparison produced no plan.");
                break;

            case Diff:
                OpenDiff(services);
                break;

            case Delete:
                OpenDelete(services);
                break;

            case Archive:
                OpenArchive(services);
                break;

            case Git:
                _ = modals.ShowAsync(new GitFolderPromptViewModel(GitFolderSample));
                break;

            case Batch:
                _ = modals.ShowAsync(CreateBatch(services, fixture));
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown gallery dialog.");
        }
    }

    public static void Cleanup(string key, IServiceProvider services)
    {
        if (key is not Delete)
        {
            return;
        }

        var root = services.GetRequiredService<ScanViewModel>().Roots.FirstOrDefault();
        root?.UnmarkContentsCommand.Execute(null);
    }

    private static void OpenDiff(IServiceProvider services)
    {
        var sync = services.GetRequiredService<SyncViewModel>();
        var tree = sync.Rows.FlatView;
        SyncNodeViewModel? row;

        sync.Rows.FlatView = true;

        try
        {
            var modified = sync.Rows.Rows.Where(static row => row.IsFile && row.Status == ComparisonStatus.Modified).ToList();
            row = modified.Find(static row => row.Name.EndsWith(TextSample, StringComparison.OrdinalIgnoreCase)) ?? modified.FirstOrDefault();
        }
        finally
        {
            sync.Rows.FlatView = tree;
        }

        if (row is null)
        {
            throw new InvalidOperationException("The fixture comparison contains no modified file to show in the diff.");
        }

        Run(row.CompareContentCommand, "Content comparison is unavailable for the selected row.");
    }

    private static void OpenDelete(IServiceProvider services)
    {
        var scan = services.GetRequiredService<ScanViewModel>();
        var root = Root(scan);

        root.MarkContentsDeletedCommand.Execute(null);
        Run(scan.Marks.DeleteMarkedCommand, "Delete marked is unavailable because no items were marked.");
    }

    private static void OpenArchive(IServiceProvider services)
    {
        var root = Root(services.GetRequiredService<ScanViewModel>());

        var dir = root.Children.FirstOrDefault(static child => child.IsDirectory)
            ?? throw new InvalidOperationException("The fixture tree contains no subfolder to archive.");

        Run(dir.ArchiveToZipCommand, "Archiving is unavailable for the selected node.");
    }

    private static ScanNodeViewModel Root(ScanViewModel scan)
    {
        var root = scan.Roots.FirstOrDefault()
            ?? throw new InvalidOperationException("The scan tree is empty because the fixture was not scanned.");

        root.EnsureLoaded();

        return root;
    }

    private static BatchCreateProfilesDialogViewModel CreateBatch(IServiceProvider services, GalleryFixture fixture)
    {
        return new(
            services.GetRequiredService<ISettingsStore>(),
            services.GetRequiredService<IFilePicker>(),
            services.GetRequiredService<IUiDispatcher>(),
            services.GetRequiredService<ILogger<BatchCreateProfilesDialogViewModel>>())
        {
            SourceParent = fixture.Left,
            DestParent = fixture.Right,
        };
    }

    private static void Run(ICommand command, string unavailable)
    {
        if (!command.CanExecute(null))
        {
            throw new InvalidOperationException(unavailable);
        }

        command.Execute(null);
    }
}
