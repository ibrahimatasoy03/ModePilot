using System.Text.Json.Serialization;

namespace MonitorAutoChanger.Core.Models;

public enum HdrAction
{
    LeaveUnchanged = 0,
    Enable = 1,
    Disable = 2
}

/// <summary>
/// Target monitor settings to apply when a rule matches (or when triggered manually).
/// Null properties are left untouched.
/// </summary>
public sealed class DisplayAction : IEquatable<DisplayAction>
{
    [JsonPropertyName("scenarioMode")]
    public string? ScenarioMode { get; set; }

    [JsonPropertyName("overdrive")]
    public string? Overdrive { get; set; }

    [JsonPropertyName("brightness")]
    public int? Brightness { get; set; }

    [JsonPropertyName("contrast")]
    public int? Contrast { get; set; }

    [JsonPropertyName("colorPreset")]
    public string? ColorPreset { get; set; }

    [JsonPropertyName("hdr")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public HdrAction Hdr { get; set; } = HdrAction.LeaveUnchanged;

    [JsonPropertyName("targetWidth")]
    public int? TargetWidth { get; set; }

    [JsonPropertyName("targetHeight")]
    public int? TargetHeight { get; set; }

    [JsonPropertyName("targetRefreshRateHz")]
    public int? TargetRefreshRateHz { get; set; }

    [JsonPropertyName("preferMaxRefreshRate")]
    public bool PreferMaxRefreshRate { get; set; }

    public bool HasDisplayModeTarget =>
        PreferMaxRefreshRate || (TargetWidth.HasValue && TargetHeight.HasValue && TargetRefreshRateHz.HasValue);

    public bool HasAnyEffect =>
        !string.IsNullOrWhiteSpace(ScenarioMode) ||
        !string.IsNullOrWhiteSpace(Overdrive) ||
        Brightness.HasValue ||
        Contrast.HasValue ||
        !string.IsNullOrWhiteSpace(ColorPreset) ||
        Hdr != HdrAction.LeaveUnchanged ||
        HasDisplayModeTarget;

    public DisplayAction Clone() => new()
    {
        ScenarioMode = ScenarioMode,
        Overdrive = Overdrive,
        Brightness = Brightness,
        Contrast = Contrast,
        ColorPreset = ColorPreset,
        Hdr = Hdr,
        TargetWidth = TargetWidth,
        TargetHeight = TargetHeight,
        TargetRefreshRateHz = TargetRefreshRateHz,
        PreferMaxRefreshRate = PreferMaxRefreshRate
    };

    public string ToSummary()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ScenarioMode)) parts.Add($"Mod: {ScenarioMode}");
        if (!string.IsNullOrWhiteSpace(Overdrive)) parts.Add($"OD: {Overdrive}");
        if (Brightness.HasValue) parts.Add($"Parlaklık: %{Brightness.Value}");
        if (Contrast.HasValue) parts.Add($"Kontrast: %{Contrast.Value}");
        if (!string.IsNullOrWhiteSpace(ColorPreset)) parts.Add($"Renk: {ColorPreset}");
        if (Hdr == HdrAction.Enable) parts.Add("HDR: Açık");
        else if (Hdr == HdrAction.Disable) parts.Add("HDR: Kapalı");
        if (TargetWidth.HasValue && TargetHeight.HasValue && TargetRefreshRateHz.HasValue)
            parts.Add($"{TargetWidth}×{TargetHeight}@{TargetRefreshRateHz}Hz");
        else if (PreferMaxRefreshRate)
            parts.Add("Max Hz");
        return parts.Count == 0 ? "(Değişiklik yok)" : string.Join(" · ", parts);
    }

    public bool Equals(DisplayAction? other)
    {
        if (other is null) return false;
        return string.Equals(ScenarioMode, other.ScenarioMode, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Overdrive, other.Overdrive, StringComparison.OrdinalIgnoreCase)
            && Brightness == other.Brightness
            && Contrast == other.Contrast
            && string.Equals(ColorPreset, other.ColorPreset, StringComparison.OrdinalIgnoreCase)
            && Hdr == other.Hdr
            && TargetWidth == other.TargetWidth
            && TargetHeight == other.TargetHeight
            && TargetRefreshRateHz == other.TargetRefreshRateHz
            && PreferMaxRefreshRate == other.PreferMaxRefreshRate;
    }

    public override bool Equals(object? obj) => Equals(obj as DisplayAction);

    public override int GetHashCode()
    {
        var hc = new HashCode();
        hc.Add(ScenarioMode?.ToLowerInvariant());
        hc.Add(Overdrive?.ToLowerInvariant());
        hc.Add(Brightness);
        hc.Add(Contrast);
        hc.Add(ColorPreset?.ToLowerInvariant());
        hc.Add(Hdr);
        hc.Add(TargetWidth);
        hc.Add(TargetHeight);
        hc.Add(TargetRefreshRateHz);
        hc.Add(PreferMaxRefreshRate);
        return hc.ToHashCode();
    }
}
