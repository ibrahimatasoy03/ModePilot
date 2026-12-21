using System.Globalization;
using System.Text.Json.Serialization;

namespace MonitorAutoChanger.Core.Models;

public sealed class MonitorProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "generic-mccs";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Generic DDC/CI Monitor";

    [JsonPropertyName("manufacturer")]
    public string Manufacturer { get; set; } = "Generic";

    [JsonPropertyName("edidMatch")]
    public string EdidMatch { get; set; } = "*";

    [JsonPropertyName("modelContains")]
    public string ModelContains { get; set; } = "";

    [JsonPropertyName("verifiedOnHardware")]
    public bool VerifiedOnHardware { get; set; }

    [JsonPropertyName("postScenarioDelayMs")]
    public int PostScenarioDelayMs { get; set; } = 280;

    [JsonPropertyName("commandSpacingMs")]
    public int CommandSpacingMs { get; set; } = 70;

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("features")]
    public MonitorFeatureSet Features { get; set; } = new();
}

public sealed class MonitorFeatureSet
{
    [JsonPropertyName("scenarioMode")]
    public DiscreteVcpFeature? ScenarioMode { get; set; }

    [JsonPropertyName("overdrive")]
    public DiscreteVcpFeature? Overdrive { get; set; }

    [JsonPropertyName("brightness")]
    public ContinuousVcpFeature? Brightness { get; set; }

    [JsonPropertyName("contrast")]
    public ContinuousVcpFeature? Contrast { get; set; }

    [JsonPropertyName("colorPreset")]
    public DiscreteVcpFeature? ColorPreset { get; set; }
}

public sealed class DiscreteVcpFeature
{
    [JsonPropertyName("vcpCode")]
    public string VcpCode { get; set; } = "";

    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    [JsonPropertyName("values")]
    public Dictionary<string, uint> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool TryParseCode(out byte code) => TryParseHexByte(VcpCode, out code);

    public string? FindNameForValue(uint value)
    {
        foreach (var kv in Values)
        {
            if (kv.Value == value)
                return kv.Key;
        }
        return null;
    }

    public bool TryGetValue(string? name, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;
        foreach (var kv in Values)
        {
            if (kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }

        // Cross-locale convenience fallback for Standart <-> Standard
        string? alias = name.Equals("Standart", StringComparison.OrdinalIgnoreCase) ? "Standard"
                      : name.Equals("Standard", StringComparison.OrdinalIgnoreCase) ? "Standart"
                      : null;
        if (alias is not null)
        {
            foreach (var kv in Values)
            {
                if (kv.Key.Equals(alias, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
        }
        return false;
    }

    internal static bool TryParseHexByte(string hex, out byte code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var s = hex.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code);
    }
}

public sealed class ContinuousVcpFeature
{
    [JsonPropertyName("vcpCode")]
    public string VcpCode { get; set; } = "";

    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    [JsonPropertyName("min")]
    public uint Min { get; set; } = 0;

    [JsonPropertyName("max")]
    public uint Max { get; set; } = 100;

    public bool TryParseCode(out byte code) => DiscreteVcpFeature.TryParseHexByte(VcpCode, out code);
}
