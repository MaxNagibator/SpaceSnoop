using System.ComponentModel;

namespace SpaceSnoop.Core;

public static class NetworkErrorText
{
    private const int ErrorAccessDenied = 5;
    private const int ErrorBadNetPath = 53;
    private const int ErrorBadNetName = 67;
    private const int ErrorInvalidPassword = 86;
    private const int ErrorSessionCredentialConflict = 1219;
    private const int ErrorLogonFailure = 1326;
    private const int FacilityWin32Mask = unchecked((int)0xFFFF_0000);
    private const int FacilityWin32 = unchecked((int)0x8007_0000);

    public static string Describe(Exception exception, string path, bool isElevated)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var target = string.IsNullOrWhiteSpace(path) ? CoreLoc.Get("NetworkError.FallbackTarget") : path.Trim();
        var host = UncPath.GetHost(target);

        return ExtractWin32ErrorCode(exception) switch
        {
            ErrorAccessDenied => DescribeAccessDenied(target, isElevated),
            ErrorInvalidPassword or ErrorLogonFailure => DescribeLogonFailure(target, isElevated),
            ErrorSessionCredentialConflict => DescribeCredentialConflict(target, host),
            ErrorBadNetPath => DescribeBadNetPath(target, host),
            ErrorBadNetName => DescribeBadNetName(target),
            _ => exception.Message,
        };
    }

    internal static int? ExtractWin32ErrorCode(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Win32Exception win32 && win32.NativeErrorCode != 0)
            {
                return win32.NativeErrorCode;
            }

            if ((current.HResult & FacilityWin32Mask) == FacilityWin32)
            {
                var code = current.HResult & 0xFFFF;

                if (code != 0)
                {
                    return code;
                }
            }
        }

        return null;
    }

    private static string DescribeAccessDenied(string target, bool isElevated)
    {
        return CoreLoc.Format(isElevated ? "NetworkError.AccessDeniedElevated" : "NetworkError.AccessDenied", target);
    }

    private static string DescribeLogonFailure(string target, bool isElevated)
    {
        return CoreLoc.Format(isElevated ? "NetworkError.LogonFailureElevated" : "NetworkError.LogonFailure", target);
    }

    private static string DescribeCredentialConflict(string target, string? host)
    {
        var server = string.IsNullOrEmpty(host)
            ? CoreLoc.Get("NetworkError.ServerThis")
            : CoreLoc.Format("NetworkError.ServerNamed", host);
        return CoreLoc.Format("NetworkError.CredentialConflict", target, server);
    }

    private static string DescribeBadNetPath(string target, string? host)
    {
        return string.IsNullOrEmpty(host)
            ? CoreLoc.Format("NetworkError.BadNetPathNoHost", target)
            : CoreLoc.Format("NetworkError.BadNetPath", host, target);
    }

    private static string DescribeBadNetName(string target)
    {
        return CoreLoc.Format("NetworkError.BadNetName", target);
    }
}
