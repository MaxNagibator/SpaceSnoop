using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

internal static class SettingsSections
{
    public static SettingsSectionList Create()
    {
        return new(
            new SettingsSection(
                "appearance",
                LocalizationSource.Instance.Get("Settings.Section.Appearance"),
                PackIconLucideKind.Palette,
                "тема оформления темы светлая тёмная как в системе windows каталог zip пакет встроенная внешняя установить диск обновления автообновление автоскачивание перезапуск язык интерфейса масштаб шрифта размер текста показывать заголовок страницы показывать всплывающие уведомления тосты показывать производительность в строке состояния отклик память диагностика appearance color theme light dark system default catalog pack install show page header toast notifications status bar performance hud in font scale size interface language english russian",
                [],
                static () => string.Join(' ', ThemeManager.Themes.Select(static theme => $"{theme.Key} {theme.DisplayName}"))),
            new SettingsSection(
                "startup",
                LocalizationSource.Instance.Get("Settings.Section.Startup"),
                PackIconLucideKind.Power,
                "стартовая страница свёрнутое боковое меню навигация рейл свернуть права администратора при запуске предупреждение startup page collapse collapsed sidebar menu navigation rail administrator privileges on launch rights at startup warning"),
            new SettingsSection(
                "scan",
                LocalizationSource.Instance.Get("Settings.Section.Scan"),
                PackIconLucideKind.HardDrive,
                "многопоточный обход число параллельных потоков потоки параллелизм учитывать учёт тип типа носителя ssd hdd читать чтение таблицу таблицы ntfs вместо обхода каталогов mft жёсткие ссылки движок администратор подкаталог только при сканировании диска целиком диск целиком физический физического напрямую освобождать освобождение прежний прежнего результат результата перед повторным сканом освободить предупреждать предупреждение перед повторным сканом повторный скан спрашивать возвращать возврат память памяти системе после скана вернуть замирание интенсивность тепловой подсветки тепловая подсветка выделять файлы в проводнике не запускать открытие файлов scan multithreaded traversal parallel thread count adapt to drive storage media type awareness read ntfs table instead of walking folders hard links whole drive only when scanning a direct physical disk free release previous result confirm before rescanning return memory to os after heat map highlight intensity reveal select files in explorer launching directly threads",
                [
                    new("parallel", LocalizationSource.Instance.Get("Settings.Section.Scan.Parallel")),
                    new("mft", LocalizationSource.Instance.Get("Settings.Section.Scan.Mft")),
                    new("memory", LocalizationSource.Instance.Get("Settings.Section.Scan.Memory")),
                    new("view", LocalizationSource.Instance.Get("Settings.Section.Scan.View")),
                ]),
            new SettingsSection(
                "sync",
                LocalizationSource.Instance.Get("Settings.Section.Sync"),
                PackIconLucideKind.FolderSync,
                "автодополнение путей затираемый файл в корзину корзина перезапись git-папки .git git репозиторий исключения по умолчанию glob паттерны группировать группируемые каталоги плоский вид группировка служебных каталогов sync path autocomplete send overwritten files to recycle bin git folders default exclusions service grouped flat view",
                [
                    new("paths", LocalizationSource.Instance.Get("Settings.Section.Sync.Paths")),
                    new("recycle", LocalizationSource.Instance.Get("Settings.Section.Sync.Recycle")),
                    new("exclusions", LocalizationSource.Instance.Get("Settings.Section.Sync.Exclusions")),
                ]),
            new SettingsSection(
                "delete",
                LocalizationSource.Instance.Get("Settings.Section.Delete"),
                PackIconLucideKind.Trash2,
                "спрашивать подтверждение перед удалением куда удалять помеченные элементы корзина безвозвратно delete ask confirmation before deleting where marked items go deletion destination recycle bin permanently"),
            new SettingsSection(
                "archive",
                LocalizationSource.Instance.Get("Settings.Section.Archive"),
                PackIconLucideKind.FileArchive,
                "уровень сжатия .zip zip сжатие упаковать после упаковки убирать оригинал в корзину archive zip compression level move recycle original to bin after packing"),
            new SettingsSection(
                "update",
                LocalizationSource.Instance.Get("Settings.Section.Update"),
                PackIconLucideKind.Download,
                "репозиторий обновлений проверять обновления автоматически автоматическая проверка проверки интервал ч часов загружать загрузка и устанавливать при выходе обновление обновлять сборку сборки без встроенного .net net github релизы сбросить пропуск update repository check for updates automatically interval h hours download auto and install on exit non-portable build without bundled .net framework dependent github releases"),
            new SettingsSection(
                "storage",
                LocalizationSource.Instance.Get("Settings.Section.Storage"),
                PackIconLucideKind.Folder,
                "расположение данных хранить файлы приложения в папке appdata файл настроек portable settings.toml путь логи журналы files storage data location store application in appdata settings file path logs"),
            new SettingsSection(
                "mcp",
                LocalizationSource.Instance.Get("Settings.Section.Mcp"),
                PackIconLucideKind.Plug,
                "включить сервер разрешить изменяющие операции порт токен доступа подключение mcp json cli адрес агент enable server allow mutating actions operations agent access port access token connection endpoint url"),
            new SettingsSection(
                "agent",
                LocalizationSource.Instance.Get("Settings.Section.Agent"),
                PackIconLucideKind.MessageCircle,
                "показывать страницу страница чата видимость истории согласие на отправку данных в claude code codex opencode antigravity agy дано записывать запись транскрипт транскрипта хода выбранный cli модель свой слаг модели глубина рассуждений путь к claude.exe codex.exe opencode.exe agy.exe шнырь show agent chat page history visibility data sharing consent save record turn transcript selected cli custom model slug reasoning effort path"));
    }
}
