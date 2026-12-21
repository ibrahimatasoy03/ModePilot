using System.Text.Json.Serialization;

namespace MonitorAutoChanger.Core.Models;

public enum RuleMatchType
{
    ExeName = 0,
    FolderContains = 1,
    AutoGame = 2
}

public sealed class AppRule
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("matchType")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public RuleMatchType MatchType { get; set; } = RuleMatchType.ExeName;

    /// <summary>
    /// For ExeName: e.g. "cs2.exe" or "VALORANT-Win64-Shipping.exe" (comma-separated supported).
    /// For FolderContains: e.g. "Steam\steamapps\common" or "Riot Games".
    /// For AutoGame: unused (matches any detected fullscreen/D3D game).
    /// </summary>
    [JsonPropertyName("pattern")]
    public string Pattern { get; set; } = "";

    [JsonPropertyName("isGameRule")]
    public bool IsGameRule { get; set; } = true;

    [JsonPropertyName("priority")]
    public int Priority { get; set; } = 100;

    [JsonPropertyName("action")]
    public DisplayAction Action { get; set; } = new();

    public AppRule Clone() => new()
    {
        Id = Id,
        Name = Name,
        Enabled = Enabled,
        MatchType = MatchType,
        Pattern = Pattern,
        IsGameRule = IsGameRule,
        Priority = Priority,
        Action = Action.Clone()
    };
}
