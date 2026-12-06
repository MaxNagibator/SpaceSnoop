using ModelContextProtocol;
using System.IO;
using System.Windows.Threading;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed class McpCaptureTools(McpNavigator navigator, ILogger logger)
{
    public string CaptureView(string? section, string? element, double scale)
    {
        section = section?.Trim();
        element = element?.Trim();
        scale = Math.Clamp(scale, ViewCapture.ScaleMin, ViewCapture.ScaleMax);

        logger.McpToolInvoked(
            "capture_view",
            LogLocalization.Format(
                "Log.Mcp.CaptureDetails",
                section is { Length: > 0 } ? section : LogLocalization.Get("Log.Mcp.Current"),
                element is { Length: > 0 } ? element : LogLocalization.Get("Log.Mcp.FullWindow"),
                scale));

        var deferred = false;

        if (section is { Length: > 0 })
        {
            if (!SectionKey.IsNavigable(section))
            {
                throw new McpException(LocalizationSource.Instance.Format("Mcp.Capture.UnknownSection", section, string.Join(", ", SectionKey.Navigable)));
            }

            deferred = McpDispatch.Run(() => navigator.DeferOrNavigate(section));
        }

        McpDispatch.Run(static () => true, DispatcherPriority.ContextIdle);

        return McpDispatch.Run(() => CaptureCore(element, scale, deferred));
    }

    private string CaptureCore(string? element, double scale, bool deferred)
    {
        if (Application.Current?.MainWindow is not { } window)
        {
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Capture.NoWindow"));
        }

        window.UpdateLayout();

        var named = element is { Length: > 0 };

        var target = named
            ? ViewCapture.Find(window, element!) ?? throw new McpException(
                LocalizationSource.Instance.Format(
                    "Mcp.Capture.ElementNotFound",
                    element!,
                    string.Join(", ", ViewCapture.Names(window, AppDefaults.ViewCaptureNamesHint))))
            : window;

        var page = navigator.CurrentSectionKey ?? "-";
        var label = named ? $"{page}-{element}" : page;
        var path = Path.Combine(AppStorage.ShotsDirectory, ViewCapture.FileName(label, DateTimeOffset.Now));

        ViewCapture.DropObsolete(AppStorage.ShotsDirectory, AppDefaults.ViewCaptureLimit - 1, logger.ViewCaptureFailed);

        int width;
        int height;

        try
        {
            (width, height) = ViewCapture.Save(target, path, scale);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.ViewCaptureFailed(exception, path);
            throw new McpException(LocalizationSource.Instance.Format("Mcp.Capture.WriteFailed", path, exception.Message));
        }

        if (width == 0 || height == 0)
        {
            throw new McpException(
                named
                    ? LocalizationSource.Instance.Format("Mcp.Capture.ElementNotRendered", element!)
                    : LocalizationSource.Instance.Get("Mcp.Capture.WindowNotRendered"));
        }

        logger.ViewCaptured(path, width, height);

        return McpFormat.Serialize(
            new McpCapture(
                path,
                page,
                named ? element : null,
                ThemeManager.Current?.Key ?? "-",
                width,
                height,
                McpFormat.DescribeDeferredNavigation(deferred)));
    }
}
