namespace MonitorAutoChanger.Core.Detection;

public sealed record ForegroundWindowInfo(
    IntPtr Hwnd,
    uint ProcessId,
    string ProcessName,
    string ExecutablePath,
    string WindowTitle,
    IntPtr MonitorHandle,
    bool IsFullscreenWindow,
    bool IsD3DFullscreen);
