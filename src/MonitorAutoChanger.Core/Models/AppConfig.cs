using System.Text.Json.Serialization;

namespace MonitorAutoChanger.Core.Models;

public sealed class AppConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("debounceMs")]
    public int DebounceMs { get; set; } = 600;

    /// <summary>
    /// When Alt-Tabbing out of an active game to a non-matching desktop app,
    /// hold the game profile for this duration before reverting to desktop default.
    /// </summary>
    [JsonPropertyName("altTabGraceMs")]
    public int AltTabGraceMs { get; set; } = 12000;

    /// <summary>
    /// If true, keep the active game's profile while that game process is still alive,
    /// even if Alt-Tabbed to Discord/Browser (overrides AltTabGraceMs until game exits).
    /// </summary>
    [JsonPropertyName("keepWhileGameRunning")]
    public bool KeepWhileGameRunning { get; set; } = false;

    [JsonPropertyName("startWithWindows")]
    public bool StartWithWindows { get; set; } = false;

    [JsonPropertyName("startMinimizedToTray")]
    public bool StartMinimizedToTray { get; set; } = false;

    [JsonPropertyName("language")]
    public string Language { get; set; } = "tr";

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "NightBlue";

    /// <summary>
    /// Automatically boost refresh rate to the maximum supported Hz whenever the monitor's
    /// active display mode / Dual-Mode EDID changes (e.g. 4K->160Hz, FHD Dual-Mode->320Hz).
    /// </summary>
    [JsonPropertyName("autoBoostMaxHzOnDisplayChange")]
    public bool AutoBoostMaxHzOnDisplayChange { get; set; } = false;

    /// <summary>
    /// Opt-in: automatically adjust Windows DPI scaling when switching between 4K/UHD and FHD Dual-Mode.
    /// </summary>
    [JsonPropertyName("autoAdjustDpiOnDisplayChange")]
    public bool AutoAdjustDpiOnDisplayChange { get; set; } = false;

    [JsonPropertyName("uhdDpiScalePercent")]
    public int UhdDpiScalePercent { get; set; } = 150;

    [JsonPropertyName("fhdDpiScalePercent")]
    public int FhdDpiScalePercent { get; set; } = 100;

    [JsonPropertyName("defaultDesktopAction")]
    public DisplayAction DefaultDesktopAction { get; set; } = new()
    {
        ScenarioMode = "Standart"
    };

    /// <summary>
    /// Processes excluded from borderless-fullscreen AutoGame heuristics (browsers, media players, shells).
    /// </summary>
    [JsonPropertyName("autoGameIgnoreExes")]
    public List<string> AutoGameIgnoreExes { get; set; } =
    [
        "explorer.exe",
        "chrome.exe",
        "msedge.exe",
        "firefox.exe",
        "brave.exe",
        "opera.exe",
        "vlc.exe",
        "mpv.exe",
        "potplayermini64.exe",
        "discord.exe",
        "code.exe",
        "devenv.exe",
        "windowsterminal.exe",
        "modepilot.exe",
        "monitorautochanger.exe",
        "searchhost.exe",
        "shellexperiencehost.exe",
        "startmenuexperiencehost.exe",
        "applicationframehost.exe",
        "lockapp.exe"
    ];

    /// <summary>
    /// Folder hints that reinforce AutoGame detection for borderless fullscreen games.
    /// </summary>
    [JsonPropertyName("knownGameFolders")]
    public List<string> KnownGameFolders { get; set; } =
    [
        @"Steam\steamapps\common",
        @"Epic Games",
        @"Riot Games",
        @"XboxGames",
        @"Ubisoft Game Launcher\games",
        @"EA Games",
        @"GOG Galaxy\Games",
        @"Battle.net"
    ];

    [JsonPropertyName("rules")]
    public List<AppRule> Rules { get; set; } = CreateDefaultRules();

    public static List<AppRule> CreateDefaultRules() =>
    [
        new AppRule
        {
            Id = "fps-competitive",
            Name = "Rekabetçi FPS Oyunları",
            Enabled = true,
            MatchType = RuleMatchType.ExeName,
            Pattern = "cs2.exe, VALORANT-Win64-Shipping.exe, r5apex.exe, overwatch.exe",
            IsGameRule = true,
            Priority = 10,
            Action = new DisplayAction
            {
                ScenarioMode = "FPS1"
            }
        },
        new AppRule
        {
            Id = "auto-game-default",
            Name = "Otomatik Oyun Algılama (Tam Ekran)",
            Enabled = true,
            MatchType = RuleMatchType.AutoGame,
            Pattern = "",
            IsGameRule = true,
            Priority = 900,
            Action = new DisplayAction
            {
                ScenarioMode = "FPS1"
            }
        }
    ];
}
