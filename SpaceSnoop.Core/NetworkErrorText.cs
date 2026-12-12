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

        var target = string.IsNullOrWhiteSpace(path) ? Strings.NetworkError_FallbackTarget : path.Trim();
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
        return isElevated
            ? Strings.Format_NetworkError_AccessDeniedElevated(target)
            : Strings.Format_NetworkError_AccessDenied(target);
    }

    private static string DescribeLogonFailure(string target, bool isElevated)
    {
        return isElevated
            ? Strings.Format_NetworkError_LogonFailureElevated(target)
            : Strings.Format_NetworkError_LogonFailure(target);
    }

    private static string DescribeCredentialConflict(string target, string? host)
    {
        var server = string.IsNullOrEmpty(host) ? Strings.NetworkError_ServerThis : Strings.Format_NetworkError_ServerNamed(host);
        return Strings.Format_NetworkError_CredentialConflict(target, server);
    }

    private static string DescribeBadNetPath(string target, string? host)
    {
        return string.IsNullOrEmpty(host)
            ? Strings.Format_NetworkError_BadNetPathNoHost(target)
            : Strings.Format_NetworkError_BadNetPath(host, target);
    }

    private static string DescribeBadNetName(string target)
    {
        return Strings.Format_NetworkError_BadNetName(target);
    }
}
