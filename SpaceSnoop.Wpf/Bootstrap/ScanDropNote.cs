namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanDropNote
{
    public static string Hint => Strings.ScanNote_Drop_Hint;

    public static string? Describe(long droppedObjects, long unknownSizeFiles, long partialRecords)
    {
        var total = droppedObjects + unknownSizeFiles + partialRecords;

        return total > 0 ? Count(total, Strings.ScanNote_Drop_Object) : null;
    }

    public static string Explain(long droppedObjects, long droppedBytes, long unknownSizeFiles, long partialRecords)
    {
        var parts = new List<string>(3);

        if (droppedObjects > 0)
        {
            parts.Add(
                Strings.Format_ScanNote_Drop_MissingFromTree(Count(droppedObjects, Strings.ScanNote_Drop_Object))
                + (droppedBytes > 0 ? Strings.Format_ScanNote_Drop_ApproxBytes(SizeFormatter.Format(droppedBytes)) : string.Empty));
        }

        if (partialRecords > 0)
        {
            parts.Add(
                Strings.Format_ScanNote_Drop_PartialRecords(Count(partialRecords, Strings.ScanNote_Drop_Record)));
        }

        if (unknownSizeFiles > 0)
        {
            parts.Add(Strings.Format_ScanNote_Drop_UnknownSize(Count(unknownSizeFiles, Strings.ScanNote_Drop_FileGenitive)));
        }

        return $"{string.Join("; ", parts)}. {Hint}";
    }

    private static string Count(long value, string forms)
    {
        return $"{value:N0} {Plural.Word(value, forms)}";
    }
}
