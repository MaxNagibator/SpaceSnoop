namespace SpaceSnoop.Core;

public sealed class ScanRootLinkException(string path, string message) : IOException(message)
{
    public string Path { get; } = path;

    public static string Describe(string path)
    {
        return Strings.Format_ScanRootLink_Describe(path);
    }

    public static string DescribeUnverified(string path)
    {
        return Strings.Format_ScanRootLink_Unverified(path);
    }
}
