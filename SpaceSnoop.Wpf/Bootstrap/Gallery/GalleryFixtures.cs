using KeepShell.Updates;
using System.IO;

namespace SpaceSnoop.Wpf.Bootstrap.Gallery;

public sealed record GalleryFixture(string Root, string Left, string Right);

public static class GalleryFixtures
{
    public const string FolderName = "spacesnoop-gallery";

    internal const string MediaFolder = "media";

    private static readonly DateTime Base = new(2025, 3, 14, 9, 30, 0, DateTimeKind.Local);

    private static readonly string[] LeftNotes =
    [
        "# Transfer notes",
        string.Empty,
        "The project folder is copied to an external drive daily.",
        "Exclusions: bin, obj, and temporary build files.",
        string.Empty,
        "## Check before running",
        "- free space on the destination",
        "- the task schedule",
        "- the previous run log",
    ];

    private static readonly string[] RightNotes =
    [
        "# Transfer notes",
        string.Empty,
        "The project folder is copied to an external drive daily.",
        "Exclusions: bin, obj, the package cache, and temporary build files.",
        string.Empty,
        "## Check before running",
        "- free space on the destination",
        "- the previous run log",
        "- the post-transfer verification report",
    ];

    public static GalleryFixture Create()
    {
        var root = Path.Combine(Path.GetTempPath(), FolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var left = Path.Combine(root, "project");
        var right = Path.Combine(root, "backup");

        WriteTree(left);
        WriteTree(right);

        File.Delete(Path.Combine(right, "docs", "plan.txt"));
        WriteText(Path.Combine(right, "docs", "notes.md"), RightNotes, Base.AddHours(-1));
        Write(Path.Combine(right, MediaFolder, "cover.png"), 512_000, Base.AddDays(-2));
        Write(Path.Combine(right, "docs", "README.md"), 12_000, Base.AddHours(-30));
        Write(Path.Combine(right, "archive", "last-year.zip"), 3_400_000, Base.AddDays(-40));

        Stamp(root);

        return new(root, left, right);
    }

    public static IReadOnlyList<SyncProfile> Profiles(GalleryFixture fixture)
    {
        return
        [
            new()
            {
                Id = "gallery-docs",
                Name = "Documents to drive D",
                Left = Path.Combine(fixture.Left, "docs"),
                Right = Path.Combine(fixture.Right, "docs"),
                Mode = SyncProfile.IndexOfMode(SyncMode.LeftToRight),
                Interval = ScheduleInterval.Daily,
                Time = "03:00",
            },
            new()
            {
                Id = "gallery-media",
                Name = "Media to external drive",
                Left = Path.Combine(fixture.Left, MediaFolder),
                Right = Path.Combine(fixture.Right, MediaFolder),
                Mode = SyncProfile.IndexOfMode(SyncMode.Bidirectional),
                Winner = SyncWinner.Newest,
                Interval = ScheduleInterval.OnLogon,
                Time = "22:15",
            },
            new()
            {
                Id = "gallery-project",
                Name = "Entire project",
                Left = fixture.Left,
                Right = fixture.Right,
                Mode = SyncProfile.IndexOfMode(SyncMode.LeftToRight),
                Exclusions = "bin,obj,*.tmp",
                Mirror = true,
                Interval = ScheduleInterval.Hourly,
                Time = "00:30",
                SkipInBatch = true,
            },
        ];
    }

    public static IReadOnlyList<ReleaseChangelogEntry> Changelog()
    {
        IReadOnlyList<ReleaseChangeGroup> groups =
        [
            new(
                "Scanning and the tree",
                [
                    new("Select several folders and files in the scan tree and mark them with Delete or Space.", []),
                    new("Stop JSON scan export with the cancel button or Escape.", []),
                ]),
            new(
                "Interface and updates",
                [
                    new("Open app sections from the feature cards on the About page, or check for updates from its header.", []),
                ]),
        ];

        return
        [
            new(
                $"v{AppInfo.Version}",
                $"v{AppInfo.Version}",
                "2026-11-09",
                groups.SelectMany(static group => group.Items).ToList(),
                $"{AppInfo.ReleasesUrl}/tag/v{AppInfo.Version}",
                groups),
        ];
    }

    private static void WriteTree(string root)
    {
        Write(Path.Combine(root, "docs", "README.md"), 11_800, Base.AddHours(-4));
        Write(Path.Combine(root, "docs", "specification.docx"), 348_000, Base.AddDays(-9));
        Write(Path.Combine(root, "docs", "plan.txt"), 2_400, Base.AddDays(-1));
        WriteText(Path.Combine(root, "docs", "notes.md"), LeftNotes, Base.AddHours(-6));

        Write(Path.Combine(root, MediaFolder, "log-review.mp4"), 6_200_000, Base.AddDays(-3));
        Write(Path.Combine(root, MediaFolder, "cover.png"), 806_000, Base.AddDays(-2));

        Write(Path.Combine(root, "build", "SpaceSnoop.exe"), 1_450_000, Base.AddHours(-2));
        Write(Path.Combine(root, "build", "SpaceSnoop.pdb"), 920_000, Base.AddHours(-2));

        for (var index = 0; index < 40; index++)
        {
            Write(Path.Combine(root, "cache", $"chunk-{index:00}.bin"), 4_096 + (index * 512), Base.AddMinutes(-index));
        }
    }

    private static void Stamp(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetCreationTime(file, Base);
            File.SetLastAccessTime(file, Base);
        }

        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Append(root))
        {
            Directory.SetCreationTime(directory, Base);
            Directory.SetLastWriteTime(directory, Base);
            Directory.SetLastAccessTime(directory, Base);
        }
    }

    private static void WriteText(string path, IReadOnlyList<string> lines, DateTime modified)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines);
        File.SetLastWriteTime(path, modified);
    }

    private static void Write(string path, int size, DateTime modified)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        File.SetLastWriteTime(path, modified);
    }
}
