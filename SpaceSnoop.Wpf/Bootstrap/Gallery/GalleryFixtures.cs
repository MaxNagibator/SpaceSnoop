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
        "# Заметки по переносу",
        string.Empty,
        "Каталог проекта переезжает на внешний диск раз в сутки.",
        "Исключения: bin, obj, временные файлы сборки.",
        string.Empty,
        "## Проверить перед запуском",
        "- свободное место на приёмнике",
        "- расписание задачи в планировщике",
        "- журнал прошлого прогона",
    ];

    private static readonly string[] RightNotes =
    [
        "# Заметки по переносу",
        string.Empty,
        "Каталог проекта переезжает на внешний диск раз в сутки.",
        "Исключения: bin, obj, кэш пакетов, временные файлы сборки.",
        string.Empty,
        "## Проверить перед запуском",
        "- свободное место на приёмнике",
        "- журнал прошлого прогона",
        "- отчёт сверки после переноса",
    ];

    public static GalleryFixture Create()
    {
        var root = Path.Combine(Path.GetTempPath(), FolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var left = Path.Combine(root, "проект");
        var right = Path.Combine(root, "бэкап");

        WriteTree(left);
        WriteTree(right);

        File.Delete(Path.Combine(right, "docs", "план.txt"));
        WriteText(Path.Combine(right, "docs", "заметки.md"), RightNotes, Base.AddHours(-1));
        Write(Path.Combine(right, MediaFolder, "обложка.png"), 512_000, Base.AddDays(-2));
        Write(Path.Combine(right, "docs", "README.md"), 12_000, Base.AddHours(-30));
        Write(Path.Combine(right, "архив", "прошлый-год.zip"), 3_400_000, Base.AddDays(-40));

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
                Name = "Документы на диск D",
                Left = Path.Combine(fixture.Left, "docs"),
                Right = Path.Combine(fixture.Right, "docs"),
                Mode = SyncProfile.IndexOfMode(SyncMode.LeftToRight),
                Interval = ScheduleInterval.Daily,
                Time = "03:00",
            },
            new()
            {
                Id = "gallery-media",
                Name = "Медиа на внешний диск",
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
                Name = "Проект целиком",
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
                "Сканирование и дерево",
                [
                    new("В дереве сканирования можно выделять сразу несколько папок и файлов и помечать их клавишами Delete и Пробел.", []),
                    new("Выгрузку результата сканирования в JSON можно остановить по кнопке или клавише Escape.", []),
                ]),
            new(
                "Интерфейс и обновления",
                [
                    new("На странице «О программе» карточки возможностей переходят в разделы приложения, а проверка обновлений доступна прямо в шапке.", []),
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
        Write(Path.Combine(root, "docs", "спецификация.docx"), 348_000, Base.AddDays(-9));
        Write(Path.Combine(root, "docs", "план.txt"), 2_400, Base.AddDays(-1));
        WriteText(Path.Combine(root, "docs", "заметки.md"), LeftNotes, Base.AddHours(-6));

        Write(Path.Combine(root, MediaFolder, "разбор-логов.mp4"), 6_200_000, Base.AddDays(-3));
        Write(Path.Combine(root, MediaFolder, "обложка.png"), 806_000, Base.AddDays(-2));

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
