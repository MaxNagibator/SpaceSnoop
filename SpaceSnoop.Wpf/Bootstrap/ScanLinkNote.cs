namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanLinkNote
{
    public static string Hint => Strings.ScanNote_Link_Hint;

    public static string Explain(string note)
    {
        return Strings.Format_ScanNote_Link_Explain(note, Hint);
    }

    public static string? Describe(long extraNameBytes)
    {
        return extraNameBytes > 0 ? $"≈{SizeFormatter.Format(extraNameBytes)}" : null;
    }
}
