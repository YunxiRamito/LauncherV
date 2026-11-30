using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI;
using Windows.UI.ViewManagement;
using Color = Windows.UI.Color;

namespace LauncherVI;

internal enum AppearanceTheme { Light, Dark, System }
internal enum AppearanceWindowStyle { Windows10, Windows11 }
internal enum AppearanceMaterial { Solid, Mica, MicaAlt, AcrylicThin, AcrylicBase }
internal enum AppearanceDensity { Compact, Standard, Comfortable }

// Kept for backward-compatible deserialization of legacy appearance.json files.
internal enum AppearanceAspectRatio { Ratio16x9, Ratio16x10 }
internal enum AppearanceScaleMode { System, Adaptive, Custom }

internal sealed record LauncherAppearanceSettings(
    AppearanceTheme Theme,
    AppearanceWindowStyle WindowStyle,
    AppearanceMaterial Material,
    AppearanceDensity Density = AppearanceDensity.Standard,
    string Language = "auto",
    string? ActiveThemePackId = null,
    bool UseLauncherIntro = false,
    bool UseThemeColorOverride = false,
    bool UseGameLoadingScreen = false,
    string? SelectedKeySoundProfileId = null,
    int LoadingStatusBarScalePercent = 100)
{
    internal static LauncherAppearanceSettings Defaults { get; } = new(
        AppearanceTheme.Dark,
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            ? AppearanceWindowStyle.Windows11
            : AppearanceWindowStyle.Windows10,
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            ? AppearanceMaterial.MicaAlt
            : AppearanceMaterial.Solid,
        AppearanceDensity.Standard,
        "auto",
        null,
        false,
        false,
        false,
        null,
        100);

    internal static string NormalizeLanguage(string? value) => value switch
    {
        "zh-CN" or "zh-Hant" or "en" or "ja" => value,
        _ => "auto"
    };
}

internal static class LauncherAppearanceFile
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private sealed record StoredAppearance(
        AppearanceTheme? Theme,
        AppearanceWindowStyle? WindowStyle,
        AppearanceMaterial? Material,
        AppearanceDensity? Density,
        string? Language,
        int? UiScale,
        AppearanceAspectRatio? WindowRatio,
        AppearanceScaleMode? ScaleMode,
        string? ActiveThemePackId,
        bool? UseLauncherIntro,
        bool? UseThemeColorOverride,
        bool? UseGameLoadingScreen,
        string? SelectedKeySoundProfileId,
        int? LoadingStatusBarScalePercent);

    internal static LauncherAppearanceSettings Load()
    {
        var defaults = LauncherAppearanceSettings.Defaults;
        string primaryPath = FilePath();
        if (TryRead(primaryPath, defaults, out var loaded))
            return loaded;

        // Migrate seamlessly from legacy install-directory appearance.json if present.
        string legacyPath = Path.Combine(AppContext.BaseDirectory, "appearance.json");
        if (!string.Equals(primaryPath, legacyPath, StringComparison.OrdinalIgnoreCase) &&
            TryRead(legacyPath, defaults, out var migrated))
        {
            _ = Save(migrated);
            return migrated;
        }

        return defaults;
    }

    private static bool TryRead(string path, LauncherAppearanceSettings defaults, out LauncherAppearanceSettings settings)
    {
        settings = defaults;
        try
        {
            if (!File.Exists(path))
                return false;
            using var file = File.OpenRead(path);
            if (file.Length > 4096 || JsonSerializer.Deserialize<StoredAppearance>(file, Json) is not { } stored)
                return false;

            var density = stored.Density ?? (stored.UiScale switch
            {
                <= 90 => AppearanceDensity.Compact,
                >= 110 => AppearanceDensity.Comfortable,
                _ => defaults.Density
            });

            settings = new LauncherAppearanceSettings(
                stored.Theme is { } theme && Enum.IsDefined(theme) ? theme : defaults.Theme,
                stored.WindowStyle is { } style && Enum.IsDefined(style) ? style : defaults.WindowStyle,
                stored.Material is { } material && Enum.IsDefined(material) ? material : defaults.Material,
                Enum.IsDefined(density) ? density : defaults.Density,
                LauncherAppearanceSettings.NormalizeLanguage(stored.Language),
                stored.ActiveThemePackId is { Length: <= 64 } themeId ? themeId : defaults.ActiveThemePackId,
                stored.UseLauncherIntro ?? defaults.UseLauncherIntro,
                stored.UseThemeColorOverride ?? defaults.UseThemeColorOverride,
                stored.UseGameLoadingScreen ?? defaults.UseGameLoadingScreen,
                stored.SelectedKeySoundProfileId is { Length: <= 64 } soundId ? soundId : defaults.SelectedKeySoundProfileId,
                stored.LoadingStatusBarScalePercent is >= 75 and <= 140
                    ? stored.LoadingStatusBarScalePercent.Value
                    : defaults.LoadingStatusBarScalePercent);
            return true;
        }
        catch (Exception error) when (IsPathError(error) || error is JsonException)
        {
            return false;
        }
    }

    internal static bool Save(LauncherAppearanceSettings settings)
    {
        string? temporaryPath = null;
        try
        {
            var path = FilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            using (var file = new FileStream(temporaryPath, FileMode.CreateNew))
                JsonSerializer.Serialize(file, settings, Json);
            File.Move(temporaryPath, path, overwrite: true);
            temporaryPath = null;
            return true;
        }
        catch (Exception error) when (IsPathError(error))
        {
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception error) when (IsPathError(error)) { }
            }
        }
    }

    private static string FilePath()
    {
        string? directory = Environment.GetEnvironmentVariable("LAUNCHER_APPEARANCE_DIR");
        if (directory is not null && Path.IsPathFullyQualified(directory))
            return Path.Combine(directory, "appearance.json");

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string root = string.IsNullOrWhiteSpace(localAppData)
            ? AppContext.BaseDirectory
            : Path.Combine(localAppData, "Ramirinko", "LauncherVI");
        return Path.Combine(root, "appearance.json");
    }

    private static bool IsPathError(Exception error) => error is IOException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or System.Security.SecurityException;
}

internal readonly record struct LauncherPalette(
    Color Background,
    Color NavRail,
    Color Surface,
    Color SurfaceElevated,
    Color Title,
    Color Text,
    Color Muted,
    Color Line,
    Color Accent,
    Color AccentHover,
    Color AccentPressed,
    Color AccentSecondary,
    Color AccentText,
    Color AccentStrong,
    Color AccentSoft,
    Color OnAccentSoft,
    Color Online,
    Color Warning,
    bool IsDark)
{
    // "Vice Twilight & Obsidian Slate" visual system with adaptive account Danmaku tinting,
    // PR #4 local theme pack accent override, and WCAG >= 4.5:1 contrast guarantees.
    internal static LauncherPalette Create(
        UISettings ui,
        bool dark,
        bool highContrast,
        LauncherDanmakuStyle? style = null,
        string? localAccentOverride = null)
    {
        if (highContrast)
        {
            var canvas = ui.GetColorValue(UIColorType.Background);
            var content = ui.GetColorValue(UIColorType.Foreground);
            var highlight = ui.UIElementColor(UIElementType.Highlight);
            var onHighlight = ui.UIElementColor(UIElementType.HighlightText);
            return new(
                Background: canvas,
                NavRail: canvas,
                Surface: canvas,
                SurfaceElevated: canvas,
                Title: canvas,
                Text: content,
                Muted: content,
                Line: content,
                Accent: highlight,
                AccentHover: highlight,
                AccentPressed: highlight,
                AccentSecondary: highlight,
                AccentText: onHighlight,
                AccentStrong: content,
                AccentSoft: highlight,
                OnAccentSoft: onHighlight,
                Online: content,
                Warning: content,
                IsDark: Luminance(canvas) < 0.5);
        }

        bool hasThemeAccent = TryParseColor(localAccentOverride, out var themeAccent);
        Color accountAccent = default;
        bool hasAccountAccent = style is not null && TryParseColor(style.Accent, out accountAccent);

        // A local theme color controls emphasis only; keep the launcher surfaces neutral.
        Color background = hasThemeAccent
            ? (dark ? Rgb(0x16181C) : Rgb(0xF6F7F8))
            : (dark ? Rgb(0x0E111A) : Rgb(0xF5F7FC));
        Color navRail = hasThemeAccent
            ? (dark ? Rgb(0x1B1E23) : Rgb(0xEEF0F3))
            : (dark ? Rgb(0x131724) : Rgb(0xECEFF8));
        Color surface = hasThemeAccent
            ? (dark ? Rgb(0x21252B) : Colors.White)
            : (dark ? Rgb(0x181D2D) : Colors.White);
        Color surfaceElevated = hasThemeAccent
            ? (dark ? Rgb(0x292E36) : Rgb(0xF1F3F5))
            : (dark ? Rgb(0x21273C) : Rgb(0xF0F3FA));
        Color title = hasThemeAccent
            ? (dark ? Rgb(0x1B1E23) : Rgb(0xFBFCFD))
            : (dark ? Rgb(0x111521) : Rgb(0xF9FAFE));
        Color text = hasThemeAccent
            ? (dark ? Rgb(0xF1F3F5) : Rgb(0x24272B))
            : (dark ? Rgb(0xF3F5FB) : Rgb(0x161926));
        Color muted = hasThemeAccent
            ? (dark ? Rgb(0xAEB6C0) : Rgb(0x606872))
            : (dark ? Rgb(0x96A1BE) : Rgb(0x5B6580));
        Color line = hasThemeAccent
            ? (dark ? Rgb(0x3B4149) : Rgb(0xDDE1E6))
            : (dark ? Rgb(0x2A324B) : Rgb(0xDBE1EE));

        Color accent = hasThemeAccent
            ? themeAccent
            : hasAccountAccent
                ? accountAccent
                : (dark ? Rgb(0xFF5C8D) : Rgb(0xD12661));
        Color accentSecondary = dark ? Rgb(0x38BDF8) : Rgb(0x0284C7);
        Color online = dark ? Rgb(0x34D399) : Rgb(0x0E9F6E);
        Color warning = dark ? Rgb(0xFBBF24) : Rgb(0xB45309);

        if (hasAccountAccent && !hasThemeAccent)
        {
            background = Mix(background, accent, dark ? 0.04 : 0.05);
            navRail = Mix(navRail, accent, dark ? 0.05 : 0.07);
            title = Mix(title, accent, dark ? 0.04 : 0.05);
            line = Mix(line, accent, dark ? 0.14 : 0.18);
        }

        Color accentHover = dark ? Mix(accent, Colors.White, 0.14) : Mix(accent, Colors.White, 0.10);
        Color accentPressed = Mix(accent, Colors.Black, 0.16);
        Color soft = Mix(surface, accent, dark ? 0.18 : 0.13);
        Color strong = Contrast(accent, surface) >= 4.5 ? accent : ReadableAccent(accent, surface, text);

        Color darkInk = Rgb(0x140812);
        Color onAccent = Contrast(Colors.White, accent) >= 4.5
            ? Colors.White
            : Contrast(darkInk, accent) >= 4.5
                ? darkInk
                : Contrast(Colors.Black, accent) > Contrast(Colors.White, accent) ? Colors.Black : Colors.White;

        return new(
            Background: background,
            NavRail: navRail,
            Surface: surface,
            SurfaceElevated: surfaceElevated,
            Title: title,
            Text: text,
            Muted: muted,
            Line: line,
            Accent: accent,
            AccentHover: accentHover,
            AccentPressed: accentPressed,
            AccentSecondary: accentSecondary,
            AccentText: onAccent,
            AccentStrong: strong,
            AccentSoft: soft,
            OnAccentSoft: ReadableAccent(strong, soft, text),
            Online: online,
            Warning: warning,
            IsDark: dark);
    }

    private static Color ReadableAccent(Color accent, Color surface, Color text)
    {
        for (var i = 0; i <= 10; i++)
        {
            var candidate = Mix(accent, text, i / 10d);
            if (Contrast(candidate, surface) >= 4.5)
                return candidate;
        }
        return text;
    }

    internal static bool TryParseColor(string? hex, out Color color)
    {
        if (hex is { Length: 7 } && hex[0] == '#' &&
            uint.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            color = Rgb(rgb);
            return true;
        }
        color = default;
        return false;
    }

    internal static Color WithAlpha(Color color, byte alpha) => ColorHelper.FromArgb(alpha, color.R, color.G, color.B);

    internal static Color Mix(Color from, Color to, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Clamp(Math.Round(a + (b - a) * amount), 0, 255);
        return ColorHelper.FromArgb(255, Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    private static Color Rgb(uint rgb) => ColorHelper.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
