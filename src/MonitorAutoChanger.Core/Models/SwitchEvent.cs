namespace MonitorAutoChanger.Core.Models;

public enum SwitchLogLevel
{
    Info,
    Success,
    Warning,
    Error
}

public sealed record SwitchEvent(
    DateTimeOffset Timestamp,
    SwitchLogLevel Level,
    string Source,
    string Message,
    string? MonitorEdid = null,
    string? ActiveRuleName = null);
