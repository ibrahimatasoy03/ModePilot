using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.Core.Hardware;

public sealed record ApplyActionResult(
    bool Success,
    string Summary,
    List<string> Warnings,
    string? Error = null);

public interface IMonitorController
{
    IReadOnlyList<MonitorInfo> EnumerateMonitors();
    IReadOnlyList<DisplayModeOption> EnumerateDisplayModes(MonitorInfo monitor);
    MonitorLiveState ReadLiveState(MonitorInfo monitor, MonitorProfile profile);
    Task<ApplyActionResult> ApplyActionAsync(MonitorInfo monitor, MonitorProfile profile, DisplayAction action, CancellationToken ct = default);
    (bool Ok, uint Current, uint Max, int Win32Error) ReadRawVcp(MonitorInfo monitor, byte vcpCode);
    (bool Ok, int Win32Error) WriteRawVcp(MonitorInfo monitor, byte vcpCode, uint value);
    (bool Ok, string Capabilities, int Win32Error) ReadCapabilitiesString(MonitorInfo monitor);
    bool TrySetHdr(MonitorInfo monitor, bool enable, out string detail);
    bool TrySetDisplayMode(MonitorInfo monitor, uint width, uint height, uint refreshRateHz, out string detail);
    bool TryBoostMaxRefreshRate(MonitorInfo monitor, out DisplayModeOption? appliedMode, out string detail);
    int? GetDpiScalePercent(MonitorInfo monitor);
    bool TrySetDpiScalePercent(MonitorInfo monitor, int targetPercent, out string detail);
}
