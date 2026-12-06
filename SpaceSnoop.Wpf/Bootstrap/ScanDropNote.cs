namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanDropNote
{
    public static string Hint => LocalizationSource.Instance.Get("ScanNote.Drop.Hint");

    public static string? Describe(long droppedObjects, long unknownSizeFiles, long partialRecords)
    {
        var total = droppedObjects + unknownSizeFiles + partialRecords;

        return total > 0 ? Count(total, "ScanNote.Drop.Object") : null;
    }

    public static string Explain(long droppedObjects, long droppedBytes, long unknownSizeFiles, long partialRecords)
    {
        var parts = new List<string>(3);

        if (droppedObjects > 0)
        {
            var missing = LocalizationSource.Instance.Format("ScanNote.Drop.MissingFromTree", Count(droppedObjects, "ScanNote.Drop.Object"));
            parts.Add(
                missing
                + (droppedBytes > 0 ? LocalizationSource.Instance.Format("ScanNote.Drop.ApproxBytes", SizeFormatter.Format(droppedBytes)) : string.Empty));
        }

        if (partialRecords > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("ScanNote.Drop.PartialRecords", Count(partialRecords, "ScanNote.Drop.Record")));
        }

        if (unknownSizeFiles > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("ScanNote.Drop.UnknownSize", Count(unknownSizeFiles, "ScanNote.Drop.FileGenitive")));
        }

        return $"{string.Join("; ", parts)}. {Hint}";
    }

    private static string Count(long value, string wordKey)
    {
        return string.Format(CoreLoc.CurrentCulture, "{0:N0} {1}", value, LocalizationSource.Instance.PluralWord(value, wordKey));
    }
}
