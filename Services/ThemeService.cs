using System.Runtime.InteropServices;
using LauncherVI.Core;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
using WinRT;
using Color = Windows.UI.Color;

namespace LauncherVI.Services;

internal sealed class ThemeService : ObservableObject, IDisposable
{
    private const uint GetHighContrast = 0x42;
    private const int HighContrastOn = 1;

    private readonly UISettings _uiSettings = new();
    private readonly LocalizationService _localization;
    private Window? _window;
    private FrameworkElement? _root;
    private DispatcherQueue? _dispatcher;
    private nint _hwnd;
    private int _systemUpdateQueued;
    private bool _windowActive = true;
    private bool _disposed;

    private LauncherAppearanceSettings _settings;
    private LauncherPalette _palette;
    private LauncherDanmakuStyle? _accountStyle;
    private string? _themePackAccentOverride;
    private AppearanceWindowStyle? _appliedWindowStyle;
    private AppearanceMaterial? _appliedMaterial;
    private ISystemBackdropControllerWithTargets? _backdropController;
    private SystemBackdropConfiguration? _backdropConfiguration;
    private bool _highContrast;
    private bool _hasTranslucentBackdrop;
    private bool _saveFailed;

    public ThemeService(LauncherAppearanceSettings initialSettings, LocalizationService localization)
    {
        _settings = initialSettings;
        _localization = localization;
        _palette = ComputePalette();
    }

    public event EventHandler? ThemeChanged;

    public LauncherAppearanceSettings Settings => _settings;
    public LauncherPalette Palette => _palette;
    public LauncherDanmakuStyle? AccountStyle => _accountStyle;
    public bool HighContrast => _highContrast;
    public bool HasTranslucentBackdrop => _hasTranslucentBackdrop;
    public AppearanceMaterial EffectiveMaterial => _highContrast || !_hasTranslucentBackdrop
        ? AppearanceMaterial.Solid
        : _settings.Material;
    public bool ReduceMotion => !_uiSettings.AnimationsEnabled;
    public bool SaveFailed => _saveFailed;

    public double PageSpacing => _settings.Density switch
    {
        AppearanceDensity.Compact => 10,
        AppearanceDensity.Comfortable => 18,
        _ => 14
    };

    public Thickness PagePadding => _settings.Density switch
    {
        AppearanceDensity.Compact => new Thickness(22, 18, 22, 20),
        AppearanceDensity.Comfortable => new Thickness(34, 28, 34, 30),
        _ => new Thickness(28, 22, 28, 24)
    };

    public void AttachWindow(Window window, FrameworkElement root)
    {
        _window = window;
        _root = root;
        _dispatcher = window.DispatcherQueue;
        _hwnd = Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);
        _windowActive = true;
        _window.Activated += OnWindowActivated;
        _uiSettings.ColorValuesChanged += OnSystemColorsChanged;
        ApplyAll();
    }

    public void UpdateSettings(LauncherAppearanceSettings settings)
    {
        if (settings == _settings)
            return;

        _settings = settings;
        _localization.SetLanguage(settings.Language);
        _saveFailed = !LauncherAppearanceFile.Save(settings);
        ApplyAll();
    }

    public void SetAccountDanmakuStyle(LauncherDanmakuStyle? style)
    {
        if (Equals(_accountStyle, style))
            return;

        _accountStyle = style;
        ApplyAll();
    }

    public void SetThemePackAccentOverride(string? accent)
    {
        if (string.Equals(_themePackAccentOverride, accent, StringComparison.Ordinal))
            return;

        _themePackAccentOverride = accent;
        ApplyAll();
    }

    public void RefreshFromSystem() => QueueSystemRefresh();

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        _windowActive = args.WindowActivationState != WindowActivationState.Deactivated;
        if (_backdropConfiguration is not null)
            _backdropConfiguration.IsInputActive = _windowActive;
    }

    private void OnSystemColorsChanged(UISettings sender, object args) => QueueSystemRefresh();

    private void QueueSystemRefresh()
    {
        if (_disposed || Interlocked.Exchange(ref _systemUpdateQueued, 1) != 0)
            return;

        if (_dispatcher?.TryEnqueue(() =>
        {
            Interlocked.Exchange(ref _systemUpdateQueued, 0);
            if (!_disposed)
                ApplyAll();
        }) != true)
        {
            Interlocked.Exchange(ref _systemUpdateQueued, 0);
        }
    }

    public void ApplyAll()
    {
        _palette = ComputePalette();

        var requestedTheme = _highContrast
            ? ElementTheme.Default
            : _palette.IsDark ? ElementTheme.Dark : ElementTheme.Light;

        bool rounded = _settings.WindowStyle == AppearanceWindowStyle.Windows11;
        bool styleChanged = ApplyWindowCorners(rounded);

        if (_root is not null)
        {
            if (styleChanged && _root.IsLoaded && _root.RequestedTheme == requestedTheme)
                _root.RequestedTheme = _root.ActualTheme == ElementTheme.Light ? ElementTheme.Dark : ElementTheme.Light;
            _root.RequestedTheme = requestedTheme;
        }

        ApplySystemBackdrop(_highContrast ? AppearanceMaterial.Solid : _settings.Material);
        UpdateGlobalResources();
        ApplyTitleBarColors();

        OnAllPropertiesChanged();
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private LauncherPalette ComputePalette()
    {
        var contrast = new HighContrastInfo { Size = (uint)Marshal.SizeOf<HighContrastInfo>() };
        _highContrast = SystemParametersInfoW(GetHighContrast, contrast.Size, ref contrast, 0) &&
            (contrast.Flags & HighContrastOn) != 0;

        var systemForeground = _uiSettings.GetColorValue(UIColorType.Foreground);
        bool systemDark = 2 * systemForeground.R + 5 * systemForeground.G + systemForeground.B > 8 * 128;
        bool dark = _settings.Theme == AppearanceTheme.Dark ||
            (_settings.Theme == AppearanceTheme.System && systemDark);

        return LauncherPalette.Create(_uiSettings, dark, _highContrast, _accountStyle, _themePackAccentOverride);
    }

    private void UpdateGlobalResources()
    {
        var resources = Application.Current.Resources;
        resources["SystemAccentColor"] = _palette.Accent;
        var activeMaterial = EffectiveMaterial;
        bool translucent = activeMaterial != AppearanceMaterial.Solid;

        (byte railAlpha, byte titleAlpha, byte surfaceAlpha, byte floatingAlpha) = activeMaterial switch
        {
            AppearanceMaterial.AcrylicThin => _palette.IsDark
                ? ((byte)108, (byte)76, (byte)170, (byte)158)
                : ((byte)128, (byte)96, (byte)194, (byte)184),
            AppearanceMaterial.AcrylicBase => _palette.IsDark
                ? ((byte)142, (byte)98, (byte)196, (byte)184)
                : ((byte)160, (byte)118, (byte)216, (byte)204),
            AppearanceMaterial.Mica or AppearanceMaterial.MicaAlt => _palette.IsDark
                ? ((byte)160, (byte)108, (byte)208, (byte)196)
                : ((byte)178, (byte)130, (byte)226, (byte)214),
            _ => ((byte)255, (byte)255, (byte)255, _palette.IsDark ? (byte)228 : (byte)238)
        };

        SetBrush(resources, "AppCanvasBrush", translucent ? Colors.Transparent : _palette.Background);
        SetBrush(resources, "AppNavRailBrush", translucent ? LauncherPalette.WithAlpha(_palette.NavRail, railAlpha) : _palette.NavRail);
        SetBrush(resources, "AppTitleBarBrush", translucent ? LauncherPalette.WithAlpha(_palette.Title, titleAlpha) : _palette.Title);
        SetBrush(resources, "AppSurfaceBrush", translucent ? LauncherPalette.WithAlpha(_palette.Surface, surfaceAlpha) : _palette.Surface);
        SetBrush(resources, "AppSurfaceElevatedBrush", translucent
            ? LauncherPalette.WithAlpha(_palette.SurfaceElevated, (byte)Math.Min(245, surfaceAlpha + 22))
            : _palette.SurfaceElevated);
        SetBrush(resources, "AppSurfaceTranslucentBrush", LauncherPalette.WithAlpha(_palette.Surface, floatingAlpha));
        SetBrush(resources, "AppLineBrush", translucent
            ? LauncherPalette.WithAlpha(_palette.Line, _palette.IsDark ? (byte)190 : (byte)210)
            : _palette.Line);

        SetBrush(resources, "AppTextPrimaryBrush", _palette.Text);
        SetBrush(resources, "AppTextSecondaryBrush", _palette.Muted);

        SetBrush(resources, "AppAccentBrush", _palette.Accent);
        SetBrush(resources, "AppAccentHoverBrush", _palette.AccentHover);
        SetBrush(resources, "AppAccentPressedBrush", _palette.AccentPressed);
        SetBrush(resources, "AppAccentSecondaryBrush", _palette.AccentSecondary);
        SetBrush(resources, "AppOnAccentBrush", _palette.AccentText);
        SetBrush(resources, "AppAccentStrongBrush", _palette.AccentStrong);
        SetBrush(resources, "AppAccentSoftBrush", _palette.AccentSoft);
        SetBrush(resources, "AppOnAccentSoftBrush", _palette.OnAccentSoft);

        SetBrush(resources, "AppOnlineBrush", _palette.Online);
        SetBrush(resources, "AppWarningBrush", _palette.Warning);
        SetBrush(resources, "AppFocusBrush", _palette.AccentStrong);
        SetBrush(resources, "AppFocusHaloBrush", _palette.Background);
        SetBrush(resources, "AppWatermarkBrush", _highContrast
            ? Colors.Transparent
            : _palette.IsDark
                ? LauncherPalette.WithAlpha(_palette.Accent, 18)
                : LauncherPalette.WithAlpha(_palette.Accent, 20));
    }

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        if (TryFindBrush(resources, key) is { } brush && brush.Color != color)
            brush.Color = color;
    }

    private static SolidColorBrush? TryFindBrush(ResourceDictionary dictionary, string key)
    {
        if (dictionary.TryGetValue(key, out var value) && value is SolidColorBrush brush)
            return brush;
        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (TryFindBrush(merged, key) is { } found)
                return found;
        }
        return null;
    }

    private bool ApplyWindowCorners(bool rounded)
    {
        if (_appliedWindowStyle == _settings.WindowStyle)
            return false;

        _appliedWindowStyle = _settings.WindowStyle;
        var resources = Application.Current.Resources;
        resources["ControlCornerRadius"] = new CornerRadius(rounded ? 6 : 0);
        resources["OverlayCornerRadius"] = new CornerRadius(rounded ? 10 : 0);

        if (_hwnd != 0 && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int cornerPreference = rounded ? 2 : 1; // DWMWCP_ROUND / DWMWCP_DONOTROUND
            _ = DwmSetWindowAttribute(_hwnd, 33, ref cornerPreference, sizeof(int));
        }
        return true;
    }

    private void ApplySystemBackdrop(AppearanceMaterial material)
    {
        if (_window is null)
            return;

        var theme = _palette.IsDark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;

        // Reuse existing controller in-place when staying in the same backdrop family,
        // and always sync Theme + Tint/Luminosity properties on Dark/Light or accent changes.
        if (material is AppearanceMaterial.Mica or AppearanceMaterial.MicaAlt && _backdropController is MicaController existingMica)
        {
            _appliedMaterial = material;
            ConfigureMica(existingMica, material, theme);
            _hasTranslucentBackdrop = true;
            return;
        }

        if (material is AppearanceMaterial.AcrylicThin or AppearanceMaterial.AcrylicBase && _backdropController is DesktopAcrylicController existingAcrylic)
        {
            _appliedMaterial = material;
            ConfigureAcrylic(existingAcrylic, material, theme);
            _hasTranslucentBackdrop = true;
            return;
        }

        ReleaseBackdrop();
        _appliedMaterial = material;
        if (material == AppearanceMaterial.Solid)
            return;

        try
        {
            _window.DispatcherQueue.EnsureSystemDispatcherQueue();
            bool wantsMica = material is AppearanceMaterial.Mica or AppearanceMaterial.MicaAlt;
            if (wantsMica && MicaController.IsSupported())
            {
                var mica = new MicaController();
                ConfigureMica(mica, material, theme);
                if (ConnectBackdrop(mica, theme))
                    return;
            }

            if (DesktopAcrylicController.IsSupported())
            {
                var acrylic = new DesktopAcrylicController();
                ConfigureAcrylic(acrylic, material, theme);
                if (ConnectBackdrop(acrylic, theme))
                    return;
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or NotSupportedException)
        {
            ReleaseBackdrop();
        }
    }

    private void ConfigureMica(MicaController mica, AppearanceMaterial material, SystemBackdropTheme theme)
    {
        mica.Kind = material == AppearanceMaterial.MicaAlt ? MicaKind.BaseAlt : MicaKind.Base;
        mica.TintColor = _palette.Background;
        mica.FallbackColor = _palette.Background;
        mica.TintOpacity = _palette.IsDark
            ? (material == AppearanceMaterial.MicaAlt ? 0.68f : 0.56f)
            : (material == AppearanceMaterial.MicaAlt ? 0.62f : 0.48f);
        mica.LuminosityOpacity = _palette.IsDark ? 0.94f : 0.96f;
        if (_backdropConfiguration is not null)
        {
            _backdropConfiguration.Theme = theme;
            _backdropConfiguration.IsInputActive = _windowActive;
        }
    }

    private void ConfigureAcrylic(DesktopAcrylicController acrylic, AppearanceMaterial material, SystemBackdropTheme theme)
    {
        bool thin = material == AppearanceMaterial.AcrylicThin;
        acrylic.Kind = thin ? DesktopAcrylicKind.Thin : DesktopAcrylicKind.Base;
        acrylic.TintColor = _palette.IsDark ? _palette.Background : _palette.Title;
        acrylic.FallbackColor = _palette.Background;
        acrylic.TintOpacity = thin
            ? (_palette.IsDark ? 0.24f : 0.26f)
            : (_palette.IsDark ? 0.52f : 0.50f);
        acrylic.LuminosityOpacity = thin
            ? (_palette.IsDark ? 0.56f : 0.78f)
            : (_palette.IsDark ? 0.82f : 0.88f);
        if (_backdropConfiguration is not null)
        {
            _backdropConfiguration.Theme = theme;
            _backdropConfiguration.IsInputActive = _windowActive;
        }
    }

    private bool ConnectBackdrop(ISystemBackdropControllerWithTargets controller, SystemBackdropTheme theme)
    {
        if (_window is null)
            return false;

        _backdropController = controller;
        _backdropConfiguration = new SystemBackdropConfiguration
        {
            IsInputActive = _windowActive,
            Theme = theme
        };
        controller.SetSystemBackdropConfiguration(_backdropConfiguration);
        if (controller.AddSystemBackdropTarget(_window.As<ICompositionSupportsSystemBackdrop>()))
        {
            _hasTranslucentBackdrop = true;
            return true;
        }

        ReleaseBackdrop();
        return false;
    }

    private void ReleaseBackdrop()
    {
        var controller = _backdropController;
        _backdropController = null;
        _backdropConfiguration = null;
        _hasTranslucentBackdrop = false;
        if (controller is not null)
        {
            try { controller.RemoveAllSystemBackdropTargets(); }
            catch (COMException) { }
            (controller as IDisposable)?.Dispose();
        }
    }

    internal void ApplyTitleBarColors()
    {
        if (_window is null || !_window.ExtendsContentIntoTitleBar || !AppWindowTitleBar.IsCustomizationSupported())
            return;

        var caption = _window.AppWindow.TitleBar;
        caption.ButtonBackgroundColor = Colors.Transparent;
        caption.ButtonForegroundColor = _palette.Text;
        caption.ButtonInactiveBackgroundColor = Colors.Transparent;
        caption.ButtonInactiveForegroundColor = _palette.Muted;
        caption.ButtonHoverBackgroundColor = _palette.AccentSoft;
        caption.ButtonHoverForegroundColor = _palette.OnAccentSoft;
        caption.ButtonPressedBackgroundColor = _palette.Accent;
        caption.ButtonPressedForegroundColor = _palette.AccentText;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_window is not null)
            _window.Activated -= OnWindowActivated;
        _uiSettings.ColorValuesChanged -= OnSystemColorsChanged;
        ReleaseBackdrop();
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int valueSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrastInfo { public uint Size, Flags; public nint DefaultScheme; }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint action, uint size, ref HighContrastInfo value, uint flags);
}
