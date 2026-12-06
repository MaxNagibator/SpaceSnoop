using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public static class CleanupConfirm
{
    public static ConfirmDialogViewModel Build(
        IReadOnlyList<CleanupTargetViewModel> rows,
        long bytes,
        int files,
        string? requestedBy)
    {
        List<ConfirmLine> lines = [];

        if (requestedBy is not null)
        {
            lines.Add(new ConfirmTextLine(requestedBy, ConfirmTextTone.Strong));
            lines.Add(new ConfirmGapLine());
        }

        lines.Add(new ConfirmTextLine(LocalizationSource.Instance.Format("Cleanup.Confirm.BinsCount", rows.Count.ToString("N0"))));
        lines.Add(new ConfirmMetricLine(LocalizationSource.Instance.Get("Cleanup.Confirm.FilesMetric"), $"{files:N0}", SizeFormatter.Format(bytes)));

        lines.AddRange(
            rows.Select(static row =>
                new ConfirmMetricLine(row.Name, row.FilesText, row.SizeText, ConfirmMetricTone.Sub)));

        return new(
            LocalizationSource.Instance.Get("Cleanup.Confirm.Title"),
            PackIconLucideKind.Trash2,
            lines,
            [
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Clean"), ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Cleanup.Confirm.Warning"),
        };
    }
}
