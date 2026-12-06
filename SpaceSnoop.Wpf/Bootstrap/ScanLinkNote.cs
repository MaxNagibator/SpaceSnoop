namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanLinkNote
{
    public static string Hint => LocalizationSource.Instance.Get("ScanNote.Link.Hint");

    public static string Explain(string note)
    {
        return LocalizationSource.Instance.Format("ScanNote.Link.Explain", note, Hint);
    }

    public static string? Describe(long extraNameBytes)
    {
        return extraNameBytes > 0 ? $"≈{SizeFormatter.Format(extraNameBytes)}" : null;
    }
}
