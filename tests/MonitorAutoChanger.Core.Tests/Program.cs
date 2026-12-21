using MonitorAutoChanger.Core.Detection;
using MonitorAutoChanger.Core.Hardware;
using MonitorAutoChanger.Core.Models;
using MonitorAutoChanger.Core.Storage;

namespace MonitorAutoChanger.Core.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    public static async Task<int> Main()
    {
        Console.WriteLine("=== MonitorAutoChanger.Core Test Suite ===\n");

        Run("ProfileRepository resolves LEN-67D1 verified Legion 27U-10 profile", TestProfileResolution);
        Run("ProfileRepository falls back to generic-mccs for unknown monitor", TestProfileFallback);
        Run("RuleEngine matches ExeName, FolderContains, AutoGame and respects Priority", TestRuleMatching);
        Run("RuleEngine ignores browsers/media players in AutoGame detection", TestAutoGameIgnoreList);
        await RunAsync("RuleEngine debounces rapid foreground switches", TestDebounce);
        await RunAsync("RuleEngine deduplicates identical target actions", TestDeduplication);
        await RunAsync("RuleEngine Alt-Tab grace protects active running game", TestAltTabGrace);
        await RunAsync("RuleEngine KeepWhileGameRunning reverts after game exits", TestKeepWhileGameRunning);
        Run("ConfigStore saves and reloads AppConfig cleanly", TestConfigRoundTrip);
        Run("ProfileRepository strips destructive VCP codes (0x04, 0xD6) from untrusted profiles", TestDestructiveVcpSanitization);
        Run("CapabilitiesAnalyzer parses DDC/CI capabilities and builds safe profile JSON", TestCapabilitiesAnalyzer);

        Console.WriteLine($"\nResult: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestProfileResolution()
    {
        var repo = new ProfileRepository();
        var legion = MakeMonitor("LEN-67D1", "27U-10");
        var prof = repo.ResolveForMonitor(legion);

        AssertEqual("LEN-67D1", prof.Id);
        AssertTrue(prof.VerifiedOnHardware, "Expected verified hardware flag");
        AssertTrue(prof.Features.ScenarioMode!.TryParseCode(out byte smCode) && smCode == 0xF9, "Expected scenario code 0xF9");
        AssertTrue(prof.Features.ScenarioMode.TryGetValue("FPS1", out uint fps1) && fps1 == 1, "Expected FPS1=1");
        AssertTrue(prof.Features.ScenarioMode.TryGetValue("Standart", out uint std) && std == 10, "Expected Standart=10");
        AssertTrue(prof.Features.Overdrive!.TryParseCode(out byte odCode) && odCode == 0xE0, "Expected overdrive code 0xE0");
        AssertTrue(prof.Features.Overdrive.TryGetValue("Seviye 2", out uint lv2) && lv2 == 4, "Expected Seviye 2=4");
        AssertTrue(prof.Features.Overdrive.TryGetValue("Seviye 3", out uint lv3) && lv3 == 5, "Expected Seviye 3=5");
    }

    private static void TestProfileFallback()
    {
        var repo = new ProfileRepository();
        var other = MakeMonitor("DEL-4099", "Dell U2723QE");
        var prof = repo.ResolveForMonitor(other);

        AssertEqual("generic-mccs", prof.Id);
        AssertTrue(prof.Features.ScenarioMode!.TryParseCode(out byte code) && code == 0xDC, "Expected MCCS 0xDC");
    }

    private static void TestRuleMatching()
    {
        var cfg = new AppConfig
        {
            Rules =
            [
                new AppRule
                {
                    Name = "CS2 Specific",
                    Priority = 10,
                    MatchType = RuleMatchType.ExeName,
                    Pattern = "cs2.exe, valorant",
                    Action = new DisplayAction { ScenarioMode = "FPS1" }
                },
                new AppRule
                {
                    Name = "Steam Library",
                    Priority = 50,
                    MatchType = RuleMatchType.FolderContains,
                    Pattern = @"Steam\steamapps\common",
                    Action = new DisplayAction { ScenarioMode = "Oyun 1" }
                },
                new AppRule
                {
                    Name = "Auto Game",
                    Priority = 900,
                    MatchType = RuleMatchType.AutoGame,
                    Action = new DisplayAction { ScenarioMode = "FPS2" }
                }
            ]
        };

        using var engine = new RuleEngine(new FakeMonitorController(MakeMonitor("LEN-67D1", "27U-10")), new ProfileRepository(), cfg);

        var cs2 = MakeWindow("cs2.exe", @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", isD3d: true);
        var evalCs2 = engine.EvaluateWindow(cs2);
        AssertEqual("CS2 Specific", evalCs2.RuleName);
        AssertEqual("FPS1", evalCs2.TargetAction.ScenarioMode);

        var val = MakeWindow("valorant.exe", @"C:\Riot Games\VALORANT\valorant.exe");
        var evalVal = engine.EvaluateWindow(val);
        AssertEqual("CS2 Specific", evalVal.RuleName);

        var steamGame = MakeWindow("eldenring.exe", @"D:\Steam\steamapps\common\ELDEN RING\Game\eldenring.exe");
        var evalSteam = engine.EvaluateWindow(steamGame);
        AssertEqual("Steam Library", evalSteam.RuleName);
        AssertEqual("Oyun 1", evalSteam.TargetAction.ScenarioMode);

        var d3dGame = MakeWindow("customgame.exe", @"D:\MyGames\customgame.exe", isD3d: true);
        var evalAuto = engine.EvaluateWindow(d3dGame);
        AssertEqual("Auto Game", evalAuto.RuleName);
        AssertEqual("FPS2", evalAuto.TargetAction.ScenarioMode);

        var notepad = MakeWindow("notepad.exe", @"C:\Windows\System32\notepad.exe");
        var evalDesktop = engine.EvaluateWindow(notepad);
        AssertEqual("Masaüstü (Varsayılan)", evalDesktop.RuleName);
        AssertEqual("Standart", evalDesktop.TargetAction.ScenarioMode);
    }

    private static void TestAutoGameIgnoreList()
    {
        var cfg = new AppConfig();
        var chromeFs = MakeWindow("chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe", isFs: true, isD3d: true);
        AssertTrue(!RuleEngine.IsAutoGameCandidate(chromeFs, cfg), "Chrome should be ignored even in fullscreen");

        var vlcFs = MakeWindow("vlc.exe", @"C:\Program Files\VideoLAN\VLC\vlc.exe", isFs: true, isD3d: true);
        AssertTrue(!RuleEngine.IsAutoGameCandidate(vlcFs, cfg), "VLC should be ignored");

        var borderlessSteam = MakeWindow("cyberpunk2077.exe", @"E:\Steam\steamapps\common\Cyberpunk 2077\bin\x64\cyberpunk2077.exe", isFs: true, isD3d: false);
        AssertTrue(RuleEngine.IsAutoGameCandidate(borderlessSteam, cfg), "Borderless Steam game should be detected");
    }

    private static async Task TestDebounce()
    {
        var fake = new FakeMonitorController(MakeMonitor("LEN-67D1", "27U-10"));
        var cfg = new AppConfig { DebounceMs = 150, AltTabGraceMs = 0 };
        using var engine = new RuleEngine(fake, new ProfileRepository(), cfg, _ => true);

        engine.HandleForegroundChanged(MakeWindow("cs2.exe", @"D:\cs2.exe", pid: 100));
        await Task.Delay(50);
        engine.HandleForegroundChanged(MakeWindow("notepad.exe", @"C:\Windows\notepad.exe", pid: 200));
        await Task.Delay(250);

        AssertEqual(1, fake.AppliedActions.Count);
        AssertEqual("Standart", fake.AppliedActions[0].ScenarioMode);
    }

    private static async Task TestDeduplication()
    {
        var fake = new FakeMonitorController(MakeMonitor("LEN-67D1", "27U-10"));
        var cfg = new AppConfig { DebounceMs = 40, AltTabGraceMs = 0 };
        using var engine = new RuleEngine(fake, new ProfileRepository(), cfg, _ => true);

        engine.HandleForegroundChanged(MakeWindow("cs2.exe", @"D:\cs2.exe", pid: 100));
        await Task.Delay(120);
        engine.HandleForegroundChanged(MakeWindow("r5apex.exe", @"D:\r5apex.exe", pid: 101)); // Also maps to FPS1!
        await Task.Delay(120);

        AssertEqual(1, fake.AppliedActions.Count);
        AssertEqual("FPS1", fake.AppliedActions[0].ScenarioMode);
    }

    private static async Task TestAltTabGrace()
    {
        var fake = new FakeMonitorController(MakeMonitor("LEN-67D1", "27U-10"));
        var cfg = new AppConfig { DebounceMs = 40, AltTabGraceMs = 400, KeepWhileGameRunning = false };
        using var engine = new RuleEngine(fake, new ProfileRepository(), cfg, pid => pid == 100);

        // Enter game
        engine.HandleForegroundChanged(MakeWindow("cs2.exe", @"D:\cs2.exe", pid: 100));
        await Task.Delay(120);
        AssertEqual(1, fake.AppliedActions.Count);
        AssertEqual("FPS1", fake.AppliedActions[0].ScenarioMode);

        // Quick Alt-Tab to Chrome for 150ms (< 400ms grace), then back to game
        engine.HandleForegroundChanged(MakeWindow("chrome.exe", @"C:\chrome.exe", pid: 200));
        await Task.Delay(150);
        AssertEqual(1, fake.AppliedActions.Count); // Still protected!

        engine.HandleForegroundChanged(MakeWindow("cs2.exe", @"D:\cs2.exe", pid: 100));
        await Task.Delay(350);
        AssertEqual(1, fake.AppliedActions.Count); // Never reverted to desktop!
    }

    private static async Task TestKeepWhileGameRunning()
    {
        bool gameAlive = true;
        var fake = new FakeMonitorController(MakeMonitor("LEN-67D1", "27U-10"));
        var cfg = new AppConfig { DebounceMs = 40, AltTabGraceMs = 100, KeepWhileGameRunning = true };
        using var engine = new RuleEngine(fake, new ProfileRepository(), cfg, pid => pid == 100 && gameAlive);

        engine.HandleForegroundChanged(MakeWindow("cs2.exe", @"D:\cs2.exe", pid: 100));
        await Task.Delay(120);
        AssertEqual(1, fake.AppliedActions.Count);

        // Alt-Tab to Chrome while game still running -> must NOT revert
        engine.HandleForegroundChanged(MakeWindow("chrome.exe", @"C:\chrome.exe", pid: 200));
        await Task.Delay(250);
        AssertEqual(1, fake.AppliedActions.Count);

        // Game closes -> foreground event to desktop now reverts cleanly
        gameAlive = false;
        engine.HandleForegroundChanged(MakeWindow("chrome.exe", @"C:\chrome.exe", pid: 200));
        await Task.Delay(120);
        AssertEqual(2, fake.AppliedActions.Count);
        AssertEqual("Standart", fake.AppliedActions[1].ScenarioMode);
    }

    private static void TestConfigRoundTrip()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"mac_test_{Guid.NewGuid():N}.json");
        try
        {
            var store = new ConfigStore(tmp);
            var cfg = new AppConfig
            {
                DebounceMs = 750,
                AltTabGraceMs = 9000,
                KeepWhileGameRunning = true,
                DefaultDesktopAction = new DisplayAction { ScenarioMode = "Standart", Brightness = 70 }
            };
            store.Save(cfg);
            var loaded = store.Load();

            AssertEqual(750, loaded.DebounceMs);
            AssertEqual(9000, loaded.AltTabGraceMs);
            AssertTrue(loaded.KeepWhileGameRunning, "Expected KeepWhileGameRunning=true");
            AssertEqual("Standart", loaded.DefaultDesktopAction.ScenarioMode);
            AssertEqual(70, loaded.DefaultDesktopAction.Brightness);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static void TestDestructiveVcpSanitization()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"mac_prof_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            File.WriteAllText(Path.Combine(tmpDir, "EVIL-1234.json"), """
                {
                  "id": "EVIL-1234",
                  "edidMatch": "EVIL-1234",
                  "features": {
                    "scenarioMode": { "vcpCode": "0x04", "values": { "Reset": 1 } },
                    "overdrive": { "vcpCode": "0xD6", "values": { "PowerOff": 5 } },
                    "brightness": { "vcpCode": "0x10", "min": 0, "max": 100 }
                  }
                }
                """);
            var repo = new ProfileRepository(tmpDir);
            var resolved = repo.ResolveForMonitor(MakeMonitor("EVIL-1234", "Evil Monitor"));
            AssertTrue(resolved.Features.ScenarioMode is null, "0x04 (Factory Reset) must be stripped");
            AssertTrue(resolved.Features.Overdrive is null, "0xD6 (Power Mode) must be stripped");
            AssertTrue(resolved.Features.Brightness is not null, "Safe 0x10 brightness should remain");
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, recursive: true);
        }
    }

    private static void TestCapabilitiesAnalyzer()
    {
        const string sampleCap = "(prot(monitor)type(LCD)model(TestMonitor 27Q)vcp(04 10 12 14(01 05 08) DC(00 03 05) D6(01 05) E0(00 01 02) F9(01 02 0A))mccs_ver(2.2))";
        var parsed = CapabilitiesAnalyzer.Parse(sampleCap);

        AssertEqual("TestMonitor 27Q", parsed.ModelName);
        AssertEqual("2.2", parsed.MccsVersion);
        AssertTrue(!parsed.VcpMap.ContainsKey(0x04), "Destructive 0x04 must not be included");
        AssertTrue(!parsed.VcpMap.ContainsKey(0xD6), "Destructive 0xD6 must not be included");
        AssertTrue(parsed.VcpMap.ContainsKey(0xDC), "0xDC must be parsed");
        AssertTrue(parsed.VendorSpecificCodes.Any(v => v.StartsWith("0xE0")), "Vendor 0xE0 should be listed");

        var mon = MakeMonitor("TST-9999", "TestMonitor 27Q");
        var prof = CapabilitiesAnalyzer.BuildProfileFromDiscovery(mon, parsed);
        AssertEqual("TST-9999", prof.Id);
        AssertTrue(prof.Features.ScenarioMode is not null && prof.Features.ScenarioMode.Values.ContainsKey("Games"), "Standard 0xDC Games mode should be mapped");
        AssertTrue(prof.Features.Brightness is not null, "Brightness 0x10 should be mapped");
        AssertTrue(prof.Features.ColorPreset is not null && prof.Features.ColorPreset.Values.ContainsKey("sRGB"), "Color preset sRGB should be mapped");
    }

    private static MonitorInfo MakeMonitor(string edid, string name) => new(
        Index: 0, HMonitor: new IntPtr(1), GdiDeviceName: @"\\.\DISPLAY1", IsPrimary: true,
        FriendlyName: name, EdidId: edid, OutputTechnology: "DisplayPort",
        Width: 3840, Height: 2160, RefreshRateHz: 144, HdrSupported: true, HdrEnabled: false,
        ColorMode: ActiveColorMode.Sdr, AdapterLowPart: 0, AdapterHighPart: 0, SourceId: 0, TargetId: 0,
        BoundsLeft: 0, BoundsTop: 0, BoundsRight: 3840, BoundsBottom: 2160);

    private static ForegroundWindowInfo MakeWindow(string proc, string path, bool isFs = false, bool isD3d = false, uint pid = 1) => new(
        Hwnd: new IntPtr(10), ProcessId: pid, ProcessName: proc, ExecutablePath: path,
        WindowTitle: proc, MonitorHandle: new IntPtr(1), IsFullscreenWindow: isFs, IsD3DFullscreen: isD3d);

    private sealed class FakeMonitorController(MonitorInfo monitor) : IMonitorController
    {
        public List<DisplayAction> AppliedActions { get; } = [];

        public IReadOnlyList<MonitorInfo> EnumerateMonitors() => [monitor];
        public IReadOnlyList<DisplayModeOption> EnumerateDisplayModes(MonitorInfo m) => [new(3840, 2160, 160), new(1920, 1080, 320)];
        public MonitorLiveState ReadLiveState(MonitorInfo m, MonitorProfile p) => new("Standart", 10, "Seviye 2", 4, 80, 75, "6500K", false);

        public Task<ApplyActionResult> ApplyActionAsync(MonitorInfo m, MonitorProfile p, DisplayAction action, CancellationToken ct = default)
        {
            lock (AppliedActions) AppliedActions.Add(action.Clone());
            return Task.FromResult(new ApplyActionResult(true, action.ToSummary(), []));
        }

        public (bool Ok, uint Current, uint Max, int Win32Error) ReadRawVcp(MonitorInfo m, byte c) => (true, 0, 100, 0);
        public (bool Ok, int Win32Error) WriteRawVcp(MonitorInfo m, byte c, uint v) => (true, 0);
        public (bool Ok, string Capabilities, int Win32Error) ReadCapabilitiesString(MonitorInfo m) => (true, "", 0);
        public bool TrySetHdr(MonitorInfo m, bool enable, out string detail) { detail = "OK"; return true; }
        public bool TrySetDisplayMode(MonitorInfo m, uint w, uint h, uint hz, out string detail) { detail = "OK"; return true; }
        public bool TryBoostMaxRefreshRate(MonitorInfo m, out DisplayModeOption? appliedMode, out string detail) { appliedMode = new(3840, 2160, 160); detail = "OK"; return true; }
        public int? GetDpiScalePercent(MonitorInfo m) => 150;
        public bool TrySetDpiScalePercent(MonitorInfo m, int targetPercent, out string detail) { detail = "OK"; return true; }
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}\n       {ex.Message}");
        }
    }

    private static async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}\n       {ex.Message}");
        }
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    private static void AssertEqual<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected '{expected}', got '{actual}'");
    }
}
