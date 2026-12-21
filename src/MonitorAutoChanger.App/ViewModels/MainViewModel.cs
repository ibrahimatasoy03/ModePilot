using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using Microsoft.Win32;
using MonitorAutoChanger.App.Services;
using MonitorAutoChanger.Core.Detection;
using MonitorAutoChanger.Core.Hardware;
using MonitorAutoChanger.Core.Models;
using MonitorAutoChanger.Core.Storage;

namespace MonitorAutoChanger.App.ViewModels;

public sealed class LogRow
{
    public string Time { get; init; } = "";
    public string Level { get; init; } = "";
    public string Source { get; init; } = "";
    public string Message { get; init; } = "";
    public string LevelColor { get; init; } = "#94A3B8";
}

public sealed class ModeOptionItem : INotifyPropertyChanged
{
    public string Name { get; }

    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }

    public ModeOptionItem(string name, bool isActive = false)
    {
        Name = name;
        _isActive = isActive;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ThemeChoiceItem : INotifyPropertyChanged
{
    public string Key { get; }
    public string LocalizationKey { get; }
    public string SwatchHex { get; }

    private string _displayName;
    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (_displayName == value) return;
            _displayName = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        }
    }

    public ThemeChoiceItem(string key, string locKey, string swatchHex, string displayName)
    {
        Key = key;
        LocalizationKey = locKey;
        SwatchHex = swatchHex;
        _displayName = displayName;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IMonitorController _controller;
    private readonly ProfileRepository _profiles;
    private readonly ConfigStore _configStore;
    private readonly RuleEngine _engine;
    private readonly ForegroundTracker _tracker;
    private readonly TrayIconService _tray;
    private AppConfig _config;
    private bool _isInitializing = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public LocalizationService Loc { get; }
    public IReadOnlyList<LanguageOption> Languages => LocalizationService.SupportedLanguages;
    public ObservableCollection<ThemeChoiceItem> ThemeChoices { get; } = [];

    public ObservableCollection<MonitorInfo> Monitors { get; } = [];
    public ObservableCollection<DisplayModeOption> AvailableDisplayModes { get; } = [];
    public ObservableCollection<string> RuleDisplayModeChoices { get; } = [];
    public ObservableCollection<ModeOptionItem> ScenarioModeItems { get; } = [];
    public ObservableCollection<ModeOptionItem> OverdriveModeItems { get; } = [];
    public ObservableCollection<string> OptionalScenarioModes { get; } = [];
    public ObservableCollection<string> OptionalOverdriveModes { get; } = [];
    public ObservableCollection<string> OptionalColorPresets { get; } = [];
    public ObservableCollection<AppRule> Rules { get; } = [];
    public ObservableCollection<string> RunningApps { get; } = [];
    public ObservableCollection<LogRow> Logs { get; } = [];

    public IReadOnlyList<RuleMatchType> MatchTypes { get; } = Enum.GetValues<RuleMatchType>();
    public IReadOnlyList<HdrAction> HdrActions { get; } = Enum.GetValues<HdrAction>();
    public IReadOnlyList<int> DpiScaleChoices { get; } = [100, 125, 150, 175, 200];

    private string UnchangedOption => Loc["UnchangedOption"];
    private string MaxHzOption => Loc["MaxHzOption"];

    private DisplayModeOption? _selectedQuickDisplayMode;
    public DisplayModeOption? SelectedQuickDisplayMode
    {
        get => _selectedQuickDisplayMode;
        set => SetField(ref _selectedQuickDisplayMode, value);
    }

    private string _editDisplayModeChoice = "";
    public string EditDisplayModeChoice
    {
        get => _editDisplayModeChoice;
        set => SetField(ref _editDisplayModeChoice, value);
    }

    private bool _autoBoostMaxHzOnDisplayChange;
    public bool AutoBoostMaxHzOnDisplayChange
    {
        get => _autoBoostMaxHzOnDisplayChange;
        set => SetField(ref _autoBoostMaxHzOnDisplayChange, value);
    }

    private bool _autoAdjustDpiOnDisplayChange;
    public bool AutoAdjustDpiOnDisplayChange
    {
        get => _autoAdjustDpiOnDisplayChange;
        set => SetField(ref _autoAdjustDpiOnDisplayChange, value);
    }

    private int _uhdDpiScalePercent = 150;
    public int UhdDpiScalePercent
    {
        get => _uhdDpiScalePercent;
        set => SetField(ref _uhdDpiScalePercent, value);
    }

    private int _fhdDpiScalePercent = 100;
    public int FhdDpiScalePercent
    {
        get => _fhdDpiScalePercent;
        set => SetField(ref _fhdDpiScalePercent, value);
    }

    private string _discoveryOutput = "";
    public string DiscoveryOutput
    {
        get => _discoveryOutput;
        set => SetField(ref _discoveryOutput, value);
    }

    private DiscoveredCapabilities? _lastDiscovery;
    private CancellationTokenSource? _displayChangeCts;

    private LanguageOption? _selectedLanguage;
    public LanguageOption? SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetField(ref _selectedLanguage, value) && value is not null)
            {
                string prevUnchanged = UnchangedOption;
                Loc.SetLanguage(value.Code);
                RefreshLocalizedDynamicBindings(prevUnchanged);
                if (!_isInitializing)
                {
                    _config.Language = value.Code;
                    PersistConfig();
                }
            }
        }
    }

    private ThemeChoiceItem? _selectedTheme;
    public ThemeChoiceItem? SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (SetField(ref _selectedTheme, value) && value is not null)
            {
                ThemeService.ApplyTheme(value.Key);
                if (!_isInitializing)
                {
                    _config.Theme = value.Key;
                    PersistConfig();
                }
            }
        }
    }

    private MonitorInfo? _selectedMonitor;
    public MonitorInfo? SelectedMonitor
    {
        get => _selectedMonitor;
        set
        {
            if (SetField(ref _selectedMonitor, value) && value is not null)
            {
                LoadProfileForMonitor(value);
                _ = RefreshLiveStateAsync();
            }
        }
    }

    private MonitorProfile _activeProfile = new();
    public MonitorProfile ActiveProfile
    {
        get => _activeProfile;
        private set
        {
            if (SetField(ref _activeProfile, value))
            {
                OnPropertyChanged(nameof(ProfileBadgeText));
                OnPropertyChanged(nameof(HasOverdrive));
                OnPropertyChanged(nameof(HasColorPreset));
            }
        }
    }

    public string ProfileBadgeText => ActiveProfile.VerifiedOnHardware
        ? Loc.Format("ProfileVerified", ActiveProfile.DisplayName, ActiveProfile.Id)
        : Loc.Format("ProfileGeneric", ActiveProfile.DisplayName);

    public bool HasOverdrive => ActiveProfile.Features.Overdrive is { Values.Count: > 0 };
    public bool HasColorPreset => ActiveProfile.Features.ColorPreset is { Values.Count: > 0 };

    // Live status properties
    private string _activeRuleText = "";
    public string ActiveRuleText { get => _activeRuleText; private set => SetField(ref _activeRuleText, value); }

    private string _foregroundAppText = "";
    public string ForegroundAppText { get => _foregroundAppText; private set => SetField(ref _foregroundAppText, value); }

    private string _liveScenarioText = "—";
    public string LiveScenarioText
    {
        get => _liveScenarioText;
        private set
        {
            if (SetField(ref _liveScenarioText, value))
                UpdateActiveModeHighlights();
        }
    }

    private string _liveOverdriveText = "—";
    public string LiveOverdriveText
    {
        get => _liveOverdriveText;
        private set
        {
            if (SetField(ref _liveOverdriveText, value))
                UpdateActiveModeHighlights();
        }
    }

    private int _quickBrightness = 80;
    public int QuickBrightness { get => _quickBrightness; set => SetField(ref _quickBrightness, value); }

    private int _quickContrast = 75;
    public int QuickContrast { get => _quickContrast; set => SetField(ref _quickContrast, value); }

    private bool _liveHdrEnabled;
    public bool LiveHdrEnabled
    {
        get => _liveHdrEnabled;
        private set
        {
            if (SetField(ref _liveHdrEnabled, value))
                OnPropertyChanged(nameof(HdrBadgeText));
        }
    }

    public string HdrBadgeText => LiveHdrEnabled ? Loc["HdrOn"] : Loc["HdrOff"];

    private bool _isPaused;
    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (SetField(ref _isPaused, value))
            {
                _engine.IsPaused = value;
                OnPropertyChanged(nameof(PauseButtonText));
                UpdateTrayStatus();
            }
        }
    }

    public string PauseButtonText => IsPaused ? Loc["ResumeBtn"] : Loc["PauseBtn"];

    // Rule editor properties
    private AppRule? _selectedRule;
    public AppRule? SelectedRule
    {
        get => _selectedRule;
        set
        {
            if (SetField(ref _selectedRule, value))
                LoadRuleIntoEditor(value);
        }
    }

    private string _editRuleName = "";
    public string EditRuleName { get => _editRuleName; set => SetField(ref _editRuleName, value); }

    private bool _editRuleEnabled = true;
    public bool EditRuleEnabled { get => _editRuleEnabled; set => SetField(ref _editRuleEnabled, value); }

    private RuleMatchType _editMatchType = RuleMatchType.ExeName;
    public RuleMatchType EditMatchType { get => _editMatchType; set => SetField(ref _editMatchType, value); }

    private string _editPattern = "";
    public string EditPattern { get => _editPattern; set => SetField(ref _editPattern, value); }

    private int _editPriority = 50;
    public int EditPriority { get => _editPriority; set => SetField(ref _editPriority, value); }

    private bool _editIsGameRule = true;
    public bool EditIsGameRule { get => _editIsGameRule; set => SetField(ref _editIsGameRule, value); }

    private string _editScenarioMode = "";
    public string EditScenarioMode { get => _editScenarioMode; set => SetField(ref _editScenarioMode, value); }

    private string _editOverdrive = "";
    public string EditOverdrive { get => _editOverdrive; set => SetField(ref _editOverdrive, value); }

    private string _editColorPreset = "";
    public string EditColorPreset { get => _editColorPreset; set => SetField(ref _editColorPreset, value); }

    private bool _editSetBrightness;
    public bool EditSetBrightness { get => _editSetBrightness; set => SetField(ref _editSetBrightness, value); }

    private int _editBrightness = 80;
    public int EditBrightness { get => _editBrightness; set => SetField(ref _editBrightness, value); }

    private HdrAction _editHdrAction = HdrAction.LeaveUnchanged;
    public HdrAction EditHdrAction { get => _editHdrAction; set => SetField(ref _editHdrAction, value); }

    private string? _selectedRunningApp;
    public string? SelectedRunningApp
    {
        get => _selectedRunningApp;
        set
        {
            if (SetField(ref _selectedRunningApp, value) && !string.IsNullOrWhiteSpace(value))
            {
                if (string.IsNullOrWhiteSpace(EditPattern))
                    EditPattern = value;
                else if (!EditPattern.Contains(value, StringComparison.OrdinalIgnoreCase))
                    EditPattern = $"{EditPattern}, {value}";
            }
        }
    }

    // Settings properties
    private string _defaultDesktopScenario = "Standart";
    public string DefaultDesktopScenario { get => _defaultDesktopScenario; set => SetField(ref _defaultDesktopScenario, value); }

    private string _defaultDesktopOverdrive = "";
    public string DefaultDesktopOverdrive { get => _defaultDesktopOverdrive; set => SetField(ref _defaultDesktopOverdrive, value); }

    private bool _defaultSetBrightness;
    public bool DefaultSetBrightness { get => _defaultSetBrightness; set => SetField(ref _defaultSetBrightness, value); }

    private int _defaultBrightness = 80;
    public int DefaultBrightness { get => _defaultBrightness; set => SetField(ref _defaultBrightness, value); }

    private HdrAction _defaultDesktopHdr = HdrAction.LeaveUnchanged;
    public HdrAction DefaultDesktopHdr { get => _defaultDesktopHdr; set => SetField(ref _defaultDesktopHdr, value); }

    private int _debounceMs = 600;
    public int DebounceMs { get => _debounceMs; set => SetField(ref _debounceMs, value); }

    private int _altTabGraceSec = 12;
    public int AltTabGraceSec { get => _altTabGraceSec; set => SetField(ref _altTabGraceSec, value); }

    private bool _keepWhileGameRunning;
    public bool KeepWhileGameRunning { get => _keepWhileGameRunning; set => SetField(ref _keepWhileGameRunning, value); }

    private bool _startWithWindows;
    public bool StartWithWindows { get => _startWithWindows; set => SetField(ref _startWithWindows, value); }

    private bool _startMinimizedToTray;
    public bool StartMinimizedToTray { get => _startMinimizedToTray; set => SetField(ref _startMinimizedToTray, value); }

    // Raw VCP diagnostic properties
    private string _diagVcpCode = "0xF9";
    public string DiagVcpCode { get => _diagVcpCode; set => SetField(ref _diagVcpCode, value); }

    private string _diagVcpValue = "0x0A";
    public string DiagVcpValue { get => _diagVcpValue; set => SetField(ref _diagVcpValue, value); }

    private string _diagOutput = "";
    public string DiagOutput { get => _diagOutput; set => SetField(ref _diagOutput, value); }

    // Commands
    public RelayCommand RefreshAllCommand { get; }
    public RelayCommand TogglePauseCommand { get; }
    public RelayCommand QuickScenarioCommand { get; }
    public RelayCommand QuickOverdriveCommand { get; }
    public RelayCommand ApplyQuickSlidersCommand { get; }
    public RelayCommand ApplyQuickDisplayModeCommand { get; }
    public RelayCommand BoostMaxHzCommand { get; }
    public RelayCommand ToggleHdrCommand { get; }
    public RelayCommand ScanMonitorCapabilitiesCommand { get; }
    public RelayCommand GenerateMonitorProfileCommand { get; }
    public RelayCommand NewRuleCommand { get; }
    public RelayCommand SaveRuleCommand { get; }
    public RelayCommand DeleteRuleCommand { get; }
    public RelayCommand TestRuleCommand { get; }
    public RelayCommand BrowseExeCommand { get; }
    public RelayCommand RefreshRunningAppsCommand { get; }
    public RelayCommand SaveSettingsCommand { get; }
    public RelayCommand DiagReadVcpCommand { get; }
    public RelayCommand DiagWriteVcpCommand { get; }
    public RelayCommand ClearLogsCommand { get; }

    public MainViewModel(TrayIconService tray, LocalizationService loc)
    {
        _tray = tray;
        Loc = loc;
        _controller = new DdcMonitorController();
        _profiles = new ProfileRepository();
        _configStore = new ConfigStore();
        _config = _configStore.Load();
        _engine = new RuleEngine(_controller, _profiles, _config);
        _tracker = new ForegroundTracker();

        // Apply persisted language & theme before populating UI collections
        Loc.SetLanguage(_config.Language);
        foreach (var t in ThemeService.AvailableThemes)
            ThemeChoices.Add(new ThemeChoiceItem(t.Key, t.LocalizationKey, t.SwatchHex, Loc[t.LocalizationKey]));

        SelectedLanguage = Languages.FirstOrDefault(l => l.Code.Equals(_config.Language, StringComparison.OrdinalIgnoreCase))
                           ?? Languages[0];
        SelectedTheme = ThemeChoices.FirstOrDefault(t => t.Key.Equals(_config.Theme, StringComparison.OrdinalIgnoreCase))
                        ?? ThemeChoices[0];

        ActiveRuleText = Loc["DesktopDefaultRule"];
        ForegroundAppText = Loc["WaitingText"];
        DiagOutput = Loc["DiagReady"];
        DiscoveryOutput = Loc["DiscoveryReady"];

        RefreshAllCommand = new RelayCommand(() => _ = RefreshMonitorsAndStateAsync());
        TogglePauseCommand = new RelayCommand(() => IsPaused = !IsPaused);
        QuickScenarioCommand = new RelayCommand(p => { if (p is string m) _ = ApplyQuickScenarioAsync(m); });
        QuickOverdriveCommand = new RelayCommand(p => { if (p is string o) _ = ApplyQuickOverdriveAsync(o); });
        ApplyQuickSlidersCommand = new RelayCommand(() => _ = ApplyQuickSlidersAsync());
        ApplyQuickDisplayModeCommand = new RelayCommand(() => _ = ApplyQuickDisplayModeAsync());
        BoostMaxHzCommand = new RelayCommand(() => _ = BoostMaxHzAsync());
        ToggleHdrCommand = new RelayCommand(() => _ = ToggleHdrAsync());
        ScanMonitorCapabilitiesCommand = new RelayCommand(() => _ = ScanMonitorCapabilitiesAsync());
        GenerateMonitorProfileCommand = new RelayCommand(GenerateMonitorProfile);
        NewRuleCommand = new RelayCommand(StartNewRule);
        SaveRuleCommand = new RelayCommand(SaveCurrentRule);
        DeleteRuleCommand = new RelayCommand(DeleteSelectedRule);
        TestRuleCommand = new RelayCommand(() => _ = TestCurrentEditorActionAsync());
        BrowseExeCommand = new RelayCommand(BrowseForExe);
        RefreshRunningAppsCommand = new RelayCommand(RefreshRunningApps);
        SaveSettingsCommand = new RelayCommand(SaveSettings);
        DiagReadVcpCommand = new RelayCommand(DiagReadVcp);
        DiagWriteVcpCommand = new RelayCommand(DiagWriteVcp);
        ClearLogsCommand = new RelayCommand(() => Logs.Clear());

        _engine.SwitchLogged += OnSwitchLogged;
        _engine.ActiveRuleChanged += (_, ruleName, _) =>
        {
            RunOnUi(() =>
            {
                ActiveRuleText = ruleName;
                UpdateTrayStatus();
                _ = RefreshLiveStateAsync();
            });
        };

        _tracker.ForegroundChanged += OnForegroundChanged;
        SystemEvents.DisplaySettingsChanged += OnSystemDisplaySettingsChanged;
        _tray.TogglePauseRequested += () => RunOnUi(() => IsPaused = !IsPaused);
        _tray.QuickScenarioRequested += mode => RunOnUi(() => _ = ApplyQuickScenarioAsync(mode));

        LoadSettingsFromConfig();
        LoadRulesFromConfig();
        RefreshRunningApps();
        _isInitializing = false;
        _ = RefreshMonitorsAndStateAsync();
    }

    public bool ShouldStartMinimized => _config.StartMinimizedToTray;

    public void StartTracking()
    {
        _tracker.Start();
        AddLog(SwitchLogLevel.Info, "System", Loc["TrackingStartedLog"]);
    }

    private void RefreshLocalizedDynamicBindings(string previousUnchanged)
    {
        foreach (var t in ThemeChoices)
            t.DisplayName = Loc[t.LocalizationKey];

        ReplaceFirstUnchanged(OptionalScenarioModes, previousUnchanged);
        ReplaceFirstUnchanged(OptionalOverdriveModes, previousUnchanged);
        ReplaceFirstUnchanged(OptionalColorPresets, previousUnchanged);
        RebuildRuleDisplayModeChoices();

        if (EditScenarioMode == previousUnchanged || string.IsNullOrEmpty(EditScenarioMode)) EditScenarioMode = UnchangedOption;
        if (EditOverdrive == previousUnchanged || string.IsNullOrEmpty(EditOverdrive)) EditOverdrive = UnchangedOption;
        if (EditColorPreset == previousUnchanged || string.IsNullOrEmpty(EditColorPreset)) EditColorPreset = UnchangedOption;
        if (EditDisplayModeChoice == previousUnchanged || string.IsNullOrEmpty(EditDisplayModeChoice)) EditDisplayModeChoice = UnchangedOption;
        if (DefaultDesktopScenario == previousUnchanged) DefaultDesktopScenario = UnchangedOption;
        if (DefaultDesktopOverdrive == previousUnchanged || string.IsNullOrEmpty(DefaultDesktopOverdrive)) DefaultDesktopOverdrive = UnchangedOption;

        OnPropertyChanged(nameof(ProfileBadgeText));
        OnPropertyChanged(nameof(HdrBadgeText));
        OnPropertyChanged(nameof(PauseButtonText));
        UpdateTrayStatus();
    }

    private void ReplaceFirstUnchanged(ObservableCollection<string> list, string prev)
    {
        if (list.Count > 0 && list[0] == prev)
            list[0] = UnchangedOption;
    }

    private void OnForegroundChanged(ForegroundWindowInfo info)
    {
        RunOnUi(() =>
        {
            string fsTag = info.IsD3DFullscreen ? " [D3D]" : (info.IsFullscreenWindow ? " [FS]" : "");
            ForegroundAppText = $"{info.ProcessName}{fsTag}";
        });
        _engine.HandleForegroundChanged(info);
    }

    private void OnSwitchLogged(SwitchEvent ev)
    {
        RunOnUi(() => AddLog(ev.Level, ev.Source, ev.Message));
    }

    private async Task RefreshMonitorsAndStateAsync()
    {
        var list = await Task.Run(() => _controller.EnumerateMonitors());
        Monitors.Clear();
        foreach (var m in list) Monitors.Add(m);

        var preferred = SelectedMonitor is not null
            ? list.FirstOrDefault(m => m.GdiDeviceName == SelectedMonitor.GdiDeviceName)
            : null;
        SelectedMonitor = preferred ?? list.FirstOrDefault(m => m.IsPrimary) ?? list.FirstOrDefault();

        if (SelectedMonitor is not null)
        {
            LoadProfileForMonitor(SelectedMonitor);
            await RefreshDisplayModesAsync(SelectedMonitor);
            await RefreshLiveStateAsync();
        }
    }

    private async Task RefreshDisplayModesAsync(MonitorInfo monitor)
    {
        var modes = await Task.Run(() => _controller.EnumerateDisplayModes(monitor));
        AvailableDisplayModes.Clear();
        foreach (var dm in modes) AvailableDisplayModes.Add(dm);

        SelectedQuickDisplayMode = AvailableDisplayModes.FirstOrDefault(m =>
            m.Width == monitor.Width && m.Height == monitor.Height && m.RefreshRateHz == monitor.RefreshRateHz)
            ?? AvailableDisplayModes.FirstOrDefault();

        RebuildRuleDisplayModeChoices();
    }

    private void RebuildRuleDisplayModeChoices()
    {
        string prev = EditDisplayModeChoice;
        RuleDisplayModeChoices.Clear();
        RuleDisplayModeChoices.Add(UnchangedOption);
        RuleDisplayModeChoices.Add(MaxHzOption);
        foreach (var dm in AvailableDisplayModes)
            RuleDisplayModeChoices.Add(dm.Label);

        if (!string.IsNullOrWhiteSpace(prev) && RuleDisplayModeChoices.Contains(prev))
            EditDisplayModeChoice = prev;
        else if (string.IsNullOrWhiteSpace(EditDisplayModeChoice))
            EditDisplayModeChoice = UnchangedOption;
    }

    private void OnSystemDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _displayChangeCts?.Cancel();
        _displayChangeCts?.Dispose();
        var cts = new CancellationTokenSource();
        _displayChangeCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                // Debounce Dual-Mode / EDID re-handshake bursts
                await Task.Delay(1200, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) return;

                if (_config.AutoBoostMaxHzOnDisplayChange || _config.AutoAdjustDpiOnDisplayChange)
                {
                    var monitors = _controller.EnumerateMonitors();
                    foreach (var m in monitors)
                    {
                        // Never touch built-in laptop panels (eDP) when unplugging external monitors
                        if (m.OutputTechnology.Equals("eDP", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (_config.AutoBoostMaxHzOnDisplayChange &&
                            _controller.TryBoostMaxRefreshRate(m, out var applied, out _) && applied is not null)
                        {
                            RunOnUi(() => AddLog(SwitchLogLevel.Success, m.FriendlyName, $"Dual-Mode / Display change → Auto Max Hz: {applied.Label}"));
                        }

                        if (_config.AutoAdjustDpiOnDisplayChange)
                        {
                            ApplyAutoDpiForMonitor(m);
                        }
                    }
                }

                RunOnUi(() => _ = RefreshMonitorsAndStateAsync());
            }
            catch (OperationCanceledException) { }
            catch { }
        }, token);
    }

    private async Task ApplyQuickDisplayModeAsync()
    {
        if (SelectedMonitor is null || SelectedQuickDisplayMode is null) return;
        var dm = SelectedQuickDisplayMode;
        var action = new DisplayAction
        {
            TargetWidth = (int)dm.Width,
            TargetHeight = (int)dm.Height,
            TargetRefreshRateHz = (int)dm.RefreshRateHz
        };
        await _engine.ApplyManualAsync(SelectedMonitor, action, dm.Label);
        await RefreshMonitorsAndStateAsync();
    }

    private async Task BoostMaxHzAsync()
    {
        if (SelectedMonitor is null) return;
        var action = new DisplayAction { PreferMaxRefreshRate = true };
        await _engine.ApplyManualAsync(SelectedMonitor, action, Loc["BoostMaxHzBtn"]);
        await RefreshMonitorsAndStateAsync();
    }

    private async Task ScanMonitorCapabilitiesAsync()
    {
        if (SelectedMonitor is null) return;
        var mon = SelectedMonitor;
        DiscoveryOutput = "Scanning DDC/CI capabilities...";

        var result = await Task.Run(() => _controller.ReadCapabilitiesString(mon));
        if (!result.Ok || string.IsNullOrWhiteSpace(result.Capabilities))
        {
            _lastDiscovery = null;
            DiscoveryOutput = $"DDC/CI capabilities read failed (Win32={result.Win32Error}). Make sure DDC/CI is enabled in monitor OSD.";
            return;
        }

        var parsed = CapabilitiesAnalyzer.Parse(result.Capabilities);
        _lastDiscovery = parsed;

        string stdCodes = string.Join(", ", parsed.VcpMap.Keys.Where(c => c < 0xE0).OrderBy(c => c).Select(c => $"0x{c:X2}"));
        string vendorCodes = parsed.VendorSpecificCodes.Count > 0 ? string.Join(" ", parsed.VendorSpecificCodes) : "(none)";
        DiscoveryOutput = $"Model: {parsed.ModelName} | EDID: {mon.EdidId} | MCCS: {parsed.MccsVersion}\nStandard VCP: {stdCodes}\nVendor VCP (0xE0-0xFF): {vendorCodes}";
        AddLog(SwitchLogLevel.Success, mon.FriendlyName, $"Capabilities scanned ({parsed.VcpMap.Count} VCP codes).");
    }

    private void GenerateMonitorProfile()
    {
        if (SelectedMonitor is null) return;
        if (_lastDiscovery is null)
        {
            _ = ScanMonitorCapabilitiesAsync();
            return;
        }

        if (ActiveProfile.VerifiedOnHardware &&
            ActiveProfile.EdidMatch.Equals(SelectedMonitor.EdidId, StringComparison.OrdinalIgnoreCase))
        {
            var confirm = System.Windows.MessageBox.Show(
                Loc.Format("ConfirmOverwriteVerifiedBody", SelectedMonitor.EdidId),
                Loc["ConfirmOverwriteVerifiedTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
                return;
        }

        var profile = CapabilitiesAnalyzer.BuildProfileFromDiscovery(SelectedMonitor, _lastDiscovery);
        string savedPath = _profiles.SaveProfile(profile);
        LoadProfileForMonitor(SelectedMonitor);
        DiscoveryOutput = $"Saved profile: {savedPath}";
        AddLog(SwitchLogLevel.Success, SelectedMonitor.FriendlyName, $"Profile generated & loaded: {profile.Id}.json");
    }

    private void LoadProfileForMonitor(MonitorInfo monitor)
    {
        var profile = _profiles.ResolveForMonitor(monitor);
        ActiveProfile = profile;
        _tray.UpdateProfileModes(profile);

        ScenarioModeItems.Clear();
        OptionalScenarioModes.Clear();
        OptionalScenarioModes.Add(UnchangedOption);
        if (profile.Features.ScenarioMode is { } sm)
        {
            foreach (var name in sm.Values.Keys)
            {
                ScenarioModeItems.Add(new ModeOptionItem(name));
                OptionalScenarioModes.Add(name);
            }
        }

        OverdriveModeItems.Clear();
        OptionalOverdriveModes.Clear();
        OptionalOverdriveModes.Add(UnchangedOption);
        if (profile.Features.Overdrive is { } od)
        {
            foreach (var name in od.Values.Keys)
            {
                OverdriveModeItems.Add(new ModeOptionItem(name));
                OptionalOverdriveModes.Add(name);
            }
        }

        OptionalColorPresets.Clear();
        OptionalColorPresets.Add(UnchangedOption);
        if (profile.Features.ColorPreset is { } cp)
        {
            foreach (var name in cp.Values.Keys)
                OptionalColorPresets.Add(name);
        }

        if (!OptionalScenarioModes.Contains(DefaultDesktopScenario) && ScenarioModeItems.Count > 0)
            DefaultDesktopScenario = ScenarioModeItems[0].Name;

        // Re-sync rule editor ComboBoxes after profile options populate
        LoadRuleIntoEditor(SelectedRule);
        UpdateActiveModeHighlights();
        UpdateTrayStatus();
    }

    private void UpdateActiveModeHighlights()
    {
        foreach (var item in ScenarioModeItems)
            item.IsActive = item.Name.Equals(LiveScenarioText, StringComparison.OrdinalIgnoreCase);

        foreach (var item in OverdriveModeItems)
            item.IsActive = item.Name.Equals(LiveOverdriveText, StringComparison.OrdinalIgnoreCase);
    }

    private async Task RefreshLiveStateAsync()
    {
        if (SelectedMonitor is null) return;
        var mon = SelectedMonitor;
        var prof = ActiveProfile;
        try
        {
            var state = await Task.Run(() => _controller.ReadLiveState(mon, prof));
            LiveScenarioText = state.ScenarioModeName ?? "—";
            LiveOverdriveText = state.OverdriveName ?? "—";
            if (state.Brightness.HasValue) QuickBrightness = (int)state.Brightness.Value;
            if (state.Contrast.HasValue) QuickContrast = (int)state.Contrast.Value;
            LiveHdrEnabled = state.HdrEnabled;
        }
        catch (Exception ex)
        {
            AddLog(SwitchLogLevel.Warning, "Monitor", $"VCP read error: {ex.Message}");
        }
    }

    private async Task ApplyQuickScenarioAsync(string modeName)
    {
        if (SelectedMonitor is null) return;
        // Optimistic highlight immediately for responsive UI feel
        LiveScenarioText = modeName;
        var action = new DisplayAction { ScenarioMode = modeName };
        await _engine.ApplyManualAsync(SelectedMonitor, action, modeName);
    }

    private async Task ApplyQuickOverdriveAsync(string odName)
    {
        if (SelectedMonitor is null) return;
        LiveOverdriveText = odName;
        var action = new DisplayAction { Overdrive = odName };
        await _engine.ApplyManualAsync(SelectedMonitor, action, $"OD: {odName}");
    }

    private async Task ApplyQuickSlidersAsync()
    {
        if (SelectedMonitor is null) return;
        var action = new DisplayAction { Brightness = QuickBrightness, Contrast = QuickContrast };
        await _engine.ApplyManualAsync(SelectedMonitor, action, $"%{QuickBrightness} / %{QuickContrast}");
    }

    private async Task ToggleHdrAsync()
    {
        if (SelectedMonitor is null) return;
        bool target = !LiveHdrEnabled;
        var action = new DisplayAction { Hdr = target ? HdrAction.Enable : HdrAction.Disable };
        await _engine.ApplyManualAsync(SelectedMonitor, action, target ? Loc["HdrOn"] : Loc["HdrOff"]);
        await RefreshLiveStateAsync();
    }

    private void LoadRulesFromConfig()
    {
        Rules.Clear();
        foreach (var r in _config.Rules.OrderBy(r => r.Priority))
            Rules.Add(r);
        SelectedRule = Rules.FirstOrDefault();
    }

    private void LoadRuleIntoEditor(AppRule? rule)
    {
        if (rule is null)
        {
            EditRuleName = "";
            EditRuleEnabled = true;
            EditMatchType = RuleMatchType.ExeName;
            EditPattern = "";
            EditPriority = 50;
            EditIsGameRule = true;
            EditScenarioMode = UnchangedOption;
            EditOverdrive = UnchangedOption;
            EditColorPreset = UnchangedOption;
            EditSetBrightness = false;
            EditBrightness = 80;
            EditHdrAction = HdrAction.LeaveUnchanged;
            EditDisplayModeChoice = UnchangedOption;
            return;
        }

        EditRuleName = rule.Name;
        EditRuleEnabled = rule.Enabled;
        EditMatchType = rule.MatchType;
        EditPattern = rule.Pattern;
        EditPriority = rule.Priority;
        EditIsGameRule = rule.IsGameRule;
        EditScenarioMode = string.IsNullOrWhiteSpace(rule.Action.ScenarioMode) ? UnchangedOption : rule.Action.ScenarioMode;
        EditOverdrive = string.IsNullOrWhiteSpace(rule.Action.Overdrive) ? UnchangedOption : rule.Action.Overdrive;
        EditColorPreset = string.IsNullOrWhiteSpace(rule.Action.ColorPreset) ? UnchangedOption : rule.Action.ColorPreset;
        EditSetBrightness = rule.Action.Brightness.HasValue;
        EditBrightness = rule.Action.Brightness ?? 80;
        EditHdrAction = rule.Action.Hdr;
        if (rule.Action.TargetWidth.HasValue && rule.Action.TargetHeight.HasValue && rule.Action.TargetRefreshRateHz.HasValue)
        {
            string label = $"{rule.Action.TargetWidth}×{rule.Action.TargetHeight} @ {rule.Action.TargetRefreshRateHz}Hz";
            if (!RuleDisplayModeChoices.Contains(label))
                RuleDisplayModeChoices.Add(label);
            EditDisplayModeChoice = label;
        }
        else if (rule.Action.PreferMaxRefreshRate)
        {
            EditDisplayModeChoice = MaxHzOption;
        }
        else
        {
            EditDisplayModeChoice = UnchangedOption;
        }
    }

    private void StartNewRule()
    {
        SelectedRule = null;
        EditRuleName = Loc["NewRuleDefaultName"];
        EditRuleEnabled = true;
        EditMatchType = RuleMatchType.ExeName;
        EditPattern = "";
        EditPriority = 50;
        EditIsGameRule = true;
        EditScenarioMode = ScenarioModeItems.FirstOrDefault(s => s.Name.Contains("FPS", StringComparison.OrdinalIgnoreCase))?.Name ?? UnchangedOption;
        EditOverdrive = UnchangedOption;
        EditColorPreset = UnchangedOption;
        EditSetBrightness = false;
        EditBrightness = 80;
        EditHdrAction = HdrAction.LeaveUnchanged;
        EditDisplayModeChoice = UnchangedOption;
    }

    private DisplayAction BuildActionFromEditor()
    {
        int? tw = null, th = null, thz = null;
        bool maxHz = false;
        if (EditDisplayModeChoice == MaxHzOption)
        {
            maxHz = true;
        }
        else if (!string.IsNullOrWhiteSpace(EditDisplayModeChoice) && EditDisplayModeChoice != UnchangedOption)
        {
            var matched = AvailableDisplayModes.FirstOrDefault(m => m.Label.Equals(EditDisplayModeChoice, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                tw = (int)matched.Width;
                th = (int)matched.Height;
                thz = (int)matched.RefreshRateHz;
            }
            else if (TryParseDisplayModeLabel(EditDisplayModeChoice, out int pw, out int ph, out int phz))
            {
                tw = pw; th = ph; thz = phz;
            }
        }

        return new DisplayAction
        {
            ScenarioMode = EditScenarioMode == UnchangedOption ? null : EditScenarioMode,
            Overdrive = EditOverdrive == UnchangedOption ? null : EditOverdrive,
            ColorPreset = EditColorPreset == UnchangedOption ? null : EditColorPreset,
            Brightness = EditSetBrightness ? Math.Clamp(EditBrightness, 0, 100) : null,
            Hdr = EditHdrAction,
            TargetWidth = tw,
            TargetHeight = th,
            TargetRefreshRateHz = thz,
            PreferMaxRefreshRate = maxHz
        };
    }

    private static bool TryParseDisplayModeLabel(string label, out int w, out int h, out int hz)
    {
        w = h = hz = 0;
        var clean = label.Replace("Hz", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
        var atParts = clean.Split('@');
        if (atParts.Length != 2) return false;
        var resParts = atParts[0].Split(['×', 'x', 'X']);
        if (resParts.Length != 2) return false;
        return int.TryParse(resParts[0], out w) && int.TryParse(resParts[1], out h) && int.TryParse(atParts[1], out hz);
    }

    private void SaveCurrentRule()
    {
        if (string.IsNullOrWhiteSpace(EditRuleName))
        {
            AddLog(SwitchLogLevel.Warning, "Rule", Loc["RuleNameEmptyLog"]);
            return;
        }

        var action = BuildActionFromEditor();
        if (!action.HasAnyEffect)
        {
            AddLog(SwitchLogLevel.Warning, "Rule", Loc["RuleActionEmptyLog"]);
            return;
        }

        if (SelectedRule is not null)
        {
            SelectedRule.Name = EditRuleName.Trim();
            SelectedRule.Enabled = EditRuleEnabled;
            SelectedRule.MatchType = EditMatchType;
            SelectedRule.Pattern = EditPattern.Trim();
            SelectedRule.Priority = EditPriority;
            SelectedRule.IsGameRule = EditIsGameRule;
            SelectedRule.Action = action;
        }
        else
        {
            var created = new AppRule
            {
                Name = EditRuleName.Trim(),
                Enabled = EditRuleEnabled,
                MatchType = EditMatchType,
                Pattern = EditPattern.Trim(),
                Priority = EditPriority,
                IsGameRule = EditIsGameRule,
                Action = action
            };
            _config.Rules.Add(created);
            SelectedRule = created;
        }

        PersistConfig();
        var keepId = SelectedRule?.Id;
        LoadRulesFromConfig();
        SelectedRule = Rules.FirstOrDefault(r => r.Id == keepId) ?? Rules.FirstOrDefault();
        AddLog(SwitchLogLevel.Success, "Rule", Loc.Format("RuleSavedLog", EditRuleName));
    }

    private void DeleteSelectedRule()
    {
        if (SelectedRule is null) return;
        var name = SelectedRule.Name;

        var confirm = System.Windows.MessageBox.Show(
            Loc.Format("ConfirmDeleteRuleBody", name),
            Loc["ConfirmDeleteRuleTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
            return;

        _config.Rules.Remove(SelectedRule);
        PersistConfig();
        LoadRulesFromConfig();
        AddLog(SwitchLogLevel.Info, "Rule", Loc.Format("RuleDeletedLog", name));
    }

    private async Task TestCurrentEditorActionAsync()
    {
        if (SelectedMonitor is null) return;
        var action = BuildActionFromEditor();
        if (!action.HasAnyEffect) return;
        await _engine.ApplyManualAsync(SelectedMonitor, action, $"Test: {EditRuleName}");
    }

    private void BrowseForExe()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc["BrowseExeTitle"],
            Filter = Loc["BrowseExeFilter"]
        };
        if (dlg.ShowDialog() == true)
        {
            var fileName = System.IO.Path.GetFileName(dlg.FileName);
            EditMatchType = RuleMatchType.ExeName;
            EditPattern = fileName;
            if (string.IsNullOrWhiteSpace(EditRuleName) || EditRuleName == Loc["NewRuleDefaultName"])
                EditRuleName = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
        }
    }

    private void RefreshRunningApps()
    {
        RunningApps.Clear();
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.ProcessName))
                    names.Add(p.ProcessName + ".exe");
            }
            catch
            {
                // Protected system process
            }
            finally
            {
                p.Dispose();
            }
        }
        foreach (var n in names) RunningApps.Add(n);
    }

    private void LoadSettingsFromConfig()
    {
        DefaultDesktopScenario = string.IsNullOrWhiteSpace(_config.DefaultDesktopAction.ScenarioMode)
            ? UnchangedOption
            : _config.DefaultDesktopAction.ScenarioMode;
        DefaultDesktopOverdrive = string.IsNullOrWhiteSpace(_config.DefaultDesktopAction.Overdrive)
            ? UnchangedOption
            : _config.DefaultDesktopAction.Overdrive;
        DefaultSetBrightness = _config.DefaultDesktopAction.Brightness.HasValue;
        DefaultBrightness = _config.DefaultDesktopAction.Brightness ?? 80;
        DefaultDesktopHdr = _config.DefaultDesktopAction.Hdr;
        DebounceMs = _config.DebounceMs;
        AltTabGraceSec = Math.Max(0, _config.AltTabGraceMs / 1000);
        KeepWhileGameRunning = _config.KeepWhileGameRunning;
        StartWithWindows = AutoStartService.IsEnabled() || _config.StartWithWindows;
        StartMinimizedToTray = _config.StartMinimizedToTray;
        AutoBoostMaxHzOnDisplayChange = _config.AutoBoostMaxHzOnDisplayChange;
        AutoAdjustDpiOnDisplayChange = _config.AutoAdjustDpiOnDisplayChange;
        UhdDpiScalePercent = _config.UhdDpiScalePercent;
        FhdDpiScalePercent = _config.FhdDpiScalePercent;
    }

    private void SaveSettings()
    {
        _config.DefaultDesktopAction = new DisplayAction
        {
            ScenarioMode = DefaultDesktopScenario == UnchangedOption ? null : DefaultDesktopScenario,
            Overdrive = DefaultDesktopOverdrive == UnchangedOption ? null : DefaultDesktopOverdrive,
            Brightness = DefaultSetBrightness ? Math.Clamp(DefaultBrightness, 0, 100) : null,
            Hdr = DefaultDesktopHdr
        };
        _config.DebounceMs = Math.Clamp(DebounceMs, 0, 10000);
        _config.AltTabGraceMs = Math.Clamp(AltTabGraceSec, 0, 300) * 1000;
        _config.KeepWhileGameRunning = KeepWhileGameRunning;
        _config.StartWithWindows = StartWithWindows;
        _config.StartMinimizedToTray = StartMinimizedToTray;
        _config.AutoBoostMaxHzOnDisplayChange = AutoBoostMaxHzOnDisplayChange;
        _config.AutoAdjustDpiOnDisplayChange = AutoAdjustDpiOnDisplayChange;
        _config.UhdDpiScalePercent = UhdDpiScalePercent;
        _config.FhdDpiScalePercent = FhdDpiScalePercent;

        AutoStartService.SetEnabled(StartWithWindows);
        PersistConfig();
        AddLog(SwitchLogLevel.Success, "Settings", Loc["SettingsSavedLog"]);

        if (AutoAdjustDpiOnDisplayChange && SelectedMonitor is not null)
        {
            var mon = SelectedMonitor;
            _ = Task.Run(() => ApplyAutoDpiForMonitor(mon));
        }
    }

    private void ApplyAutoDpiForMonitor(MonitorInfo m)
    {
        int? targetDpi = m.Width >= 3000 ? _config.UhdDpiScalePercent
                       : m.Width <= 1920 ? _config.FhdDpiScalePercent
                       : null;
        if (!targetDpi.HasValue) return;

        int? current = _controller.GetDpiScalePercent(m);
        if (current == targetDpi.Value) return;

        if (_controller.TrySetDpiScalePercent(m, targetDpi.Value, out var detail))
            RunOnUi(() => AddLog(SwitchLogLevel.Success, m.FriendlyName, $"Auto DPI ({m.Width}×{m.Height}): {detail}"));
        else
            RunOnUi(() => AddLog(SwitchLogLevel.Warning, m.FriendlyName, $"Auto DPI: {detail}"));
    }

    private void PersistConfig()
    {
        _configStore.Save(_config);
        _engine.UpdateConfig(_config);
    }

    private void DiagReadVcp()
    {
        if (SelectedMonitor is null) return;
        if (!TryParseHexByte(DiagVcpCode, out byte code))
        {
            DiagOutput = "Invalid VCP hex code (e.g. 0xF9)";
            return;
        }
        var res = _controller.ReadRawVcp(SelectedMonitor, code);
        DiagOutput = res.Ok
            ? $"OK — VCP 0x{code:X2}: Current = 0x{res.Current:X2} ({res.Current}), Max = 0x{res.Max:X2} ({res.Max})"
            : $"ERROR — VCP 0x{code:X2} read failed (Win32={res.Win32Error})";
    }

    private void DiagWriteVcp()
    {
        if (SelectedMonitor is null) return;
        if (!TryParseHexByte(DiagVcpCode, out byte code) || !TryParseHexOrDecUInt(DiagVcpValue, out uint val))
        {
            DiagOutput = "Invalid VCP code or value (e.g. 0xF9 / 0x0A)";
            return;
        }

        if (DdcMonitorController.IsDangerousManualVcpCode(code))
        {
            var confirm = System.Windows.MessageBox.Show(
                Loc.Format("ConfirmVcpBody", $"{code:X2}"),
                Loc["ConfirmVcpTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                DiagOutput = $"CANCELLED — VCP 0x{code:X2}";
                return;
            }
        }

        var res = _controller.WriteRawVcp(SelectedMonitor, code, val);
        DiagOutput = res.Ok
            ? $"WRITTEN — VCP 0x{code:X2} = 0x{val:X2} ({val})"
            : $"ERROR — VCP 0x{code:X2} write failed (Win32={res.Win32Error})";
        if (res.Ok)
            _ = RefreshLiveStateAsync();
    }

    private static bool TryParseHexByte(string s, out byte val)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val);
    }

    private static bool TryParseHexOrDecUInt(string s, out uint val)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val);
        return uint.TryParse(s, CultureInfo.InvariantCulture, out val);
    }

    private void UpdateTrayStatus()
    {
        _tray.UpdateStatus(SelectedMonitor?.FriendlyName ?? "Monitor", ActiveRuleText, IsPaused);
    }

    private void AddLog(SwitchLogLevel level, string source, string msg)
    {
        string color = level switch
        {
            SwitchLogLevel.Success => "#22C55E",
            SwitchLogLevel.Warning => "#F59E0B",
            SwitchLogLevel.Error => "#EF4444",
            _ => "#38BDF8"
        };

        Logs.Insert(0, new LogRow
        {
            Time = DateTime.Now.ToString("HH:mm:ss"),
            Level = level.ToString().ToUpperInvariant(),
            Source = source,
            Message = msg,
            LevelColor = color
        });

        while (Logs.Count > 250)
            Logs.RemoveAt(Logs.Count - 1);
    }

    private static void RunOnUi(Action action)
    {
        var disp = System.Windows.Application.Current?.Dispatcher;
        if (disp is null || disp.CheckAccess())
            action();
        else
            disp.BeginInvoke(action);
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnSystemDisplaySettingsChanged;
        _displayChangeCts?.Cancel();
        _displayChangeCts?.Dispose();
        _tracker.Dispose();
        _engine.Dispose();
    }
}
