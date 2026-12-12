namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanDropNote
{
    public static string Hint => Strings.ScanNote_Drop_Hint;

    public static string? Describe(long droppedObjects, long unknownSizeFiles, long partialRecords)
    {
        var total = droppedObjects + unknownSizeFiles + partialRecords;

        return total > 0 ? Strings.Format_ScanNote_Drop_Object(total) : null;
    }

    public static string Explain(long droppedObjects, long droppedBytes, long unknownSizeFiles, long partialRecords)
    {
        var parts = new List<string>(3);

        if (droppedObjects > 0)
        {
            parts.Add(
                Strings.Format_ScanNote_Drop_MissingFromTree(Strings.Format_ScanNote_Drop_Object(droppedObjects))
                + (droppedBytes > 0 ? Strings.Format_ScanNote_Drop_ApproxBytes(SizeFormatter.Format(droppedBytes)) : string.Empty));
        }

        if (partialRecords > 0)
        {
            parts.Add(
                Strings.Format_ScanNote_Drop_PartialRecords(Strings.Format_ScanNote_Drop_Record(partialRecords)));
        }

        if (unknownSizeFiles > 0)
        {
            parts.Add(Strings.Format_ScanNote_Drop_UnknownSize(Strings.Format_ScanNote_Drop_FileGenitive(unknownSizeFiles)));
        }

        return $"{string.Join("; ", parts)}. {Hint}";
    }
}
