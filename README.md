<p align="center">
  <img src="docs/logo.png" alt="ModePilot Logo" width="112" />
</p>

<h1 align="center">ModePilot</h1>

> 🇹🇷 **Türkçe detaylı kullanım kılavuzu ve ayar rehberi için:** [docs/KULLANIM_KILAVUZU.md](docs/KULLANIM_KILAVUZU.md)

A lightweight, open-source, brand-agnostic Windows System Tray utility that automatically detects your active application or game and switches your **DDC/CI** monitor's hardware settings (**Game/Scenario Mode, Overdrive, Brightness, Contrast, Color Preset, Windows HDR, and Resolution/Refresh Rate**) — without requiring bloated vendor software.

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0284C7)
![Framework](https://img.shields.io/badge/.NET-10%20WPF-512BD4)
![Dependencies](https://img.shields.io/badge/External%20Dependencies-Zero-22C55E)
![License](https://img.shields.io/badge/License-MIT-blue)

---

## Why ModePilot?

- **Vendor apps are heavy or incomplete:** Lenovo LADM / Artery has no automatic per-app/per-game scenario switching; Dell/LG/ASUS apps are brand-locked and heavy.
- **Zero-polling architecture:** Uses Win32 `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`) so it sits quietly in the System Tray with virtually **0% CPU** usage.
- **Anti-Cheat & Security first:** Zero network traffic, zero third-party NuGet packages, no UAC/Admin prompt required, no DLL injection (`WINEVENT_OUTOFCONTEXT`), and destructive VCP commands (`0x04` factory reset, `0xD6` power off, etc.) are blocked from automated profiles.

---

## Key Features

| Feature | Description |
|---|---|
| **Hardware DDC/CI Control** | Switches Scenario/Game Mode, Overdrive (Response Time), Brightness, Contrast, and Color Preset directly on the monitor hardware via Win32 `Dxva2.dll`. |
| **Smart App & Game Rules** | Match by `.exe` name (comma-separated), installation folder (e.g. `Steam\steamapps\common`), or automatic fullscreen DirectX/borderless game detection. |
| **Alt-Tab Protection** | Configurable **Debounce** delay, **Alt-Tab Grace Period**, and *"Keep game mode while game is running in background"* so brief Alt-Tabs to Discord/Browser never flash your screen. |
| **Windows 11 HDR Support** | Native Windows 11 24H2+ `DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2` / `SET_HDR_STATE` (distinguishes true HDR from ACM/WCG) with legacy Windows 10/11 fallback. |
| **Resolution / Hz & Dual-Mode Auto Max Hz** | Safe `ChangeDisplaySettingsEx` (`CDS_TEST` pre-validated) mode switching, one-click **⚡ Max Hz**, and optional **Auto Max Hz + Auto DPI Scale** when switching Dual-Mode monitors (e.g. 4K@160Hz ↔ FHD@320Hz). |
| **EDID JSON Profiles + In-App Auto-Discovery** | Automatically loads `profiles/<EDID>.json` for matched monitors, falls back to standard VESA MCCS (`generic-mccs.json`), and includes a one-click **Scan Monitor & Generate Profile** tool for any brand. |
| **7 Languages (i18n) & 5 Live Themes** | Instant hot-switching without restart: `TR`, `EN`, `DE`, `FR`, `ES`, `IT`, `PT` (`locales/*.json`) and 5 themes (*Night Blue, Legion Red, Emerald, Midnight Violet, Light*). |

---

## Verified Hardware & Profiles

| Monitor | EDID | Status | Verified Controls |
|---|---|---|---|
| **Lenovo Legion 27U-10** | `LEN-67D1` | ✅ Verified on hardware | `0xF9` Game Mode (`Standart`, `FPS1`, `FPS2`, `RCG`, `RTS`, `Oyun 1`, `Oyun 2`), `0xE0` Overdrive (`Off`, `Level 1–4`), `0x10` Brightness, `0x12` Contrast, `0x14` Color Preset |
| Any DDC/CI Monitor | `*` | ℹ️ Generic MCCS fallback | `0xDC` Display Mode, `0x10` Brightness, `0x12` Contrast, `0x14` Color Preset |

> **Note on Dual-Mode (4K 160Hz ↔ FHD 320Hz) on Lenovo Legion 27U-10:**  
> Hardware EDID Dual-Mode toggling is locked to the monitor's physical OSD button by Lenovo firmware (not exposed over standard VCP, even in official LADM). However, once you press the monitor's Dual-Mode button, **ModePilot** automatically detects the display change and boosts refresh rate to **320Hz** (in FHD) or **160Hz** (in 4K) so Windows doesn't stay stuck at 144Hz, and optionally adjusts Windows DPI scaling (`100%` / `150%`).

Want to add full manufacturer-specific support for your own monitor? See [docs/ADD_MONITOR_PROFILE.md](docs/ADD_MONITOR_PROFILE.md).

---

## Project Structure

```text
ModePilot/
├── profiles/
│   ├── LEN-67D1.json                  # Verified Lenovo Legion 27U-10 profile
│   └── generic-mccs.json              # Universal VESA MCCS fallback profile
├── locales/
│   └── {tr,en,de,fr,es,it,pt}.json    # 7-language JSON i18n dictionaries
├── src/
│   ├── MonitorAutoChanger.Core/       # DDC/CI, HDR, DisplayMode, DPI, WinEventHook & RuleEngine
│   └── MonitorAutoChanger.App/        # WPF System Tray application (UI, Themes, i18n)
├── tools/
│   └── VcpProbe/                      # Standalone CLI tool to probe & diff monitor VCP codes
├── tests/
│   └── MonitorAutoChanger.Core.Tests/ # Unit tests (profile resolution, rules, debounce, safety)
└── docs/
    ├── KULLANIM_KILAVUZU.md           # Full Turkish user guide
    └── ADD_MONITOR_PROFILE.md         # Guide for adding new monitor profiles
```

---

## Build & Run

### Prerequisites
- Windows 10 or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- **DDC/CI enabled** in your monitor's OSD menu (enabled by default on most monitors)

### Commands
```powershell
# Build the entire solution (zero NuGet packages needed)
dotnet build MonitorAutoChanger.sln -c Release

# Run the unit test suite
tests\MonitorAutoChanger.Core.Tests\bin\Release\net10.0\MonitorAutoChanger.Core.Tests.exe

# Launch the System Tray application
src\MonitorAutoChanger.App\bin\Release\net10.0-windows\ModePilot.exe
```

User configuration is stored locally in `%LocalAppData%\ModePilot\config.json`.

---

## Quick Overview of Tabs

1. **⚡ Quick Control:** View live monitor state (`Game Mode`, `Overdrive`, `Brightness/Contrast`, `Foreground App`), click any mode chip to switch instantly, toggle Windows HDR, or change Resolution / **⚡ Max Hz**.
2. **🎯 Auto Rules:** Create prioritized rules by `.exe` name, folder path, or automatic fullscreen game detection. Pick running apps from a dropdown, browse for `.exe` files, or click **▶ Test Now**.
3. **⚙ Settings & VCP Test:** Configure default desktop profile, debounce & Alt-Tab protection timers, auto-start with Windows, optional Auto Max Hz & Auto DPI scaling, **Scan Monitor & Generate Profile**, and a raw VCP GET/SET diagnostic tester.
4. **📜 Activity Log:** Real-time timestamped log of foreground detections, rule matches, DDC/CI commands, and warnings.

---

## Security, Privacy & Anti-Cheat

- **Offline by design:** Zero network sockets, HTTP calls, telemetry, or auto-updaters.
- **No elevated privileges:** Runs as a standard Windows user (`HKCU\...\Run` for optional autostart).
- **Privacy-preserving:** Does not read private window titles (`GetWindowText` is not called); only inspects process executable names/paths in memory for rule matching.
- **Anti-Cheat safe:** Uses `WINEVENT_OUTOFCONTEXT` (no DLL injection into games) and `PROCESS_QUERY_LIMITED_INFORMATION` (read-only PID/path query, no `PROCESS_VM_READ`).
- **Hardware safety guard:** Automated profile loading strips destructive VCP codes (`0x04–0x0A` resets, `0xB0`, `0xD6` power off) and manual raw VCP writes prompt for confirmation on critical codes.

---

## License

This project is licensed under the [MIT License](LICENSE). Provided *as-is* without warranty.
