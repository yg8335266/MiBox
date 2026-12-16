using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace MihomoManager.Services
{
    public class ThemePalette
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public bool IsDark { get; set; }
        public string WindowBg { get; set; }
        public string Surface { get; set; }
        public string NavBg { get; set; }
        public string Border { get; set; }
        public string TextPrimary { get; set; }
        public string TextMuted { get; set; }
        public string Primary { get; set; }
        public string PrimaryHover { get; set; }
        public string PrimaryText { get; set; }
        public string InputBg { get; set; }
        public string ToggleOff { get; set; }
        public string SuccessBg { get; set; }
        public string SuccessText { get; set; }
        public string WarnBg { get; set; }
        public string WarnText { get; set; }
        public string DangerBg { get; set; }
        public string DangerText { get; set; }
        public string PillInfoBg { get; set; }
        public string PillInfoText { get; set; }
    }

    public static class ThemeService
    {
        public static readonly Dictionary<string, ThemePalette> Palettes = new Dictionary<string, ThemePalette>
        {
            {
                "nyanpasu", new ThemePalette
                {
                    Key = "nyanpasu",
                    DisplayName = "Nyanpasu 霓虹靛 (浅色)",
                    IsDark = false,
                    WindowBg = "#F4F3F8",
                    Surface = "#FFFFFF",
                    NavBg = "#FAF9FC",
                    Border = "#E5E2F0",
                    TextPrimary = "#1E1B2E",
                    TextMuted = "#6E6A86",
                    Primary = "#6366F1",
                    PrimaryHover = "#4F46E5",
                    PrimaryText = "#FFFFFF",
                    InputBg = "#F8F7FC",
                    ToggleOff = "#D1CEE0",
                    SuccessBg = "#D1FAE5",
                    SuccessText = "#047857",
                    WarnBg = "#FEF3C7",
                    WarnText = "#B45309",
                    DangerBg = "#FEE2E2",
                    DangerText = "#B91C1C",
                    PillInfoBg = "#EEF2FF",
                    PillInfoText = "#4F46E5"
                }
            },
            {
                "verge", new ThemePalette
                {
                    Key = "verge",
                    DisplayName = "Verge 极简白 (浅色)",
                    IsDark = false,
                    WindowBg = "#F5F7FA",
                    Surface = "#FFFFFF",
                    NavBg = "#FFFFFF",
                    Border = "#E2E8F0",
                    TextPrimary = "#0F172A",
                    TextMuted = "#64748B",
                    Primary = "#2563EB",
                    PrimaryHover = "#1D4ED8",
                    PrimaryText = "#FFFFFF",
                    InputBg = "#F8FAFC",
                    ToggleOff = "#CBD5E1",
                    SuccessBg = "#DCFCE7",
                    SuccessText = "#15803D",
                    WarnBg = "#FEF3C7",
                    WarnText = "#B45309",
                    DangerBg = "#FEE2E2",
                    DangerText = "#B91C1C",
                    PillInfoBg = "#EFF6FF",
                    PillInfoText = "#1D4ED8"
                }
            },
            {
                "party", new ThemePalette
                {
                    Key = "party",
                    DisplayName = "Party 深邃夜 (深色)",
                    IsDark = true,
                    WindowBg = "#111827",
                    Surface = "#1F2937",
                    NavBg = "#161F2E",
                    Border = "#374151",
                    TextPrimary = "#F9FAFB",
                    TextMuted = "#9CA3AF",
                    Primary = "#38BDF8",
                    PrimaryHover = "#0EA5E9",
                    PrimaryText = "#0F172A",
                    InputBg = "#111827",
                    ToggleOff = "#4B5563",
                    SuccessBg = "#064E3B",
                    SuccessText = "#34D399",
                    WarnBg = "#451A03",
                    WarnText = "#FBBF24",
                    DangerBg = "#450A0A",
                    DangerText = "#F87171",
                    PillInfoBg = "#1E3A8A",
                    PillInfoText = "#93C5FD"
                }
            },
            {
                "catppuccin", new ThemePalette
                {
                    Key = "catppuccin",
                    DisplayName = "Catppuccin 极客暗夜 (深色)",
                    IsDark = true,
                    WindowBg = "#1E1E2E",
                    Surface = "#27273A",
                    NavBg = "#181825",
                    Border = "#313244",
                    TextPrimary = "#CDD6F4",
                    TextMuted = "#A6ADC8",
                    Primary = "#89B4FA",
                    PrimaryHover = "#74C7EC",
                    PrimaryText = "#11111B",
                    InputBg = "#181825",
                    ToggleOff = "#45475A",
                    SuccessBg = "#1E3A2F",
                    SuccessText = "#A6E3A1",
                    WarnBg = "#3B2E1E",
                    WarnText = "#F9E2AF",
                    DangerBg = "#3B1E28",
                    DangerText = "#F38BA8",
                    PillInfoBg = "#313244",
                    PillInfoText = "#89B4FA"
                }
            }
        };

        public static bool IsWindowsLightTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        var val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                            return (int)val == 1;
                    }
                }
            }
            catch { }
            return true;
        }

        public static ThemePalette ResolvePalette(string themeKey)
        {
            if (string.Equals(themeKey, "system", StringComparison.OrdinalIgnoreCase))
            {
                return IsWindowsLightTheme() ? Palettes["nyanpasu"] : Palettes["party"];
            }
            ThemePalette p;
            if (Palettes.TryGetValue(themeKey ?? "nyanpasu", out p))
                return p;
            return Palettes["nyanpasu"];
        }

        public static void ApplyTheme(string themeKey)
        {
            var p = ResolvePalette(themeKey);
            var res = Application.Current.Resources;

            SetBrush(res, "WindowBgBrush", p.WindowBg);
            SetBrush(res, "SurfaceBrush", p.Surface);
            SetBrush(res, "NavBgBrush", p.NavBg);
            SetBrush(res, "BorderBrush", p.Border);
            SetBrush(res, "TextPrimaryBrush", p.TextPrimary);
            SetBrush(res, "TextMutedBrush", p.TextMuted);
            SetBrush(res, "PrimaryBrush", p.Primary);
            SetBrush(res, "PrimaryHoverBrush", p.PrimaryHover);
            SetBrush(res, "PrimaryTextBrush", p.PrimaryText);
            SetBrush(res, "InputBgBrush", p.InputBg);
            SetBrush(res, "ToggleOffBrush", p.ToggleOff);
            SetBrush(res, "SuccessBgBrush", p.SuccessBg);
            SetBrush(res, "SuccessTextBrush", p.SuccessText);
            SetBrush(res, "WarnBgBrush", p.WarnBg);
            SetBrush(res, "WarnTextBrush", p.WarnText);
            SetBrush(res, "DangerBgBrush", p.DangerBg);
            SetBrush(res, "DangerTextBrush", p.DangerText);
            SetBrush(res, "PillInfoBgBrush", p.PillInfoBg);
            SetBrush(res, "PillInfoTextBrush", p.PillInfoText);
        }

        private static void SetBrush(ResourceDictionary res, string key, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            res[key] = brush;
        }
    }
}
