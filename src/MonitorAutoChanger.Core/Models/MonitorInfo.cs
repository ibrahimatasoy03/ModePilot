namespace MonitorAutoChanger.Core.Models;

public enum ActiveColorMode
{
    Unknown = -1,
    Sdr = 0,
    Wcg = 1,
    Hdr = 2
}

public sealed record MonitorInfo(
    int Index,
    IntPtr HMonitor,
    string GdiDeviceName,
    bool IsPrimary,
    string FriendlyName,
    string EdidId,
    string OutputTechnology,
    uint Width,
    uint Height,
    uint RefreshRateHz,
    bool HdrSupported,
    bool HdrEnabled,
    ActiveColorMode ColorMode,
    uint AdapterLowPart,
    int AdapterHighPart,
    uint SourceId,
    uint TargetId,
    int BoundsLeft,
    int BoundsTop,
    int BoundsRight,
    int BoundsBottom)
{
    public string DisplayLabel => $"{FriendlyName} ({EdidId}) — {Width}×{Height} @ {RefreshRateHz}Hz";
}

public sealed record DisplayModeOption(
    uint Width,
    uint Height,
    uint RefreshRateHz)
{
    public string Label => $"{Width}×{Height} @ {RefreshRateHz}Hz";
    public override string ToString() => Label;
}

public sealed record MonitorLiveState(
    string? ScenarioModeName,
    uint? ScenarioRawValue,
    string? OverdriveName,
    uint? OverdriveRawValue,
    uint? Brightness,
    uint? Contrast,
    string? ColorPresetName,
    bool HdrEnabled);
