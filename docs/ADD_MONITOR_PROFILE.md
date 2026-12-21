# Adding a New Monitor Profile (`profiles/<EDID>.json`)

ModePilot works out-of-the-box with any DDC/CI monitor using standard VESA MCCS (`profiles/generic-mccs.json`), but many gaming monitors expose **Game Modes**, **Overdrive**, or **Dark Boost** on manufacturer-specific VCP codes (`0xE0–0xFF`).

You can create a custom profile for your monitor in **two ways**:

---

## Option A: One-Click In-App Auto-Discovery (Easiest)

1. Open **ModePilot** → **`⚙ Settings & VCP Test`** tab.
2. Click **`🔍 Scan Monitor (DDC/CI)`**.
3. Review the detected Model, EDID (e.g. `LEN-67D1`, `DEL-4123`, `GSM-5B90`), standard VCP codes, and vendor codes (`0xE0–0xFF`).
4. Click **`💾 Generate JSON Profile`** to save `profiles/<EDID>.json` and activate it immediately.

---

## Option B: Mapping Manufacturer-Specific Game/Overdrive Modes with `VcpProbe`

If your monitor uses proprietary codes (`0xE0–0xFF`) for Game Modes or Overdrive, use the included `tools/VcpProbe` CLI tool to discover the exact hex values safely:

```powershell
# 1. List monitors and get your monitor's index & EDID
tools\VcpProbe\bin\Release\net10.0\VcpProbe.exe list

# 2. Capture baseline snapshot in Standard/Default mode (make sure HDR is OFF)
tools\VcpProbe\bin\Release\net10.0\VcpProbe.exe probe --monitor 0 --label standard --save standard.json

# 3. Change ONE setting in your monitor's OSD (e.g. Game Mode -> FPS1), then capture again
tools\VcpProbe\bin\Release\net10.0\VcpProbe.exe probe --monitor 0 --label fps1 --save fps1.json

# 4. Diff the two snapshots to see the exact VCP code and value that changed!
tools\VcpProbe\bin\Release\net10.0\VcpProbe.exe diff standard.json fps1.json

# 5. (Optional) Verify programmatic switching works
tools\VcpProbe\bin\Release\net10.0\VcpProbe.exe set --monitor 0 --code 0xF9 --value 0x0A --verify
```

---

## Profile JSON Schema Example

Save your verified profile as `profiles/<EDID>.json` (for example `profiles/LEN-67D1.json`):

```json
{
  "id": "LEN-67D1",
  "displayName": "Lenovo Legion 27U-10",
  "manufacturer": "Lenovo",
  "edidMatch": "LEN-67D1",
  "modelContains": "27U-10",
  "verifiedOnHardware": true,
  "postScenarioDelayMs": 280,
  "commandSpacingMs": 70,
  "notes": "Verified on Lenovo Legion 27U-10 (MCCS 2.2).",
  "features": {
    "scenarioMode": {
      "vcpCode": "0xF9",
      "label": "Game Mode",
      "values": {
        "Standart": 10,
        "FPS1": 1,
        "FPS2": 2
      }
    },
    "overdrive": {
      "vcpCode": "0xE0",
      "label": "Overdrive",
      "values": {
        "Off": 0,
        "Level 1": 3,
        "Level 2": 4,
        "Level 3": 5,
        "Level 4": 6
      }
    },
    "brightness": { "vcpCode": "0x10", "label": "Brightness", "min": 0, "max": 100 },
    "contrast":   { "vcpCode": "0x12", "label": "Contrast",   "min": 0, "max": 100 }
  }
}
```

### Safety Rules for Community Profiles
- Never map destructive VCP codes (`0x04`, `0x05`, `0x06`, `0x08`, `0x0A`, `0xB0`, `0xD6`) — `ProfileRepository` automatically strips them for safety.
- Only set `"verifiedOnHardware": true` if you personally verified reading and writing each mapped VCP code on the physical monitor.
- Pull requests adding verified monitor profiles or new language files (`locales/<lang>.json`) are always welcome!
