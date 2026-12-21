using System.Windows;
using System.Windows.Media;

namespace MonitorAutoChanger.App.Services;

public sealed record ThemeOption(string Key, string LocalizationKey, string SwatchHex);

public static class ThemeService
{
    public static IReadOnlyList<ThemeOption> AvailableThemes { get; } =
    [
        new("NightBlue", "ThemeNightBlue", "#38BDF8"),
        new("LegionRed", "ThemeLegionRed", "#EF4444"),
        new("Emerald",   "ThemeEmerald",   "#10B981"),
        new("Violet",    "ThemeViolet",    "#A855F7"),
        new("Light",     "ThemeLight",     "#F8FAFC")
    ];

    public static void ApplyTheme(string themeKey)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var res = app.Resources;
        var p = GetPalette(themeKey);

        SetBrush(res, "BgDark", p.BgDark);
        SetBrush(res, "BgCard", p.BgCard);
        SetBrush(res, "BgInput", p.BgInput);
        SetBrush(res, "BgSecondary", p.BgSecondary);
        SetBrush(res, "BgSecondaryHover", p.BgSecondaryHover);
        SetBrush(res, "BgBadge", p.BgBadge);
        SetBrush(res, "BorderSubtle", p.BorderSubtle);
        SetBrush(res, "AccentBrush", p.Accent);
        SetBrush(res, "PrimaryButtonBg", p.PrimaryBg);
        SetBrush(res, "PrimaryButtonHover", p.PrimaryHover);
        SetBrush(res, "PrimaryButtonPressed", p.PrimaryPressed);
        SetBrush(res, "PrimaryButtonFg", p.PrimaryFg);
        SetBrush(res, "ActiveChipBg", p.ActiveChipBg);
        SetBrush(res, "ActiveChipBorder", p.ActiveChipBorder);
        SetBrush(res, "ActiveChipFg", p.ActiveChipFg);
        SetBrush(res, "SelectedItemBg", p.SelectedItemBg);
        SetBrush(res, "TextPrimary", p.TextPrimary);
        SetBrush(res, "TextMuted", p.TextMuted);
        SetBrush(res, "SuccessBrush", p.Success);
        SetBrush(res, "DangerBg", p.DangerBg);
        SetBrush(res, "DangerBorder", p.DangerBorder);
        SetBrush(res, "DangerFg", p.DangerFg);
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }

    private sealed record Palette(
        string BgDark,
        string BgCard,
        string BgInput,
        string BgSecondary,
        string BgSecondaryHover,
        string BgBadge,
        string BorderSubtle,
        string Accent,
        string PrimaryBg,
        string PrimaryHover,
        string PrimaryPressed,
        string PrimaryFg,
        string ActiveChipBg,
        string ActiveChipBorder,
        string ActiveChipFg,
        string SelectedItemBg,
        string TextPrimary,
        string TextMuted,
        string Success,
        string DangerBg,
        string DangerBorder,
        string DangerFg);

    private static Palette GetPalette(string key) => key switch
    {
        "LegionRed" => new Palette(
            BgDark: "#110D10",
            BgCard: "#1B1419",
            BgInput: "#120D11",
            BgSecondary: "#2A1F26",
            BgSecondaryHover: "#3D2B36",
            BgBadge: "#2A1B22",
            BorderSubtle: "#3F2B35",
            Accent: "#FB7185",
            PrimaryBg: "#DC2626",
            PrimaryHover: "#EF4444",
            PrimaryPressed: "#B91C1C",
            PrimaryFg: "#FFFFFF",
            ActiveChipBg: "#DC2626",
            ActiveChipBorder: "#FDA4AF",
            ActiveChipFg: "#FFFFFF",
            SelectedItemBg: "#3B1822",
            TextPrimary: "#F8FAFC",
            TextMuted: "#A899A2",
            Success: "#4ADE80",
            DangerBg: "#451A1A",
            DangerBorder: "#991B1B",
            DangerFg: "#FCA5A5"),

        "Emerald" => new Palette(
            BgDark: "#0B1311",
            BgCard: "#121F1C",
            BgInput: "#0B1412",
            BgSecondary: "#1B2E29",
            BgSecondaryHover: "#254039",
            BgBadge: "#173028",
            BorderSubtle: "#26443C",
            Accent: "#34D399",
            PrimaryBg: "#059669",
            PrimaryHover: "#10B981",
            PrimaryPressed: "#047857",
            PrimaryFg: "#FFFFFF",
            ActiveChipBg: "#059669",
            ActiveChipBorder: "#6EE7B7",
            ActiveChipFg: "#FFFFFF",
            SelectedItemBg: "#133B2E",
            TextPrimary: "#F0FDF9",
            TextMuted: "#94B3A8",
            Success: "#34D399",
            DangerBg: "#3B1820",
            DangerBorder: "#7F1D1D",
            DangerFg: "#FCA5A5"),

        "Violet" => new Palette(
            BgDark: "#100E1A",
            BgCard: "#181526",
            BgInput: "#100D1B",
            BgSecondary: "#25203B",
            BgSecondaryHover: "#342D52",
            BgBadge: "#261F40",
            BorderSubtle: "#373059",
            Accent: "#C084FC",
            PrimaryBg: "#7C3AED",
            PrimaryHover: "#8B5CF6",
            PrimaryPressed: "#6D28D9",
            PrimaryFg: "#FFFFFF",
            ActiveChipBg: "#7C3AED",
            ActiveChipBorder: "#D8B4FE",
            ActiveChipFg: "#FFFFFF",
            SelectedItemBg: "#2E2052",
            TextPrimary: "#F5F3FF",
            TextMuted: "#A59EC2",
            Success: "#4ADE80",
            DangerBg: "#3B1820",
            DangerBorder: "#7F1D1D",
            DangerFg: "#FCA5A5"),

        "Light" => new Palette(
            BgDark: "#F1F5F9",
            BgCard: "#FFFFFF",
            BgInput: "#FFFFFF",
            BgSecondary: "#E2E8F0",
            BgSecondaryHover: "#CBD5E1",
            BgBadge: "#E2E8F0",
            BorderSubtle: "#CBD5E1",
            Accent: "#0284C7",
            PrimaryBg: "#0284C7",
            PrimaryHover: "#0369A1",
            PrimaryPressed: "#075985",
            PrimaryFg: "#FFFFFF",
            ActiveChipBg: "#0284C7",
            ActiveChipBorder: "#0369A1",
            ActiveChipFg: "#FFFFFF",
            SelectedItemBg: "#DBEAFE",
            TextPrimary: "#0F172A",
            TextMuted: "#475569",
            Success: "#15803D",
            DangerBg: "#FEE2E2",
            DangerBorder: "#FCA5A5",
            DangerFg: "#991B1B"),

        _ => new Palette( // NightBlue (Default)
            BgDark: "#0F141B",
            BgCard: "#171E28",
            BgInput: "#0D1219",
            BgSecondary: "#1E293B",
            BgSecondaryHover: "#334155",
            BgBadge: "#1E293B",
            BorderSubtle: "#263244",
            Accent: "#38BDF8",
            PrimaryBg: "#0284C7",
            PrimaryHover: "#0EA5E9",
            PrimaryPressed: "#0369A1",
            PrimaryFg: "#FFFFFF",
            ActiveChipBg: "#0284C7",
            ActiveChipBorder: "#7DD3FC",
            ActiveChipFg: "#FFFFFF",
            SelectedItemBg: "#1A324B",
            TextPrimary: "#F1F5F9",
            TextMuted: "#94A3B8",
            Success: "#22C55E",
            DangerBg: "#3B1820",
            DangerBorder: "#7F1D1D",
            DangerFg: "#FCA5A5")
    };
}
