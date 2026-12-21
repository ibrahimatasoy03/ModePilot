using System.Globalization;

namespace VcpProbe;

public sealed record ParsedVcpCapability(byte Code, List<byte> SupportedValues);

internal static class CapabilitiesParser
{
    public static Dictionary<byte, List<byte>> ParseVcpBlock(string capString)
    {
        var result = new Dictionary<byte, List<byte>>();
        if (string.IsNullOrWhiteSpace(capString))
            return result;

        int vcpIdx = capString.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
        if (vcpIdx < 0)
            return result;

        int start = vcpIdx + 4;
        int depth = 1;
        int pos = start;
        while (pos < capString.Length && depth > 0)
        {
            if (capString[pos] == '(') depth++;
            else if (capString[pos] == ')') depth--;
            pos++;
        }
        if (depth != 0)
            return result;

        string inner = capString[start..(pos - 1)];
        int i = 0;
        while (i < inner.Length)
        {
            while (i < inner.Length && char.IsWhiteSpace(inner[i])) i++;
            if (i >= inner.Length) break;

            int tokenStart = i;
            while (i < inner.Length && !char.IsWhiteSpace(inner[i]) && inner[i] != '(' && inner[i] != ')')
                i++;

            string token = inner[tokenStart..i];
            if (!byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte code))
            {
                // Skip unknown token
                continue;
            }

            var values = new List<byte>();
            while (i < inner.Length && char.IsWhiteSpace(inner[i])) i++;
            if (i < inner.Length && inner[i] == '(')
            {
                i++; // consume '('
                int valStart = i;
                int vDepth = 1;
                while (i < inner.Length && vDepth > 0)
                {
                    if (inner[i] == '(') vDepth++;
                    else if (inner[i] == ')') vDepth--;
                    i++;
                }
                string valBlock = inner[valStart..(i - 1)];
                foreach (var vt in valBlock.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (byte.TryParse(vt, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte v))
                        values.Add(v);
                }
            }

            result[code] = values;
        }

        return result;
    }

    public static string GetMccsName(byte code) => code switch
    {
        0x02 => "New Control Value",
        0x04 => "Restore Factory Defaults",
        0x05 => "Restore Factory Luminance/Contrast",
        0x08 => "Restore Color Defaults",
        0x0B => "Color Temp Increment",
        0x0C => "Color Temp Request",
        0x10 => "Luminance (Brightness)",
        0x12 => "Contrast",
        0x14 => "Select Color Preset",
        0x16 => "Video Gain: Red",
        0x18 => "Video Gain: Green",
        0x1A => "Video Gain: Blue",
        0x52 => "Active Control",
        0x60 => "Input Source",
        0x62 => "Audio Speaker Volume",
        0x6C => "Video Black Level: Red",
        0x6E => "Video Black Level: Green",
        0x70 => "Video Black Level: Blue",
        0x72 => "Gamma",
        0x86 => "Display Scaling",
        0x87 => "Sharpness",
        0x8A => "Color Saturation",
        0x8D => "Audio Mute",
        0xAC => "Horizontal Frequency",
        0xAE => "Vertical Frequency",
        0xB2 => "Flat Panel Sub-Pixel Layout",
        0xB6 => "Display Technology Type",
        0xC0 => "Display Usage Time",
        0xC6 => "Application Enable Key",
        0xC8 => "Display Controller Type",
        0xC9 => "Display Firmware Level",
        0xCA => "OSD Control",
        0xCC => "OSD Language",
        0xD6 => "Power Mode",
        0xDC => "Display Mode / Scenario",
        0xDF => "VCP Version",
        >= 0xE0 => "Manufacturer Specific",
        _ => ""
    };
}
