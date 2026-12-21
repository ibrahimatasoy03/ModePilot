using System.ComponentModel;
using System.IO;
using System.Text.Json;

namespace MonitorAutoChanger.App.Services;

public sealed record LanguageOption(string Code, string DisplayName);

public sealed class LocalizationService : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? LanguageChanged;

    public static IReadOnlyList<LanguageOption> SupportedLanguages { get; } =
    [
        new("tr", "TR — Türkçe"),
        new("en", "EN — English"),
        new("de", "DE — Deutsch"),
        new("fr", "FR — Français"),
        new("es", "ES — Español"),
        new("it", "IT — Italiano"),
        new("pt", "PT — Português")
    ];

    private readonly string _localesDir;
    private Dictionary<string, string> _fallback = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _current = new(StringComparer.OrdinalIgnoreCase);

    public string CurrentLanguage { get; private set; } = "tr";

    public LocalizationService(string? localesDir = null)
    {
        _localesDir = localesDir ?? Path.Combine(AppContext.BaseDirectory, "locales");
        _fallback = LoadFile("en");
        if (_fallback.Count == 0) _fallback = LoadFile("tr");
        SetLanguage("tr");
    }

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        if (_current.TryGetValue(key, out var val)) return val;
        if (_fallback.TryGetValue(key, out var fb)) return fb;
        return key;
    }

    public string Format(string key, params object[] args)
    {
        var template = Get(key);
        try
        {
            return string.Format(template, args);
        }
        catch
        {
            return template;
        }
    }

    public void SetLanguage(string code)
    {
        var normalized = string.IsNullOrWhiteSpace(code) ? "tr" : code.Trim().ToLowerInvariant();
        if (!SupportedLanguages.Any(l => l.Code == normalized))
            normalized = "tr";

        var loaded = LoadFile(normalized);
        if (loaded.Count > 0)
        {
            _current = loaded;
            CurrentLanguage = normalized;
        }
        else if (_fallback.Count > 0)
        {
            _current = _fallback;
            CurrentLanguage = "en";
        }

        // Notify all WPF indexer bindings ({Binding Loc[Key]}) to refresh immediately
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        LanguageChanged?.Invoke(CurrentLanguage);
    }

    private Dictionary<string, string> LoadFile(string code)
    {
        try
        {
            var path = Path.Combine(_localesDir, $"{code}.json");
            if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
            if (new FileInfo(path).Length > 512 * 1024) return new(StringComparer.OrdinalIgnoreCase);

            var json = File.ReadAllText(path);
            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return dict is null
                ? new(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(dict, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }
}
