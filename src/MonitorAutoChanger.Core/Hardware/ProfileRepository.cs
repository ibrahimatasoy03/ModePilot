using System.Text.Json;
using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.Core.Hardware;

public sealed class ProfileRepository
{
    private readonly List<MonitorProfile> _profiles = [];
    private MonitorProfile _fallback = new();

    public string ProfilesDirectory { get; private set; } = "";
    public IReadOnlyList<MonitorProfile> Profiles => _profiles;

    public ProfileRepository(string? profilesDirectory = null)
    {
        var dir = profilesDirectory ?? Path.Combine(AppContext.BaseDirectory, "profiles");
        LoadFromDirectory(dir);
    }

    public void LoadFromDirectory(string directory)
    {
        ProfilesDirectory = directory;
        _profiles.Clear();
        _fallback = CreateBuiltInFallback();

        if (!Directory.Exists(directory))
            return;

        const long maxProfileBytes = 1024 * 1024; // 1 MB safety limit
        foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (new FileInfo(file).Length > maxProfileBytes) continue;
                var json = File.ReadAllText(file);
                var profile = JsonSerializer.Deserialize<MonitorProfile>(json);
                if (profile is null) continue;
                SanitizeProfile(profile);

                if (profile.EdidMatch == "*" || profile.Id.Equals("generic-mccs", StringComparison.OrdinalIgnoreCase))
                    _fallback = profile;
                else
                    _profiles.Add(profile);
            }
            catch
            {
                // Ignore malformed profile file rather than crashing startup
            }
        }
    }

    private static void SanitizeProfile(MonitorProfile profile)
    {
        if (profile.Features.ScenarioMode is { } sm && sm.TryParseCode(out byte smCode) && DdcMonitorController.IsBlockedAutomatedVcpCode(smCode))
            profile.Features.ScenarioMode = null;
        if (profile.Features.Overdrive is { } od && od.TryParseCode(out byte odCode) && DdcMonitorController.IsBlockedAutomatedVcpCode(odCode))
            profile.Features.Overdrive = null;
        if (profile.Features.ColorPreset is { } cp && cp.TryParseCode(out byte cpCode) && DdcMonitorController.IsBlockedAutomatedVcpCode(cpCode))
            profile.Features.ColorPreset = null;
        if (profile.Features.Brightness is { } br && br.TryParseCode(out byte brCode) && DdcMonitorController.IsBlockedAutomatedVcpCode(brCode))
            profile.Features.Brightness = null;
        if (profile.Features.Contrast is { } ct && ct.TryParseCode(out byte ctCode) && DdcMonitorController.IsBlockedAutomatedVcpCode(ctCode))
            profile.Features.Contrast = null;
    }

    public MonitorProfile ResolveForMonitor(MonitorInfo monitor)
    {
        // 1. Exact EDID match (e.g. LEN-67D1)
        var byEdid = _profiles.FirstOrDefault(p =>
            !string.IsNullOrWhiteSpace(p.EdidMatch) &&
            p.EdidMatch.Equals(monitor.EdidId, StringComparison.OrdinalIgnoreCase));
        if (byEdid is not null)
            return byEdid;

        // 2. Model substring match (e.g. "27U-10")
        var byModel = _profiles.FirstOrDefault(p =>
            !string.IsNullOrWhiteSpace(p.ModelContains) &&
            monitor.FriendlyName.Contains(p.ModelContains, StringComparison.OrdinalIgnoreCase));
        if (byModel is not null)
            return byModel;

        // 3. Generic MCCS fallback
        return _fallback;
    }

    public string SaveProfile(MonitorProfile profile)
    {
        SanitizeProfile(profile);
        Directory.CreateDirectory(ProfilesDirectory);

        // Strict filename sanitization (prevent path traversal)
        var safeId = new string(profile.Id
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')
            .ToArray());
        if (string.IsNullOrWhiteSpace(safeId))
            safeId = "custom-monitor";

        var path = Path.Combine(ProfilesDirectory, $"{safeId}.json");
        var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
        LoadFromDirectory(ProfilesDirectory);
        return path;
    }

    private static MonitorProfile CreateBuiltInFallback() => new()
    {
        Id = "generic-mccs",
        DisplayName = "Generic DDC/CI Monitor",
        Manufacturer = "Generic",
        EdidMatch = "*",
        Features = new MonitorFeatureSet
        {
            ScenarioMode = new DiscreteVcpFeature
            {
                VcpCode = "0xDC",
                Label = "Display Mode",
                Values = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Standard"] = 0,
                    ["Productivity"] = 1,
                    ["Movie"] = 3,
                    ["Games"] = 5
                }
            },
            Brightness = new ContinuousVcpFeature { VcpCode = "0x10", Label = "Parlaklık", Min = 0, Max = 100 },
            Contrast = new ContinuousVcpFeature { VcpCode = "0x12", Label = "Kontrast", Min = 0, Max = 100 }
        }
    };
}
