using System.Runtime.InteropServices;
using System.Text;
using MonitorAutoChanger.Core.Models;
using MonitorAutoChanger.Core.Native;
using static MonitorAutoChanger.Core.Native.DisplayNative;

namespace MonitorAutoChanger.Core.Hardware;

public sealed class DdcMonitorController : IMonitorController
{
    /// <summary>
    /// VCP codes that reset monitor settings, write EEPROM, or turn off monitor power.
    /// Blocked from automated profile execution to protect against untrusted profile JSON files.
    /// </summary>
    public static bool IsBlockedAutomatedVcpCode(byte code) =>
        code is 0x04 or 0x05 or 0x06 or 0x08 or 0x0A or 0xB0 or 0xD6;

    /// <summary>
    /// Additional VCP codes that require user confirmation in manual diagnostics (e.g. Input Source 0x60).
    /// </summary>
    public static bool IsDangerousManualVcpCode(byte code) =>
        IsBlockedAutomatedVcpCode(code) || code == 0x60;

    private readonly SemaphoreSlim _busLock = new(1, 1);

    public IReadOnlyList<MonitorInfo> EnumerateMonitors()
    {
        var displayConfigMap = ReadDisplayConfigInfo();
        var results = new List<MonitorInfo>();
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

            displayConfigMap.TryGetValue(gdiName, out var cfg);

            results.Add(new MonitorInfo(
                Index: idx++,
                HMonitor: hMon,
                GdiDeviceName: gdiName,
                IsPrimary: isPrimary,
                FriendlyName: string.IsNullOrWhiteSpace(cfg?.FriendlyName) ? gdiName : cfg.FriendlyName,
                EdidId: cfg is null ? "UNKNOWN" : $"{cfg.EdidManufacturer}-{cfg.EdidProductHex}",
                OutputTechnology: cfg?.OutputTechnology ?? "Unknown",
                Width: width,
                Height: height,
                RefreshRateHz: hz,
                HdrSupported: cfg?.HdrSupported ?? false,
                HdrEnabled: cfg?.HdrEnabled ?? false,
                ColorMode: cfg?.ColorMode ?? ActiveColorMode.Unknown,
                AdapterLowPart: cfg?.AdapterId.LowPart ?? 0,
                AdapterHighPart: cfg?.AdapterId.HighPart ?? 0,
                SourceId: cfg?.SourceId ?? 0,
                TargetId: cfg?.TargetId ?? 0,
                BoundsLeft: mi.rcMonitor.Left,
                BoundsTop: mi.rcMonitor.Top,
                BoundsRight: mi.rcMonitor.Right,
                BoundsBottom: mi.rcMonitor.Bottom));

            return true;
        }, IntPtr.Zero);

        return results;
    }

    public MonitorLiveState ReadLiveState(MonitorInfo monitor, MonitorProfile profile)
    {
        _busLock.Wait();
        try
        {
            return WithPhysicalMonitor(monitor.HMonitor, hPhys =>
            {
                string? scenarioName = null;
                uint? scenarioRaw = null;
                if (profile.Features.ScenarioMode is { } sm && sm.TryParseCode(out byte smCode))
                {
                    var r = TryGetVcp(hPhys, smCode);
                    if (r.Ok)
                    {
                        scenarioRaw = r.Current;
                        scenarioName = sm.FindNameForValue(r.Current) ?? $"0x{r.Current:X2}";
                    }
                    Thread.Sleep(20);
                }

                string? overdriveName = null;
                uint? overdriveRaw = null;
                if (profile.Features.Overdrive is { } od && od.TryParseCode(out byte odCode))
                {
                    var r = TryGetVcp(hPhys, odCode);
                    if (r.Ok)
                    {
                        overdriveRaw = r.Current;
                        overdriveName = od.FindNameForValue(r.Current) ?? $"0x{r.Current:X2}";
                    }
                    Thread.Sleep(20);
                }

                uint? brightness = null;
                if (profile.Features.Brightness is { } br && br.TryParseCode(out byte brCode))
                {
                    var r = TryGetVcp(hPhys, brCode);
                    if (r.Ok) brightness = r.Current;
                    Thread.Sleep(20);
                }

                uint? contrast = null;
                if (profile.Features.Contrast is { } ct && ct.TryParseCode(out byte ctCode))
                {
                    var r = TryGetVcp(hPhys, ctCode);
                    if (r.Ok) contrast = r.Current;
                    Thread.Sleep(20);
                }

                string? colorName = null;
                if (profile.Features.ColorPreset is { } cp && cp.TryParseCode(out byte cpCode))
                {
                    var r = TryGetVcp(hPhys, cpCode);
                    if (r.Ok) colorName = cp.FindNameForValue(r.Current) ?? $"0x{r.Current:X2}";
                }

                // Refresh live HDR state
                var fresh = EnumerateMonitors().FirstOrDefault(m => m.GdiDeviceName == monitor.GdiDeviceName);
                bool hdrEnabled = fresh?.HdrEnabled ?? monitor.HdrEnabled;

                return new MonitorLiveState(
                    ScenarioModeName: scenarioName,
                    ScenarioRawValue: scenarioRaw,
                    OverdriveName: overdriveName,
                    OverdriveRawValue: overdriveRaw,
                    Brightness: brightness,
                    Contrast: contrast,
                    ColorPresetName: colorName,
                    HdrEnabled: hdrEnabled);
            });
        }
        finally
        {
            _busLock.Release();
        }
    }

    public async Task<ApplyActionResult> ApplyActionAsync(
        MonitorInfo monitor,
        MonitorProfile profile,
        DisplayAction action,
        CancellationToken ct = default)
    {
        if (!action.HasAnyEffect)
            return new ApplyActionResult(true, "Değişiklik yok", []);

        await _busLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var applied = new List<string>();
            var warnings = new List<string>();

            // Step 1: Optional Windows Display Mode (Resolution / Hz / Max Hz)
            if (action.HasDisplayModeTarget)
            {
                var freshModeMon = EnumerateMonitors().FirstOrDefault(m => m.GdiDeviceName == monitor.GdiDeviceName) ?? monitor;
                if (action.TargetWidth.HasValue && action.TargetHeight.HasValue && action.TargetRefreshRateHz.HasValue)
                {
                    uint tw = (uint)action.TargetWidth.Value;
                    uint th = (uint)action.TargetHeight.Value;
                    uint thz = (uint)action.TargetRefreshRateHz.Value;
                    if (freshModeMon.Width != tw || freshModeMon.Height != th || freshModeMon.RefreshRateHz != thz)
                    {
                        if (TrySetDisplayMode(freshModeMon, tw, th, thz, out var dmDetail))
                        {
                            applied.Add($"{tw}×{th}@{thz}Hz");
                            await Task.Delay(700, ct).ConfigureAwait(false);
                        }
                        else
                        {
                            warnings.Add($"Çözünürlük/Hz değiştirilemedi ({tw}×{th}@{thz}Hz): {dmDetail}");
                        }
                    }
                }
                else if (action.PreferMaxRefreshRate)
                {
                    if (TryBoostMaxRefreshRate(freshModeMon, out var boosted, out var boostDetail))
                    {
                        if (boosted is not null)
                        {
                            applied.Add($"Max Hz: {boosted.Label}");
                            await Task.Delay(500, ct).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        warnings.Add($"Maksimum Hz uygulanamadı: {boostDetail}");
                    }
                }
            }

            // Step 2: Optional Windows HDR transition BEFORE DDC/CI writes
            if (action.Hdr != HdrAction.LeaveUnchanged)
            {
                bool wantHdr = action.Hdr == HdrAction.Enable;
                var fresh = EnumerateMonitors().FirstOrDefault(m => m.GdiDeviceName == monitor.GdiDeviceName) ?? monitor;
                if (!fresh.HdrSupported)
                {
                    warnings.Add("Monitör HDR desteklemiyor, HDR adımı atlandı.");
                }
                else if (fresh.HdrEnabled != wantHdr)
                {
                    if (TrySetHdr(fresh, wantHdr, out var detail))
                    {
                        applied.Add(wantHdr ? "HDR=Açık" : "HDR=Kapalı");
                        // Give Windows display pipeline + monitor scaler time to re-sync after HDR switch
                        await Task.Delay(1200, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        warnings.Add($"HDR değiştirilemedi: {detail}");
                    }
                }
            }

            bool hasVcpWork =
                !string.IsNullOrWhiteSpace(action.ScenarioMode) ||
                !string.IsNullOrWhiteSpace(action.Overdrive) ||
                action.Brightness.HasValue ||
                action.Contrast.HasValue ||
                !string.IsNullOrWhiteSpace(action.ColorPreset);

            if (!hasVcpWork)
            {
                var summaryOnlyHdr = applied.Count > 0 ? string.Join(", ", applied) : "HDR zaten hedef durumdaydı";
                return new ApplyActionResult(true, summaryOnlyHdr, warnings);
            }

            // Re-resolve HMONITOR in case HDR switch refreshed handles
            var currentMon = EnumerateMonitors().FirstOrDefault(m => m.GdiDeviceName == monitor.GdiDeviceName) ?? monitor;

            return await Task.Run(() =>
            {
                return WithPhysicalMonitor(currentMon.HMonitor, hPhys =>
                {
                    int spacing = Math.Clamp(profile.CommandSpacingMs, 30, 500);
                    int postScenario = Math.Clamp(profile.PostScenarioDelayMs, 100, 1500);

                    // Step 2: Scenario / Game Mode FIRST (monitor firmware resets brightness/overdrive on mode change!)
                    if (!string.IsNullOrWhiteSpace(action.ScenarioMode) &&
                        profile.Features.ScenarioMode is { } sm &&
                        sm.TryParseCode(out byte smCode) &&
                        sm.TryGetValue(action.ScenarioMode, out uint smVal))
                    {
                        var cur = TryGetVcp(hPhys, smCode);
                        if (cur.Ok && cur.Current == smVal)
                        {
                            applied.Add($"{sm.Label}={action.ScenarioMode} (zaten aktif)");
                        }
                        else
                        {
                            if (TrySetVcpWithRetry(hPhys, smCode, smVal, out int err))
                            {
                                applied.Add($"{sm.Label}={action.ScenarioMode}");
                                // Wait for monitor firmware to finish switching preset defaults before applying overrides
                                if (!string.IsNullOrWhiteSpace(action.Overdrive) ||
                                    action.Brightness.HasValue ||
                                    action.Contrast.HasValue ||
                                    !string.IsNullOrWhiteSpace(action.ColorPreset))
                                {
                                    Thread.Sleep(postScenario);
                                }
                            }
                            else
                            {
                                warnings.Add($"{sm.Label} yazılamadı (VCP 0x{smCode:X2}=0x{smVal:X2}, Win32={err})");
                            }
                        }
                    }

                    // Step 3: Overdrive override (if specified)
                    if (!string.IsNullOrWhiteSpace(action.Overdrive) &&
                        profile.Features.Overdrive is { } od &&
                        od.TryParseCode(out byte odCode) &&
                        od.TryGetValue(action.Overdrive, out uint odVal))
                    {
                        if (TrySetVcpWithRetry(hPhys, odCode, odVal, out int err))
                        {
                            applied.Add($"{od.Label}={action.Overdrive}");
                            Thread.Sleep(spacing);
                        }
                        else
                        {
                            warnings.Add($"{od.Label} yazılamadı (VCP 0x{odCode:X2}=0x{odVal:X2}, Win32={err})");
                        }
                    }

                    // Step 4: Color Preset override (if specified)
                    if (!string.IsNullOrWhiteSpace(action.ColorPreset) &&
                        profile.Features.ColorPreset is { } cp &&
                        cp.TryParseCode(out byte cpCode) &&
                        cp.TryGetValue(action.ColorPreset, out uint cpVal))
                    {
                        if (TrySetVcpWithRetry(hPhys, cpCode, cpVal, out int err))
                        {
                            applied.Add($"{cp.Label}={action.ColorPreset}");
                            Thread.Sleep(spacing);
                        }
                        else
                        {
                            warnings.Add($"{cp.Label} yazılamadı (VCP 0x{cpCode:X2}=0x{cpVal:X2}, Win32={err})");
                        }
                    }

                    // Step 5: Brightness override (if specified)
                    if (action.Brightness.HasValue &&
                        profile.Features.Brightness is { } br &&
                        br.TryParseCode(out byte brCode))
                    {
                        uint clamped = (uint)Math.Clamp(action.Brightness.Value, (int)br.Min, (int)br.Max);
                        if (TrySetVcpWithRetry(hPhys, brCode, clamped, out int err))
                        {
                            applied.Add($"{br.Label}=%{clamped}");
                            Thread.Sleep(spacing);
                        }
                        else
                        {
                            warnings.Add($"{br.Label} yazılamadı (Win32={err})");
                        }
                    }

                    // Step 6: Contrast override (if specified)
                    if (action.Contrast.HasValue &&
                        profile.Features.Contrast is { } ctFeat &&
                        ctFeat.TryParseCode(out byte ctCode))
                    {
                        uint clamped = (uint)Math.Clamp(action.Contrast.Value, (int)ctFeat.Min, (int)ctFeat.Max);
                        if (TrySetVcpWithRetry(hPhys, ctCode, clamped, out int err))
                        {
                            applied.Add($"{ctFeat.Label}=%{clamped}");
                        }
                        else
                        {
                            warnings.Add($"{ctFeat.Label} yazılamadı (Win32={err})");
                        }
                    }

                    bool ok = applied.Count > 0 || warnings.Count == 0;
                    string summary = applied.Count > 0
                        ? string.Join(" · ", applied)
                        : "Hiçbir VCP komutu uygulanamadı";
                    return new ApplyActionResult(ok, summary, warnings);
                });
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new ApplyActionResult(false, "İptal edildi", [], "Cancelled");
        }
        catch (Exception ex)
        {
            return new ApplyActionResult(false, "DDC/CI hatası", [], ex.Message);
        }
        finally
        {
            _busLock.Release();
        }
    }

    public (bool Ok, uint Current, uint Max, int Win32Error) ReadRawVcp(MonitorInfo monitor, byte vcpCode)
    {
        _busLock.Wait();
        try
        {
            return WithPhysicalMonitor(monitor.HMonitor, hPhys =>
            {
                var r = TryGetVcp(hPhys, vcpCode);
                return (r.Ok, r.Current, r.Max, r.Win32Error);
            });
        }
        finally
        {
            _busLock.Release();
        }
    }

    public (bool Ok, int Win32Error) WriteRawVcp(MonitorInfo monitor, byte vcpCode, uint value)
    {
        _busLock.Wait();
        try
        {
            return WithPhysicalMonitor(monitor.HMonitor, hPhys =>
            {
                bool ok = TrySetVcpWithRetry(hPhys, vcpCode, value, out int err, allowDangerous: true);
                return (ok, err);
            });
        }
        finally
        {
            _busLock.Release();
        }
    }

    public IReadOnlyList<DisplayModeOption> EnumerateDisplayModes(MonitorInfo monitor)
    {
        var seen = new HashSet<(uint W, uint H, uint Hz)>();
        var list = new List<DisplayModeOption>();
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };

        int i = 0;
        while (EnumDisplaySettingsEx(monitor.GdiDeviceName, i++, ref dm, 0))
        {
            if (dm.dmBitsPerPel == 32 && dm.dmPelsWidth >= 1280 && dm.dmPelsHeight >= 720 && dm.dmDisplayFrequency >= 50)
            {
                var key = (dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
                if (seen.Add(key))
                    list.Add(new DisplayModeOption(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
            }
        }

        return list
            .OrderByDescending(m => m.Width * m.Height)
            .ThenByDescending(m => m.RefreshRateHz)
            .ToList();
    }

    public bool TrySetDisplayMode(MonitorInfo monitor, uint width, uint height, uint refreshRateHz, out string detail)
    {
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        if (!EnumDisplaySettingsEx(monitor.GdiDeviceName, ENUM_CURRENT_SETTINGS, ref dm, 0))
        {
            detail = "Mevcut ekran modu okunamadı.";
            return false;
        }

        if (dm.dmPelsWidth == width && dm.dmPelsHeight == height && dm.dmDisplayFrequency == refreshRateHz)
        {
            detail = "Zaten hedef modda.";
            return true;
        }

        dm.dmPelsWidth = width;
        dm.dmPelsHeight = height;
        dm.dmDisplayFrequency = refreshRateHz;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;

        // Always validate with CDS_TEST before committing!
        int testRes = ChangeDisplaySettingsEx(monitor.GdiDeviceName, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (testRes != DISP_CHANGE_SUCCESSFUL)
        {
            detail = $"Mod desteklenmiyor (CDS_TEST={testRes}).";
            return false;
        }

        int applyRes = ChangeDisplaySettingsEx(monitor.GdiDeviceName, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        if (applyRes == DISP_CHANGE_SUCCESSFUL)
        {
            detail = $"OK ({width}×{height}@{refreshRateHz}Hz)";
            return true;
        }

        detail = $"ChangeDisplaySettingsEx hatası ({applyRes}).";
        return false;
    }

    public bool TryBoostMaxRefreshRate(MonitorInfo monitor, out DisplayModeOption? appliedMode, out string detail)
    {
        appliedMode = null;
        var fresh = EnumerateMonitors().FirstOrDefault(m => m.GdiDeviceName == monitor.GdiDeviceName) ?? monitor;
        var modes = EnumerateDisplayModes(fresh);
        var bestAtCurrentRes = modes
            .Where(m => m.Width == fresh.Width && m.Height == fresh.Height)
            .OrderByDescending(m => m.RefreshRateHz)
            .FirstOrDefault();

        if (bestAtCurrentRes is null)
        {
            detail = "Mevcut çözünürlük için mod bulunamadı.";
            return false;
        }

        if (bestAtCurrentRes.RefreshRateHz <= fresh.RefreshRateHz)
        {
            detail = $"Zaten maksimum Hz'de ({fresh.RefreshRateHz}Hz).";
            return true;
        }

        if (TrySetDisplayMode(fresh, bestAtCurrentRes.Width, bestAtCurrentRes.Height, bestAtCurrentRes.RefreshRateHz, out detail))
        {
            appliedMode = bestAtCurrentRes;
            return true;
        }

        return false;
    }

    public (bool Ok, string Capabilities, int Win32Error) ReadCapabilitiesString(MonitorInfo monitor)
    {
        _busLock.Wait();
        try
        {
            return WithPhysicalMonitor(monitor.HMonitor, hPhys =>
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
            });
        }
        finally
        {
            _busLock.Release();
        }
    }

    private static readonly int[] WindowsDpiSteps = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    public int? GetDpiScalePercent(MonitorInfo monitor)
    {
        var req = new DISPLAYCONFIG_SOURCE_DPI_SCALE_GET
        {
            header = new DISPLAYCONFIG_SIGNED_DEVICE_INFO_HEADER
            {
                type = -3,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DPI_SCALE_GET>(),
                adapterId = new LUID { LowPart = monitor.AdapterLowPart, HighPart = monitor.AdapterHighPart },
                id = monitor.SourceId
            }
        };

        if (DisplayConfigGetDeviceInfo(ref req) != 0)
            return null;

        int recIdx = Math.Abs(req.minScaleRel);
        int curIdx = recIdx + req.curScaleRel;
        return curIdx >= 0 && curIdx < WindowsDpiSteps.Length ? WindowsDpiSteps[curIdx] : null;
    }

    public bool TrySetDpiScalePercent(MonitorInfo monitor, int targetPercent, out string detail)
    {
        int targetIdx = Array.IndexOf(WindowsDpiSteps, targetPercent);
        if (targetIdx < 0)
        {
            detail = $"Desteklenmeyen ölçek değeri: %{targetPercent}";
            return false;
        }

        var adapterId = new LUID { LowPart = monitor.AdapterLowPart, HighPart = monitor.AdapterHighPart };
        var getReq = new DISPLAYCONFIG_SOURCE_DPI_SCALE_GET
        {
            header = new DISPLAYCONFIG_SIGNED_DEVICE_INFO_HEADER
            {
                type = -3,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DPI_SCALE_GET>(),
                adapterId = adapterId,
                id = monitor.SourceId
            }
        };

        int getHr = DisplayConfigGetDeviceInfo(ref getReq);
        if (getHr != 0)
        {
            detail = $"DPI bilgisi okunamadı (Win32={getHr})";
            return false;
        }

        int recIdx = Math.Abs(getReq.minScaleRel);
        int desiredRel = Math.Clamp(targetIdx - recIdx, getReq.minScaleRel, getReq.maxScaleRel);
        if (desiredRel == getReq.curScaleRel)
        {
            detail = $"Ölçek zaten %{targetPercent}";
            return true;
        }

        var setReq = new DISPLAYCONFIG_SOURCE_DPI_SCALE_SET
        {
            header = new DISPLAYCONFIG_SIGNED_DEVICE_INFO_HEADER
            {
                type = -4,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DPI_SCALE_SET>(),
                adapterId = adapterId,
                id = monitor.SourceId
            },
            scaleRel = desiredRel
        };

        int setHr = DisplayConfigSetDeviceInfo(ref setReq);
        if (setHr == 0)
        {
            detail = $"Ölçek %{WindowsDpiSteps[recIdx + desiredRel]} uygulandı";
            return true;
        }

        detail = $"DPI değiştirilemedi (Win32={setHr})";
        return false;
    }

    public bool TrySetHdr(MonitorInfo monitor, bool enable, out string detail)
    {
        var adapterId = new LUID { LowPart = monitor.AdapterLowPart, HighPart = monitor.AdapterHighPart };

        // Try Windows 11 24H2+ DISPLAYCONFIG_SET_HDR_STATE (type 16) first
        var hdrSet = new DISPLAYCONFIG_SET_HDR_STATE
        {
            header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
            {
                type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_SET_HDR_STATE,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SET_HDR_STATE>(),
                adapterId = adapterId,
                id = monitor.TargetId
            },
            value = enable ? 1u : 0u
        };

        int hr = DisplayConfigSetDeviceInfo(ref hdrSet);
        if (hr == 0)
        {
            detail = "SET_HDR_STATE OK";
            return true;
        }

        // Fallback to legacy DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE (type 10) for older Windows 10/11 builds
        var legacySet = new DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE
        {
            header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
            {
                type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE,
                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE>(),
                adapterId = adapterId,
                id = monitor.TargetId
            },
            value = enable ? 1u : 0u
        };

        int hr2 = DisplayConfigSetDeviceInfo(ref legacySet);
        if (hr2 == 0)
        {
            detail = "SET_ADVANCED_COLOR_STATE OK";
            return true;
        }

        detail = $"Win32 error (HDR2={hr}, Legacy={hr2})";
        return false;
    }

    private sealed record DisplayConfigEntry(
        string FriendlyName,
        string EdidManufacturer,
        string EdidProductHex,
        string OutputTechnology,
        bool HdrSupported,
        bool HdrEnabled,
        ActiveColorMode ColorMode,
        LUID AdapterId,
        uint SourceId,
        uint TargetId);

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

            bool hdrSupported = false;
            bool hdrEnabled = false;
            ActiveColorMode colorMode = ActiveColorMode.Unknown;

            // Try Windows 11 24H2+ GET_ADVANCED_COLOR_INFO_2 (type 15) first to avoid WCG/ACM false positives
            var color2 = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2>(),
                    adapterId = path.targetInfo.adapterId,
                    id = path.targetInfo.id
                }
            };
            if (DisplayConfigGetDeviceInfo(ref color2) == 0)
            {
                hdrSupported = (color2.value & (1u << 4)) != 0 || (color2.value & 1u) != 0;
                colorMode = color2.activeColorMode switch
                {
                    0 => ActiveColorMode.Sdr,
                    1 => ActiveColorMode.Wcg,
                    2 => ActiveColorMode.Hdr,
                    _ => ActiveColorMode.Unknown
                };
                hdrEnabled = colorMode == ActiveColorMode.Hdr || (color2.value & (1u << 5)) != 0;
            }
            else
            {
                var colorLegacy = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };
                if (DisplayConfigGetDeviceInfo(ref colorLegacy) == 0)
                {
                    hdrSupported = (colorLegacy.value & 1u) != 0;
                    hdrEnabled = (colorLegacy.value & 2u) != 0;
                    colorMode = hdrEnabled ? ActiveColorMode.Hdr : ActiveColorMode.Sdr;
                }
            }

            map[src.viewGdiDeviceName] = new DisplayConfigEntry(
                FriendlyName: tgt.monitorFriendlyDeviceName,
                EdidManufacturer: DecodeEdidManufacturer(tgt.edidManufactureId),
                EdidProductHex: $"{tgt.edidProductCodeId:X4}",
                OutputTechnology: FormatOutputTech(tgt.outputTechnology),
                HdrSupported: hdrSupported,
                HdrEnabled: hdrEnabled,
                ColorMode: colorMode,
                AdapterId: path.targetInfo.adapterId,
                SourceId: path.sourceInfo.id,
                TargetId: path.targetInfo.id);
        }

        return map;
    }

    private static string DecodeEdidManufacturer(ushort raw)
    {
        if (raw == 0) return "UNK";
        ushort swapped = (ushort)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));
        char c1 = (char)(((swapped >> 10) & 0x1F) + 'A' - 1);
        char c2 = (char)(((swapped >> 5) & 0x1F) + 'A' - 1);
        char c3 = (char)((swapped & 0x1F) + 'A' - 1);
        return new string([c1, c2, c3]);
    }

    private static string FormatOutputTech(uint tech) => tech switch
    {
        0 => "VGA",
        4 => "DVI",
        5 => "HDMI",
        10 => "DisplayPort",
        11 => "eDP",
        _ => $"Diğer({tech})"
    };

    private static T WithPhysicalMonitor<T>(IntPtr hMonitor, Func<IntPtr, T> action)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            throw new InvalidOperationException($"Fiziksel monitör bulunamadı (Win32={Marshal.GetLastWin32Error()})");

        var arr = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, arr))
            throw new InvalidOperationException($"Fiziksel monitör tutamacı alınamadı (Win32={Marshal.GetLastWin32Error()})");

        try
        {
            return action(arr[0].hPhysicalMonitor);
        }
        finally
        {
            DestroyPhysicalMonitors(count, arr);
        }
    }

    private static (bool Ok, uint Current, uint Max, int Win32Error) TryGetVcp(IntPtr hPhys, byte code, int retries = 2)
    {
        for (int attempt = 0; attempt <= retries; attempt++)
        {
            if (GetVCPFeatureAndVCPFeatureReply(hPhys, code, out _, out uint cur, out uint max))
                return (true, cur, max, 0);
            if (attempt < retries)
                Thread.Sleep(40);
        }
        return (false, 0, 0, Marshal.GetLastWin32Error());
    }

    private static bool TrySetVcpWithRetry(IntPtr hPhys, byte code, uint value, out int lastError, int retries = 2, bool allowDangerous = false)
    {
        if (!allowDangerous && IsBlockedAutomatedVcpCode(code))
        {
            lastError = 5; // Blocked destructive VCP code
            return false;
        }

        lastError = 0;
        for (int attempt = 0; attempt <= retries; attempt++)
        {
            if (SetVCPFeature(hPhys, code, value))
                return true;
            lastError = Marshal.GetLastWin32Error();
            if (attempt < retries)
                Thread.Sleep(80);
        }
        return false;
    }
}
