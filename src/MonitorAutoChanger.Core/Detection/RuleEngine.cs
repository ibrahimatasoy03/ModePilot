using MonitorAutoChanger.Core.Hardware;
using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.Core.Detection;

public sealed record RuleEvaluation(
    AppRule? MatchedRule,
    string RuleName,
    DisplayAction TargetAction,
    bool IsGameContext,
    string Reason);

/// <summary>
/// Evaluates foreground windows against configured rules with debounce, Alt-Tab grace protection,
/// background game persistence, and redundant DDC/CI command deduplication.
/// </summary>
public sealed class RuleEngine : IDisposable
{
    private readonly IMonitorController _controller;
    private readonly ProfileRepository _profiles;
    private readonly Func<uint, bool> _isProcessAlive;
    private readonly object _sync = new();

    private AppConfig _config;
    private bool _isPaused;
    private bool _disposed;

    // Track state per GDI monitor device (e.g. \\.\DISPLAY1)
    private readonly Dictionary<string, MonitorRuntimeState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _gameWatchTimer;

    public event Action<SwitchEvent>? SwitchLogged;
    public event Action<string, string, DisplayAction>? ActiveRuleChanged; // gdiDevice, ruleName, action

    private sealed class MonitorRuntimeState
    {
        public DisplayAction? LastAppliedAction;
        public string ActiveRuleName = "Masaüstü (Varsayılan)";
        public bool ActiveIsGame;
        public uint ActiveGamePid;
        public CancellationTokenSource? PendingSwitchCts;
    }

    public RuleEngine(
        IMonitorController controller,
        ProfileRepository profiles,
        AppConfig config,
        Func<uint, bool>? isProcessAlive = null)
    {
        _controller = controller;
        _profiles = profiles;
        _config = config;
        _isProcessAlive = isProcessAlive ?? ForegroundTracker.IsProcessAlive;

        // Lightweight check every 2.5s ONLY to revert when a persisted background game exits
        _gameWatchTimer = new Timer(_ => CheckExitedGames(), null, Timeout.Infinite, Timeout.Infinite);
        _gameWatchTimer.Change(2500, 2500);
    }

    public bool IsPaused
    {
        get { lock (_sync) return _isPaused; }
        set
        {
            lock (_sync) _isPaused = value;
            Emit(SwitchLogLevel.Info, "Motor", value ? "Otomatik geçiş duraklatıldı." : "Otomatik geçiş devam ediyor.");
        }
    }

    public void UpdateConfig(AppConfig newConfig)
    {
        lock (_sync)
        {
            _config = newConfig;
        }
    }

    public RuleEvaluation EvaluateWindow(ForegroundWindowInfo window)
    {
        AppConfig cfg;
        lock (_sync) cfg = _config;

        bool isDetectedGame = IsAutoGameCandidate(window, cfg);

        var orderedRules = cfg.Rules
            .Where(r => r.Enabled)
            .OrderBy(r => r.Priority)
            .ToList();

        foreach (var rule in orderedRules)
        {
            if (MatchesRule(rule, window, isDetectedGame))
            {
                string reason = rule.MatchType switch
                {
                    RuleMatchType.ExeName => $"Uygulama eşleşti: {window.ProcessName}",
                    RuleMatchType.FolderContains => $"Klasör eşleşti: {window.ProcessName}",
                    RuleMatchType.AutoGame => window.IsD3DFullscreen
                        ? $"Tam ekran DirectX/Oyun algılandı: {window.ProcessName}"
                        : $"Kenarlıksız tam ekran oyun algılandı: {window.ProcessName}",
                    _ => window.ProcessName
                };
                return new RuleEvaluation(rule, rule.Name, rule.Action.Clone(), rule.IsGameRule, reason);
            }
        }

        return new RuleEvaluation(
            MatchedRule: null,
            RuleName: "Masaüstü (Varsayılan)",
            TargetAction: cfg.DefaultDesktopAction.Clone(),
            IsGameContext: false,
            Reason: $"Ön plan: {window.ProcessName}");
    }

    public void HandleForegroundChanged(ForegroundWindowInfo window)
    {
        AppConfig cfg;
        bool paused;
        lock (_sync)
        {
            cfg = _config;
            paused = _isPaused;
        }

        if (paused || !cfg.Enabled)
            return;

        var monitors = _controller.EnumerateMonitors();
        if (monitors.Count == 0) return;

        var monitor = monitors.FirstOrDefault(m => m.HMonitor == window.MonitorHandle)
                      ?? monitors.FirstOrDefault(m => m.IsPrimary)
                      ?? monitors[0];

        var eval = EvaluateWindow(window);
        ScheduleTransition(monitor, eval, window.ProcessId, cfg);
    }

    public async Task<ApplyActionResult> ApplyManualAsync(MonitorInfo monitor, DisplayAction action, string label, CancellationToken ct = default)
    {
        CancelPendingForMonitor(monitor.GdiDeviceName);
        var profile = _profiles.ResolveForMonitor(monitor);

        Emit(SwitchLogLevel.Info, "Manuel", $"{monitor.FriendlyName}: {label} uygulanıyor ({action.ToSummary()})...", monitor.EdidId, label);
        var result = await _controller.ApplyActionAsync(monitor, profile, action, ct).ConfigureAwait(false);

        lock (_sync)
        {
            var st = GetOrCreateState(monitor.GdiDeviceName);
            if (result.Success)
            {
                st.LastAppliedAction = action.Clone();
                st.ActiveRuleName = label;
                st.ActiveIsGame = false;
                st.ActiveGamePid = 0;
            }
        }

        LogApplyResult(monitor, label, result);
        if (result.Success)
            ActiveRuleChanged?.Invoke(monitor.GdiDeviceName, label, action);

        return result;
    }

    private void ScheduleTransition(MonitorInfo monitor, RuleEvaluation eval, uint pid, AppConfig cfg)
    {
        int delayMs = Math.Clamp(cfg.DebounceMs, 0, 10000);
        CancellationTokenSource cts;

        lock (_sync)
        {
            var st = GetOrCreateState(monitor.GdiDeviceName);

            // Alt-Tab / background game protection when leaving a game for desktop default
            if (!eval.IsGameContext && st.ActiveIsGame && st.ActiveGamePid != 0 && _isProcessAlive(st.ActiveGamePid))
            {
                if (cfg.KeepWhileGameRunning)
                {
                    // Game is still running in the background — do NOT revert to desktop yet
                    st.PendingSwitchCts?.Cancel();
                    st.PendingSwitchCts?.Dispose();
                    st.PendingSwitchCts = null;
                    return;
                }

                if (cfg.AltTabGraceMs > delayMs)
                    delayMs = cfg.AltTabGraceMs;
            }

            // If we are already at the exact same target action & rule, cancel any pending revert and skip!
            if (st.LastAppliedAction is not null && st.LastAppliedAction.Equals(eval.TargetAction))
            {
                st.PendingSwitchCts?.Cancel();
                st.PendingSwitchCts?.Dispose();
                st.PendingSwitchCts = null;
                if (eval.IsGameContext && pid != 0)
                {
                    st.ActiveIsGame = true;
                    st.ActiveGamePid = pid;
                    st.ActiveRuleName = eval.RuleName;
                }
                return;
            }

            st.PendingSwitchCts?.Cancel();
            st.PendingSwitchCts?.Dispose();
            cts = new CancellationTokenSource();
            st.PendingSwitchCts = cts;
        }

        var token = cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                if (delayMs > 0)
                    await Task.Delay(delayMs, token).ConfigureAwait(false);

                if (token.IsCancellationRequested) return;

                var profile = _profiles.ResolveForMonitor(monitor);
                Emit(SwitchLogLevel.Info, "Kural", $"{eval.Reason} → [{eval.RuleName}] ({eval.TargetAction.ToSummary()})", monitor.EdidId, eval.RuleName);

                var res = await _controller.ApplyActionAsync(monitor, profile, eval.TargetAction, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) return;

                lock (_sync)
                {
                    var st = GetOrCreateState(monitor.GdiDeviceName);
                    if (res.Success)
                    {
                        st.LastAppliedAction = eval.TargetAction.Clone();
                        st.ActiveRuleName = eval.RuleName;
                        st.ActiveIsGame = eval.IsGameContext;
                        st.ActiveGamePid = eval.IsGameContext ? pid : 0;
                    }
                }

                LogApplyResult(monitor, eval.RuleName, res);
                if (res.Success)
                    ActiveRuleChanged?.Invoke(monitor.GdiDeviceName, eval.RuleName, eval.TargetAction);
            }
            catch (OperationCanceledException)
            {
                // Debounced / superseded by newer foreground window
            }
            catch (Exception ex)
            {
                Emit(SwitchLogLevel.Error, "Kural", $"Geçiş hatası: {ex.Message}", monitor.EdidId, eval.RuleName);
            }
        }, token);
    }

    private void CheckExitedGames()
    {
        if (_disposed) return;

        List<(string Gdi, uint Pid)> exited = [];
        AppConfig cfg;
        bool paused;

        lock (_sync)
        {
            cfg = _config;
            paused = _isPaused;
            if (paused || !cfg.Enabled) return;

            foreach (var kv in _states)
            {
                if (kv.Value.ActiveIsGame && kv.Value.ActiveGamePid != 0 && !_isProcessAlive(kv.Value.ActiveGamePid))
                {
                    exited.Add((kv.Key, kv.Value.ActiveGamePid));
                }
            }
        }

        if (exited.Count == 0) return;

        var monitors = _controller.EnumerateMonitors();
        foreach (var (gdi, _) in exited)
        {
            var mon = monitors.FirstOrDefault(m => m.GdiDeviceName.Equals(gdi, StringComparison.OrdinalIgnoreCase));
            if (mon is null) continue;

            var eval = new RuleEvaluation(
                MatchedRule: null,
                RuleName: "Masaüstü (Varsayılan)",
                TargetAction: cfg.DefaultDesktopAction.Clone(),
                IsGameContext: false,
                Reason: "Oyun kapandı — masaüstü profiline dönülüyor");

            ScheduleTransition(mon, eval, 0, cfg);
        }
    }

    private void CancelPendingForMonitor(string gdiDevice)
    {
        lock (_sync)
        {
            if (_states.TryGetValue(gdiDevice, out var st))
            {
                st.PendingSwitchCts?.Cancel();
                st.PendingSwitchCts?.Dispose();
                st.PendingSwitchCts = null;
            }
        }
    }

    private MonitorRuntimeState GetOrCreateState(string gdiDevice)
    {
        if (!_states.TryGetValue(gdiDevice, out var st))
        {
            st = new MonitorRuntimeState();
            _states[gdiDevice] = st;
        }
        return st;
    }

    private void LogApplyResult(MonitorInfo monitor, string ruleName, ApplyActionResult res)
    {
        if (res.Success)
        {
            Emit(SwitchLogLevel.Success, monitor.FriendlyName, $"{ruleName} uygulandı: {res.Summary}", monitor.EdidId, ruleName);
        }
        else
        {
            Emit(SwitchLogLevel.Error, monitor.FriendlyName, $"{ruleName} başarısız: {res.Error ?? res.Summary}", monitor.EdidId, ruleName);
        }

        foreach (var w in res.Warnings)
            Emit(SwitchLogLevel.Warning, monitor.FriendlyName, w, monitor.EdidId, ruleName);
    }

    private void Emit(SwitchLogLevel level, string source, string msg, string? edid = null, string? rule = null)
    {
        SwitchLogged?.Invoke(new SwitchEvent(DateTimeOffset.Now, level, source, msg, edid, rule));
    }

    public static bool MatchesRule(AppRule rule, ForegroundWindowInfo window, bool isDetectedGame)
    {
        return rule.MatchType switch
        {
            RuleMatchType.ExeName => MatchesExePattern(rule.Pattern, window.ProcessName),
            RuleMatchType.FolderContains => MatchesFolderPattern(rule.Pattern, window.ExecutablePath),
            RuleMatchType.AutoGame => isDetectedGame,
            _ => false
        };
    }

    private static bool MatchesExePattern(string pattern, string processName)
    {
        if (string.IsNullOrWhiteSpace(pattern) || string.IsNullOrWhiteSpace(processName))
            return false;

        foreach (var raw in pattern.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (processName.Equals(raw, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                processName.Equals(raw + ".exe", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool MatchesFolderPattern(string pattern, string exePath)
    {
        if (string.IsNullOrWhiteSpace(pattern) || string.IsNullOrWhiteSpace(exePath))
            return false;

        foreach (var raw in pattern.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (exePath.Contains(raw, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static bool IsAutoGameCandidate(ForegroundWindowInfo window, AppConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(window.ProcessName))
            return false;

        // Always respect explicit ignore list (browsers, media players, shell, IDEs)
        if (cfg.AutoGameIgnoreExes.Any(ex => ex.Equals(window.ProcessName, StringComparison.OrdinalIgnoreCase)))
            return false;

        // Strongest signal: Windows reports exclusive D3D fullscreen
        if (window.IsD3DFullscreen)
            return true;

        // Secondary signal: Borderless fullscreen window located in a known game library folder
        if (window.IsFullscreenWindow && !string.IsNullOrWhiteSpace(window.ExecutablePath))
        {
            if (cfg.KnownGameFolders.Any(folder =>
                window.ExecutablePath.Contains(folder, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gameWatchTimer.Dispose();
        lock (_sync)
        {
            foreach (var st in _states.Values)
            {
                st.PendingSwitchCts?.Cancel();
                st.PendingSwitchCts?.Dispose();
            }
            _states.Clear();
        }
    }
}
