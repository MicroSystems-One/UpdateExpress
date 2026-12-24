using System;
using System.Runtime.InteropServices;

namespace UpdateExpress.Services;

/// <summary>
/// Whether a person is logged on. The session-0 service uses this before it installs
/// Windows updates. A locked or disconnected session still counts as logged on.
/// </summary>
internal static class InteractiveUserSession
{
    internal static Func<bool>? LoggedOnOverride;

    internal static bool AnyUserLoggedOn()
    {
        if (LoggedOnOverride is not null) return LoggedOnOverride();
        return DetectLoggedOnUser();
    }

    private static bool DetectLoggedOnUser()
    {
        IntPtr buffer = IntPtr.Zero;
        try
        {
            if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out buffer, out int count) || buffer == IntPtr.Zero)
                return FallbackConsoleUser();

            int size = Marshal.SizeOf<WtsSessionInfo>();
            for (int i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<WtsSessionInfo>(buffer + (i * size));
                if (info.State is not (WtsConnectState.Active or WtsConnectState.Connected or WtsConnectState.Disconnected))
                    continue;
                string user = QueryUserName(info.SessionId);
                if (IsInteractiveUser(user))
                    return true;
            }
            return false;
        }
        catch
        {
            return FallbackConsoleUser();
        }
        finally
        {
            if (buffer != IntPtr.Zero) WTSFreeMemory(buffer);
        }
    }

    private static bool FallbackConsoleUser()
    {
        try
        {
            uint session = WTSGetActiveConsoleSessionId();
            if (session == 0xFFFFFFFF) return false;
            return IsInteractiveUser(QueryUserName((int)session));
        }
        catch
        {
            return true;
        }
    }

    private static string QueryUserName(int sessionId)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, WtsInfoClass.UserName, out IntPtr data, out _) ||
            data == IntPtr.Zero)
            return "";
        try { return Marshal.PtrToStringUni(data) ?? ""; }
        finally { WTSFreeMemory(data); }
    }

    internal static bool IsInteractiveUser(string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName)) return false;
        string name = userName.Trim();
        return !name.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("LOCAL SERVICE", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("NETWORK SERVICE", StringComparison.OrdinalIgnoreCase);
    }

    private enum WtsConnectState
    {
        Active = 0,
        Connected = 1,
        ConnectQuery = 2,
        Shadow = 3,
        Disconnected = 4,
        Idle = 5,
        Listen = 6,
        Reset = 7,
        Down = 8,
        Init = 9
    }

    private enum WtsInfoClass
    {
        UserName = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public int SessionId;
        public IntPtr WinStationName;
        public WtsConnectState State;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr sessionInfo, out int count);

    [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, WtsInfoClass infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();
}
