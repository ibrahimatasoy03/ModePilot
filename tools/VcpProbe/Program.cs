using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VcpProbe;

public sealed record VcpReading(
    string CodeHex,
    byte Code,
    string Name,
    uint Current,
    string CurrentHex,
    uint Max,
    string MaxHex,
    string Type,
    List<string>? AdvertisedValues);

public sealed record ProbeSnapshot(
    DateTimeOffset CapturedAt,
    string Label,
    MonitorIdentity Monitor,
    string CapabilitiesString,
    List<VcpReading> Readings);

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        string cmd = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        try
        {
            return cmd switch
            {
                "list" => CmdList(),
                "probe" => CmdProbe(rest),
                "diff" => CmdDiff(rest),
                "get" => CmdGet(rest),
                "set" => CmdSet(rest),
                "watch" => CmdWatch(rest),
                "subprobe" => CmdSubProbe(rest),
                _ => UnknownCommand(cmd)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ERROR] {ex.Message}");
            return 1;
        }
    }

    private static int UnknownCommand(string cmd)
    {
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            VcpProbe — DDC/CI Hardware Discovery Tool

            Commands:
              list
                  List connected monitors with EDID, resolution, Hz, and HDR status.

              probe [--monitor N] [--full] [--label TEXT] [--save PATH.json]
                  Read DDC/CI capabilities string and scan VCP codes.
                  Default scans advertised codes + standard MCCS + 0xE0..0xFF.
                  Use --full to scan every VCP code 0x00..0xFF.

              diff <before.json> <after.json>
                  Compare two probe snapshots and print every changed VCP code.

              get --monitor N --code 0xDC
                  Read a single VCP feature code.

              set --monitor N --code 0xDC --value 0x05 [--verify]
                  Write a VCP feature code and optionally read it back.

              watch [--monitor N] [--codes 10,12,14,DC,E0-FF] [--interval 1500]
                  Continuously poll selected VCP codes and log changes in real time.
            """);
    }

    private static int CmdList()
    {
        var monitors = MonitorDiscovery.EnumerateMonitors();
        if (monitors.Count == 0)
        {
            Console.WriteLine("No active monitors detected.");
            return 1;
        }

        foreach (var m in monitors)
        {
            Console.WriteLine($"[{m.Index}] {m.FriendlyName} {(m.IsPrimary ? "(PRIMARY)" : "")}");
            Console.WriteLine($"    GDI: {m.GdiDeviceName} | Physical: {m.PhysicalDescription}");
            Console.WriteLine($"    EDID: {m.EdidManufacturer}-{m.EdidProductHex} | Output: {m.OutputTechnology}");
            Console.WriteLine($"    Mode: {m.Width}x{m.Height} @ {m.RefreshRateHz}Hz | {m.BitsPerColorChannel}-bit | HDR: {(m.HdrSupported ? (m.HdrEnabled ? "ON" : "OFF (Supported)") : "Not Supported")}");
        }
        return 0;
    }

    private static int CmdProbe(string[] args)
    {
        int monIndex = GetIntArg(args, "--monitor", 0);
        bool fullScan = args.Contains("--full", StringComparer.OrdinalIgnoreCase);
        string label = GetStrArg(args, "--label", "default") ?? "default";
        string? savePath = GetStrArg(args, "--save", null);

        var monitors = MonitorDiscovery.EnumerateMonitors();
        if (monIndex < 0 || monIndex >= monitors.Count)
        {
            Console.Error.WriteLine($"Monitor index {monIndex} out of range (found {monitors.Count}).");
            return 1;
        }

        var mon = monitors[monIndex];
        Console.WriteLine($"Probing [{mon.Index}] {mon.FriendlyName} (EDID {mon.EdidManufacturer}-{mon.EdidProductHex}, {mon.Width}x{mon.Height}@{mon.RefreshRateHz}Hz, HDR={(mon.HdrEnabled ? "ON" : "OFF")})...");

        var snapshot = MonitorDiscovery.WithPhysicalMonitor(mon.HMonitor, hPhys =>
        {
            var (capOk, capStr, capErr) = MonitorDiscovery.TryGetCapabilities(hPhys);
            if (capOk)
            {
                Console.WriteLine("\n=== Capabilities String ===");
                Console.WriteLine(capStr);
            }
            else
            {
                Console.WriteLine($"\n[WARN] CapabilitiesRequestAndCapabilitiesReply failed (Win32={capErr}). Continuing with direct VCP scan...");
            }

            var advertised = CapabilitiesParser.ParseVcpBlock(capStr);
            var codesToScan = BuildScanList(advertised, fullScan);
            Console.WriteLine($"\nScanning {codesToScan.Count} VCP codes{(fullScan ? " (full 0x00..0xFF)" : " (advertised + standard + 0xE0..0xFF)")}...");

            var readings = new List<VcpReading>();
            foreach (byte code in codesToScan)
            {
                // Skip destructive / reset / power-off write-only codes during probing
                if (code is 0x04 or 0x05 or 0x06 or 0x08 or 0x0A or 0xB0)
                    continue;

                var res = MonitorDiscovery.TryGetVcp(hPhys, code, retries: 0);
                if (res.Ok)
                {
                    List<string>? advVals = advertised.TryGetValue(code, out var list) && list.Count > 0
                        ? list.Select(v => $"0x{v:X2}").ToList()
                        : null;

                    readings.Add(new VcpReading(
                        CodeHex: $"0x{code:X2}",
                        Code: code,
                        Name: CapabilitiesParser.GetMccsName(code),
                        Current: res.Current,
                        CurrentHex: $"0x{res.Current:X2}",
                        Max: res.Max,
                        MaxHex: $"0x{res.Max:X2}",
                        Type: res.Type == NativeMethods.MC_VCP_CODE_TYPE.MC_MOMENTARY ? "Momentary" : "SetParam",
                        AdvertisedValues: advVals));
                }

                Thread.Sleep(15);
            }

            return new ProbeSnapshot(DateTimeOffset.Now, label, mon, capStr, readings);
        });

        Console.WriteLine($"\n=== Readable VCP Features ({snapshot.Readings.Count}) ===");
        Console.WriteLine($"{"Code",-6} {"Cur",-12} {"Max",-12} {"Name",-32} {"Advertised Values"}");
        Console.WriteLine(new string('-', 95));
        foreach (var r in snapshot.Readings)
        {
            string curStr = $"{r.CurrentHex} ({r.Current})";
            string maxStr = $"{r.MaxHex} ({r.Max})";
            string adv = r.AdvertisedValues is { Count: > 0 } ? string.Join(" ", r.AdvertisedValues) : "";
            Console.WriteLine($"{r.CodeHex,-6} {curStr,-12} {maxStr,-12} {r.Name,-32} {adv}");
        }

        if (!string.IsNullOrWhiteSpace(savePath))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(savePath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(savePath, JsonSerializer.Serialize(snapshot, JsonOpts));
            Console.WriteLine($"\nSaved snapshot to: {Path.GetFullPath(savePath)}");
        }

        return 0;
    }

    private static List<byte> BuildScanList(Dictionary<byte, List<byte>> advertised, bool fullScan)
    {
        if (fullScan)
            return Enumerable.Range(0, 256).Select(i => (byte)i).ToList();

        var set = new SortedSet<byte>(advertised.Keys);
        byte[] standard =
        [
            0x02, 0x0B, 0x0C, 0x10, 0x12, 0x14, 0x16, 0x18, 0x1A,
            0x52, 0x60, 0x62, 0x6C, 0x6E, 0x70, 0x72, 0x86, 0x87,
            0x8A, 0x8D, 0xAC, 0xAE, 0xB2, 0xB6, 0xC0, 0xC6, 0xC8,
            0xC9, 0xCA, 0xCC, 0xD6, 0xDC, 0xDF
        ];
        foreach (var c in standard) set.Add(c);
        for (int c = 0xE0; c <= 0xFF; c++) set.Add((byte)c);
        return set.ToList();
    }

    private static int CmdDiff(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: VcpProbe diff <before.json> <after.json>");
            return 1;
        }

        var before = JsonSerializer.Deserialize<ProbeSnapshot>(File.ReadAllText(args[0]))!;
        var after = JsonSerializer.Deserialize<ProbeSnapshot>(File.ReadAllText(args[1]))!;

        Console.WriteLine($"Diff: [{before.Label}] -> [{after.Label}]");
        if (before.Monitor.HdrEnabled != after.Monitor.HdrEnabled)
            Console.WriteLine($"  HDR: {before.Monitor.HdrEnabled} -> {after.Monitor.HdrEnabled}");
        if (before.Monitor.Width != after.Monitor.Width || before.Monitor.RefreshRateHz != after.Monitor.RefreshRateHz)
            Console.WriteLine($"  Mode: {before.Monitor.Width}x{before.Monitor.Height}@{before.Monitor.RefreshRateHz}Hz -> {after.Monitor.Width}x{after.Monitor.Height}@{after.Monitor.RefreshRateHz}Hz");

        var bMap = before.Readings.ToDictionary(r => r.Code);
        var aMap = after.Readings.ToDictionary(r => r.Code);
        var allCodes = bMap.Keys.Union(aMap.Keys).OrderBy(c => c).ToList();

        int changes = 0;
        Console.WriteLine($"\n{"Code",-6} {"Name",-32} {"Before",-14} {"After",-14}");
        Console.WriteLine(new string('-', 72));
        foreach (var code in allCodes)
        {
            bMap.TryGetValue(code, out var b);
            aMap.TryGetValue(code, out var a);

            if (b is null && a is not null)
            {
                Console.WriteLine($"0x{code:X2}   {a.Name,-32} {"(unreadable)",-14} {a.CurrentHex} ({a.Current})");
                changes++;
            }
            else if (b is not null && a is null)
            {
                string bStr = $"{b.CurrentHex} ({b.Current})";
                Console.WriteLine($"0x{code:X2}   {b.Name,-32} {bStr,-14} {"(unreadable)"}");
                changes++;
            }
            else if (b is not null && a is not null && (b.Current != a.Current || b.Max != a.Max))
            {
                string bStr = $"{b.CurrentHex} ({b.Current})";
                string aStr = $"{a.CurrentHex} ({a.Current})";
                Console.WriteLine($"0x{code:X2}   {a.Name,-32} {bStr,-14} {aStr,-14}");
                changes++;
            }
        }

        if (changes == 0)
            Console.WriteLine("(No VCP changes detected)");
        else
            Console.WriteLine($"\nTotal changed VCP codes: {changes}");

        return 0;
    }

    private static int CmdGet(string[] args)
    {
        int monIndex = GetIntArg(args, "--monitor", 0);
        byte code = ParseByteHex(GetStrArg(args, "--code", null) ?? throw new ArgumentException("Missing --code"));

        var monitors = MonitorDiscovery.EnumerateMonitors();
        var mon = monitors[monIndex];

        return MonitorDiscovery.WithPhysicalMonitor(mon.HMonitor, hPhys =>
        {
            var res = MonitorDiscovery.TryGetVcp(hPhys, code, retries: 3);
            if (!res.Ok)
            {
                Console.Error.WriteLine($"Failed to read VCP 0x{code:X2} (Win32={res.Win32Error})");
                return 1;
            }
            Console.WriteLine($"[{mon.Index}] {mon.FriendlyName} | VCP 0x{code:X2} ({CapabilitiesParser.GetMccsName(code)}): Current=0x{res.Current:X2} ({res.Current}), Max=0x{res.Max:X2} ({res.Max}), Type={res.Type}");
            return 0;
        });
    }

    private static int CmdSet(string[] args)
    {
        int monIndex = GetIntArg(args, "--monitor", 0);
        byte code = ParseByteHex(GetStrArg(args, "--code", null) ?? throw new ArgumentException("Missing --code"));
        uint val = ParseUIntHexOrDec(GetStrArg(args, "--value", null) ?? throw new ArgumentException("Missing --value"));
        bool verify = args.Contains("--verify", StringComparer.OrdinalIgnoreCase);

        var monitors = MonitorDiscovery.EnumerateMonitors();
        var mon = monitors[monIndex];

        return MonitorDiscovery.WithPhysicalMonitor(mon.HMonitor, hPhys =>
        {
            var (ok, err) = MonitorDiscovery.TrySetVcp(hPhys, code, val);
            if (!ok)
            {
                Console.Error.WriteLine($"Failed to set VCP 0x{code:X2} = 0x{val:X2} ({val}) (Win32={err})");
                return 1;
            }
            Console.WriteLine($"Set [{mon.Index}] {mon.FriendlyName} | VCP 0x{code:X2} = 0x{val:X2} ({val})");

            if (verify)
            {
                Thread.Sleep(150);
                var rd = MonitorDiscovery.TryGetVcp(hPhys, code, retries: 3);
                if (rd.Ok)
                    Console.WriteLine($"Verify read-back: Current=0x{rd.Current:X2} ({rd.Current}), Max=0x{rd.Max:X2} ({rd.Max})");
                else
                    Console.WriteLine($"Verify read-back failed (Win32={rd.Win32Error})");
            }
            return 0;
        });
    }

    private static int CmdWatch(string[] args)
    {
        int monIndex = GetIntArg(args, "--monitor", 0);
        int intervalMs = GetIntArg(args, "--interval", 1500);
        string? codesArg = GetStrArg(args, "--codes", null);

        var monitors = MonitorDiscovery.EnumerateMonitors();
        var mon = monitors[monIndex];

        return MonitorDiscovery.WithPhysicalMonitor<int>(mon.HMonitor, hPhys =>
        {
            List<byte> codes;
            if (!string.IsNullOrWhiteSpace(codesArg))
            {
                codes = ParseCodeList(codesArg);
            }
            else
            {
                var (_, capStr, _) = MonitorDiscovery.TryGetCapabilities(hPhys);
                var adv = CapabilitiesParser.ParseVcpBlock(capStr);
                codes = BuildScanList(adv, fullScan: false)
                    .Where(c => c is not (0x04 or 0x05 or 0x06 or 0x08 or 0x0A or 0xB0 or 0xAC or 0xAE or 0xC0))
                    .ToList();
            }

            Console.WriteLine($"Watching {codes.Count} VCP codes on [{mon.Index}] {mon.FriendlyName} (Ctrl+C to stop)...");
            var baseline = new Dictionary<byte, uint>();
            foreach (var c in codes)
            {
                var r = MonitorDiscovery.TryGetVcp(hPhys, c, retries: 1);
                if (r.Ok) baseline[c] = r.Current;
                Thread.Sleep(20);
            }
            Console.WriteLine($"Baseline captured for {baseline.Count} readable codes. Change OSD settings now...");

            var activeCodes = baseline.Keys.OrderBy(c => c).ToList();
            while (true)
            {
                Thread.Sleep(intervalMs);
                foreach (var c in activeCodes)
                {
                    var r = MonitorDiscovery.TryGetVcp(hPhys, c, retries: 1);
                    if (r.Ok && r.Current != baseline[c])
                    {
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] VCP 0x{c:X2} ({CapabilitiesParser.GetMccsName(c)}): 0x{baseline[c]:X2} ({baseline[c]}) -> 0x{r.Current:X2} ({r.Current})");
                        baseline[c] = r.Current;
                    }
                    Thread.Sleep(15);
                }
            }
        });
    }

    private static int CmdSubProbe(string[] args)
    {
        int monIndex = GetIntArg(args, "--monitor", 0);
        var monitors = MonitorDiscovery.EnumerateMonitors();
        var mon = monitors[monIndex];

        // Lenovo 0xF7 extended sub-register query IDs from capabilities string (read-only selector)
        byte[] subIds = [0x01, 0x02, 0x0B, 0x0D, 0x15, 0x1A, 0x1D, 0x21, 0x28, 0x29, 0x2A];

        return MonitorDiscovery.WithPhysicalMonitor(mon.HMonitor, hPhys =>
        {
            Console.WriteLine($"Querying Lenovo 0xF7 sub-registers on [{mon.Index}] {mon.FriendlyName} ({mon.Width}x{mon.Height}@{mon.RefreshRateHz}Hz)...");
            foreach (byte sub in subIds)
            {
                // Format A: high byte = sub, low byte = 0x00 (common Lenovo LADM query)
                var (okA, _) = MonitorDiscovery.TrySetVcp(hPhys, 0xF7, (uint)(sub << 8));
                Thread.Sleep(60);
                var rdA = MonitorDiscovery.TryGetVcp(hPhys, 0xF7, retries: 1);

                // Format B: value = sub directly
                var (okB, _) = MonitorDiscovery.TrySetVcp(hPhys, 0xF7, sub);
                Thread.Sleep(60);
                var rdB = MonitorDiscovery.TryGetVcp(hPhys, 0xF7, retries: 1);

                string aStr = rdA.Ok ? $"0x{rdA.Current:X4} ({rdA.Current})" : "ERR";
                string bStr = rdB.Ok ? $"0x{rdB.Current:X4} ({rdB.Current})" : "ERR";
                Console.WriteLine($"  Sub 0x{sub:X2} | [<<8 ok={okA}] -> {aStr,-18} | [raw ok={okB}] -> {bStr}");
            }
            return 0;
        });
    }

    private static List<byte> ParseCodeList(string spec)
    {
        var set = new SortedSet<byte>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Contains('-'))
            {
                var bounds = part.Split('-');
                byte start = ParseByteHex(bounds[0]);
                byte end = ParseByteHex(bounds[1]);
                for (int c = start; c <= end; c++) set.Add((byte)c);
            }
            else
            {
                set.Add(ParseByteHex(part));
            }
        }
        return set.ToList();
    }

    private static byte ParseByteHex(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return byte.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static uint ParseUIntHexOrDec(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.Parse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return uint.Parse(s, CultureInfo.InvariantCulture);
    }

    private static int GetIntArg(string[] args, string flag, int defaultValue)
    {
        string? raw = GetStrArg(args, flag, null);
        return raw is null ? defaultValue : int.Parse(raw, CultureInfo.InvariantCulture);
    }

    private static string? GetStrArg(string[] args, string flag, string? defaultValue)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return defaultValue;
    }
}
