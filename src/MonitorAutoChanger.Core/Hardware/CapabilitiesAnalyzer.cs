using System.Globalization;
using System.Text.RegularExpressions;
using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.Core.Hardware;

public sealed record DiscoveredCapabilities(
    string RawCapabilities,
    string ModelName,
    string MccsVersion,
    Dictionary<byte, List<byte>> VcpMap,
    List<string> VendorSpecificCodes);

public static class CapabilitiesAnalyzer
{
    public static DiscoveredCapabilities Parse(string rawCapabilities)
    {
        var vcpMap = new Dictionary<byte, List<byte>>();
        if (string.IsNullOrWhiteSpace(rawCapabilities))
            return new DiscoveredCapabilities("", "", "", vcpMap, []);

        string model = ExtractTopTag(rawCapabilities, "model");
        string mccs = ExtractTopTag(rawCapabilities, "mccs_ver");

        int vcpIdx = rawCapabilities.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
        if (vcpIdx >= 0)
        {
            int start = vcpIdx + 4;
            int depth = 1;
            int pos = start;
            while (pos < rawCapabilities.Length && depth > 0)
            {
                if (rawCapabilities[pos] == '(') depth++;
                else if (rawCapabilities[pos] == ')') depth--;
                pos++;
            }

            if (depth == 0)
            {
                string inner = rawCapabilities[start..(pos - 1)];
                int i = 0;
                while (i < inner.Length)
                {
                    while (i < inner.Length && char.IsWhiteSpace(inner[i])) i++;
                    if (i >= inner.Length) break;

                    int tokenStart = i;
                    while (i < inner.Length && !char.IsWhiteSpace(inner[i]) && inner[i] != '(' && inner[i] != ')')
                        i++;

                    string token = inner[tokenStart..i];
                    bool validCode = byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte code);

                    var values = new List<byte>();
                    while (i < inner.Length && char.IsWhiteSpace(inner[i])) i++;
                    if (i < inner.Length && inner[i] == '(')
                    {
                        i++;
                        int valStart = i;
                        int vDepth = 1;
                        while (i < inner.Length && vDepth > 0)
                        {
                            if (inner[i] == '(') vDepth++;
                            else if (inner[i] == ')') vDepth--;
                            i++;
                        }
                        string valBlock = inner[valStart..(i - 1)];
                        // Only parse top-level discrete values (skip deeply nested vendor tables)
                        if (!valBlock.Contains('('))
                        {
                            foreach (var vt in valBlock.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                            {
                                if (byte.TryParse(vt, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte v))
                                    values.Add(v);
                            }
                        }
                    }

                    if (validCode && !DdcMonitorController.IsBlockedAutomatedVcpCode(code))
                        vcpMap[code] = values;
                }
            }
        }

        var vendorCodes = vcpMap.Keys
            .Where(c => c >= 0xE0)
            .OrderBy(c => c)
            .Select(c => vcpMap[c].Count > 0
                ? $"0x{c:X2}({string.Join(",", vcpMap[c].Select(v => $"0x{v:X2}"))})"
                : $"0x{c:X2}")
            .ToList();

        return new DiscoveredCapabilities(rawCapabilities, model, mccs, vcpMap, vendorCodes);
    }

    public static MonitorProfile BuildProfileFromDiscovery(MonitorInfo monitor, DiscoveredCapabilities cap)
    {
        string displayName = !string.IsNullOrWhiteSpace(cap.ModelName) ? cap.ModelName : monitor.FriendlyName;
        var profile = new MonitorProfile
        {
            Id = monitor.EdidId,
            DisplayName = displayName,
            Manufacturer = monitor.EdidId.Split('-')[0],
            EdidMatch = monitor.EdidId,
            ModelContains = monitor.FriendlyName,
            VerifiedOnHardware = false,
            PostScenarioDelayMs = 250,
            CommandSpacingMs = 70,
            Notes = cap.VendorSpecificCodes.Count > 0
                ? $"Auto-discovered (MCCS {cap.MccsVersion}). Vendor VCP codes found: {string.Join(" ", cap.VendorSpecificCodes)}"
                : $"Auto-discovered (MCCS {cap.MccsVersion})."
        };

        if (cap.VcpMap.TryGetValue(0xDC, out var dcVals) && dcVals.Count > 0)
        {
            var dict = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            foreach (byte v in dcVals.Distinct())
                dict[MapStandardDisplayModeName(v)] = v;
            profile.Features.ScenarioMode = new DiscreteVcpFeature
            {
                VcpCode = "0xDC",
                Label = "Display Mode",
                Values = dict
            };
        }

        if (cap.VcpMap.ContainsKey(0x10))
            profile.Features.Brightness = new ContinuousVcpFeature { VcpCode = "0x10", Label = "Brightness", Min = 0, Max = 100 };

        if (cap.VcpMap.ContainsKey(0x12))
            profile.Features.Contrast = new ContinuousVcpFeature { VcpCode = "0x12", Label = "Contrast", Min = 0, Max = 100 };

        if (cap.VcpMap.TryGetValue(0x14, out var cpVals) && cpVals.Count > 0)
        {
            var dict = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            foreach (byte v in cpVals.Distinct())
                dict[MapStandardColorPresetName(v)] = v;
            profile.Features.ColorPreset = new DiscreteVcpFeature
            {
                VcpCode = "0x14",
                Label = "Color Preset",
                Values = dict
            };
        }

        return profile;
    }

    private static string ExtractTopTag(string cap, string tag)
    {
        var m = Regex.Match(cap, $@"{tag}\(([^()]+)\)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    private static string MapStandardDisplayModeName(byte v) => v switch
    {
        0x00 => "Standard",
        0x01 => "Productivity",
        0x02 => "Mixed",
        0x03 => "Movie",
        0x04 => "User Defined",
        0x05 => "Games",
        0x06 => "Sports",
        0x07 => "Professional",
        0x08 => "Standard (Intermediate)",
        0x09 => "Standard (Low Power)",
        0x0A => "Demonstration",
        0xF0 => "Dynamic Contrast",
        _ => $"Mode 0x{v:X2}"
    };

    private static string MapStandardColorPresetName(byte v) => v switch
    {
        0x01 => "sRGB",
        0x02 => "Display Native",
        0x03 => "4000K",
        0x04 => "5000K",
        0x05 => "6500K",
        0x06 => "7500K",
        0x07 => "8200K",
        0x08 => "9300K",
        0x09 => "10000K",
        0x0A => "11500K",
        0x0B => "User 1",
        0x0C => "User 2",
        0x0D => "User 3",
        _ => $"Preset 0x{v:X2}"
    };
}
