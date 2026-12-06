namespace SpaceSnoop.Core;

public sealed class ScanRootLinkException(string path, string message) : IOException(message)
{
    public string Path { get; } = path;

    public static string Describe(string path)
    {
        return CoreLoc.Format("ScanRootLink.Describe", path);
    }

    public static string DescribeUnverified(string path)
    {
        return CoreLoc.Format("ScanRootLink.Unverified", path);
    }
}
