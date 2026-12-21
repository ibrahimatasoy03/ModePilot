using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MonitorAutoChanger.Core.Native;
using static MonitorAutoChanger.Core.Native.DisplayNative;
using static MonitorAutoChanger.Core.Native.WindowNative;

namespace MonitorAutoChanger.Core.Detection;

/// <summary>
/// Zero-polling foreground window tracker using Win32 SetWinEventHook (EVENT_SYSTEM_FOREGROUND).
/// Must be started on a thread with a Windows message loop (e.g. WPF UI Dispatcher thread).
/// </summary>
public sealed class ForegroundTracker : IDisposable
{
    private IntPtr _hookHandle;
    private WinEventDelegate? _winEventDelegate;
    private bool _disposed;

    public event Action<ForegroundWindowInfo>? ForegroundChanged;

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero) return;

        // Keep delegate rooted so GC never collects it while hook is active
        _winEventDelegate = OnWinEvent;
        _hookHandle = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        // Emit initial foreground state
        var initial = QueryCurrentForeground();
        if (initial is not null)
            ForegroundChanged?.Invoke(initial);
    }

    public void Stop()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _winEventDelegate = null;
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero) return;
        var info = InspectWindow(hwnd);
        if (info is not null)
            ForegroundChanged?.Invoke(info);
    }

    public static ForegroundWindowInfo? QueryCurrentForeground()
    {
        var hwnd = GetForegroundWindow();
        return hwnd == IntPtr.Zero ? null : InspectWindow(hwnd);
    }

    public static ForegroundWindowInfo? InspectWindow(IntPtr hwnd)
    {
        try
        {
            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return null;

            string exePath = QueryProcessPath(pid);
            string procName = !string.IsNullOrEmpty(exePath)
                ? Path.GetFileName(exePath)
                : TryGetProcessNameFallback(pid);

            if (string.IsNullOrWhiteSpace(procName))
                return null;

            var hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            bool isFsRect = CheckIsFullscreenRect(hwnd, hMon);
            bool isD3dFs = SHQueryUserNotificationState(out var quns) == 0 &&
                           quns == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN;

            return new ForegroundWindowInfo(
                Hwnd: hwnd,
                ProcessId: pid,
                ProcessName: procName,
                ExecutablePath: exePath,
                WindowTitle: "",
                MonitorHandle: hMon,
                IsFullscreenWindow: isFsRect,
                IsD3DFullscreen: isD3dFs);
        }
        catch
        {
            return null;
        }
    }

    public static bool IsProcessAlive(uint pid)
    {
        if (pid == 0) return false;
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero)
        {
            // ERROR_ACCESS_DENIED (5) on an elevated/anti-cheat protected process means the PID still exists
            return Marshal.GetLastWin32Error() == 5;
        }
        try
        {
            return GetExitCodeProcess(hProc, out uint exitCode) && exitCode == STILL_ACTIVE;
        }
        finally
        {
            CloseHandle(hProc);
        }
    }

    private static string QueryProcessPath(uint pid)
    {
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return "";
        try
        {
            uint size = 1024;
            var sb = new StringBuilder((int)size);
            if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                return sb.ToString();
            return "";
        }
        finally
        {
            CloseHandle(hProc);
        }
    }

    private static string TryGetProcessNameFallback(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName + ".exe";
        }
        catch
        {
            return "";
        }
    }

    private static bool CheckIsFullscreenRect(IntPtr hwnd, IntPtr hMon)
    {
        if (hMon == IntPtr.Zero) return false;
        if (!GetWindowRect(hwnd, out var wr)) return false;

        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(hMon, ref mi)) return false;

        var mr = mi.rcMonitor;
        int winW = wr.Right - wr.Left;
        int winH = wr.Bottom - wr.Top;
        int monW = mr.Right - mr.Left;
        int monH = mr.Bottom - mr.Top;

        return winW >= monW && winH >= monH &&
               Math.Abs(wr.Left - mr.Left) <= 2 &&
               Math.Abs(wr.Top - mr.Top) <= 2;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
