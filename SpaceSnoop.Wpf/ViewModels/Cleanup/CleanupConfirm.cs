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

        lines.Add(new ConfirmTextLine(Strings.Format_Cleanup_Confirm_BinsCount(rows.Count.ToString("N0"))));
        lines.Add(new ConfirmMetricLine(Strings.Cleanup_Confirm_FilesMetric, $"{files:N0}", SizeFormatter.Format(bytes)));

        lines.AddRange(
            rows.Select(static row =>
                new ConfirmMetricLine(row.Name, row.FilesText, row.SizeText, ConfirmMetricTone.Sub)));

        return new(
            Strings.Cleanup_Confirm_Title,
            PackIconLucideKind.Trash2,
            lines,
            [
                new(Strings.Cleanup_Confirm_Cancel, ConfirmChoiceKind.Dismissive),
                new(Strings.Cleanup_Confirm_Clean, ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = Strings.Cleanup_Confirm_Warning,
        };
    }
}
