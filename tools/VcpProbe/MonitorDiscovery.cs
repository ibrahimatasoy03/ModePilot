using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using static VcpProbe.NativeMethods;

namespace VcpProbe;

public sealed record MonitorIdentity(
    int Index,
    [property: JsonIgnore] IntPtr HMonitor,
    string GdiDeviceName,
    bool IsPrimary,
    string FriendlyName,
    string PhysicalDescription,
    string EdidManufacturer,
    string EdidProductHex,
    string OutputTechnology,
    uint Width,
    uint Height,
    uint RefreshRateHz,
    bool HdrSupported,
    bool HdrEnabled,
    uint BitsPerColorChannel,
    string DevicePath);

internal static class MonitorDiscovery
{
    public static List<MonitorIdentity> EnumerateMonitors()
    {
        var displayConfigMap = ReadDisplayConfigInfo();
        var results = new List<MonitorIdentity>();
        int idx = 0;

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(hMon, ref mi))
                return true;

            var gdiName = mi.szDevice;
            bool isPrimary = (mi.dwFlags & 1) != 0;

            uint width = 0, height = 0, hz = 0;
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettingsEx(gdiName, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                width = dm.dmPelsWidth;
                height = dm.dmPelsHeight;
                hz = dm.dmDisplayFrequency;
            }

            string physDesc = "(unknown)";
            if (GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) && count > 0)
            {
                var arr = new PHYSICAL_MONITOR[count];
                if (GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                {
                    physDesc = arr[0].szPhysicalMonitorDescription;
                    DestroyPhysicalMonitors(count, arr);
                }
            }

            displayConfigMap.TryGetValue(gdiName, out var cfg);

            results.Add(new MonitorIdentity(
                Index: idx++,
                HMonitor: hMon,
                GdiDeviceName: gdiName,
                IsPrimary: isPrimary,
                FriendlyName: string.IsNullOrWhiteSpace(cfg?.FriendlyName) ? physDesc : cfg.FriendlyName,
                PhysicalDescription: physDesc,
                EdidManufacturer: cfg?.EdidManufacturer ?? "???",
                EdidProductHex: cfg?.EdidProductHex ?? "0000",
                OutputTechnology: cfg?.OutputTechnology ?? "Unknown",
                Width: width,
                Height: height,
                RefreshRateHz: hz,
                HdrSupported: cfg?.HdrSupported ?? false,
                HdrEnabled: cfg?.HdrEnabled ?? false,
                BitsPerColorChannel: cfg?.BitsPerColorChannel ?? 0,
                DevicePath: cfg?.DevicePath ?? ""));

            return true;
        }, IntPtr.Zero);

        return results;
    }

    private sealed record DisplayConfigEntry(
        string FriendlyName,
        string EdidManufacturer,
        string EdidProductHex,
        string OutputTechnology,
        bool HdrSupported,
        bool HdrEnabled,
        uint BitsPerColorChannel,
        string DevicePath);

    private static Dictionary<string, DisplayConfigEntry> ReadDisplayConfigInfo()
    {
        var map = new Dictionary<string, DisplayConfigEntry>(StringComparer.OrdinalIgnoreCase);

        if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0)
            return map;

        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
            return map;

        for (int i = 0; i < pathCount; i++)
        {
            var path = paths[i];

            var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                    adapterId = path.sourceInfo.adapterId,
                    id = path.sourceInfo.id
                }
            };
            if (DisplayConfigGetDeviceInfo(ref src) != 0)
                continue;

            var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                    adapterId = path.targetInfo.adapterId,
                    id = path.targetInfo.id
                }
            };
            if (DisplayConfigGetDeviceInfo(ref tgt) != 0)
                continue;

            var color = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(),
                    adapterId = path.targetInfo.adapterId,
                    id = path.targetInfo.id
                }
            };
            bool hdrSupported = false, hdrEnabled = false;
            uint bpc = 0;
            if (DisplayConfigGetDeviceInfo(ref color) == 0)
            {
                hdrSupported = (color.value & 0x1) != 0;
                hdrEnabled = (color.value & 0x2) != 0;
                bpc = color.bitsPerColorChannel;
            }

            map[src.viewGdiDeviceName] = new DisplayConfigEntry(
                FriendlyName: tgt.monitorFriendlyDeviceName,
                EdidManufacturer: DecodeEdidManufacturer(tgt.edidManufactureId),
                EdidProductHex: $"{tgt.edidProductCodeId:X4}",
                OutputTechnology: FormatOutputTech(tgt.outputTechnology),
                HdrSupported: hdrSupported,
                HdrEnabled: hdrEnabled,
                BitsPerColorChannel: bpc,
                DevicePath: tgt.monitorDevicePath);
        }

        return map;
    }

    private static string DecodeEdidManufacturer(ushort raw)
    {
        if (raw == 0) return "???";
        // EDID manufacturer ID is stored big-endian in EDID, Windows reports it as little-endian ushort
        ushort swapped = (ushort)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));
        char c1 = (char)(((swapped >> 10) & 0x1F) + 'A' - 1);
        char c2 = (char)(((swapped >> 5) & 0x1F) + 'A' - 1);
        char c3 = (char)((swapped & 0x1F) + 'A' - 1);
        return new string([c1, c2, c3]);
    }

    private static string FormatOutputTech(uint tech) => tech switch
    {
        0 => "HD15/VGA",
        4 => "DVI",
        5 => "HDMI",
        10 => "DisplayPort External",
        11 => "DisplayPort Embedded (eDP)",
        12 => "UDI External",
        13 => "UDI Embedded",
        15 => "Miracast",
        _ => $"Other({tech})"
    };

    public static T WithPhysicalMonitor<T>(IntPtr hMonitor, Func<IntPtr, T> action)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            throw new InvalidOperationException($"GetNumberOfPhysicalMonitorsFromHMONITOR failed (Win32={Marshal.GetLastWin32Error()})");

        var arr = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, arr))
            throw new InvalidOperationException($"GetPhysicalMonitorsFromHMONITOR failed (Win32={Marshal.GetLastWin32Error()})");

        try
        {
            return action(arr[0].hPhysicalMonitor);
        }
        finally
        {
            DestroyPhysicalMonitors(count, arr);
        }
    }

    public static (bool Ok, string Capabilities, int Win32Error) TryGetCapabilities(IntPtr hPhys)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetCapabilitiesStringLength(hPhys, out uint len) && len > 0)
            {
                var buf = new byte[len];
                if (CapabilitiesRequestAndCapabilitiesReply(hPhys, buf, len))
                {
                    var text = Encoding.ASCII.GetString(buf).TrimEnd('\0', ' ', '\r', '\n');
                    return (true, text, 0);
                }
            }
            Thread.Sleep(60);
        }
        return (false, string.Empty, Marshal.GetLastWin32Error());
    }

    public static (bool Ok, uint Current, uint Max, MC_VCP_CODE_TYPE Type, int Win32Error) TryGetVcp(IntPtr hPhys, byte code, int retries = 2)
    {
        for (int attempt = 0; attempt <= retries; attempt++)
        {
            if (GetVCPFeatureAndVCPFeatureReply(hPhys, code, out var vct, out uint cur, out uint max))
                return (true, cur, max, vct, 0);

            if (attempt < retries)
                Thread.Sleep(35);
        }
        return (false, 0, 0, MC_VCP_CODE_TYPE.MC_SET_PARAMETER, Marshal.GetLastWin32Error());
    }

    public static (bool Ok, int Win32Error) TrySetVcp(IntPtr hPhys, byte code, uint value)
    {
        if (SetVCPFeature(hPhys, code, value))
            return (true, 0);
        return (false, Marshal.GetLastWin32Error());
    }
}
