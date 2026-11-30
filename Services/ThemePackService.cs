using System.IO;
using System.Runtime.InteropServices;
using LauncherVI.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace LauncherVI.Services;

internal enum LauncherThemePreviewKind { LauncherIntro, GameLoading }

internal sealed class ThemePackService : ObservableObject, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly ThemeService _theme;
    private readonly NavigationService _navigation;
    private readonly CancellationToken _lifetime;
    private readonly LauncherThemeSoundPlayer _soundPlayer = new();

    private LauncherThemePackStore? _store;
    private IReadOnlyList<LauncherThemePack> _installedPacks = Array.Empty<LauncherThemePack>();
    private LauncherThemePack? _activePack;
    private Window? _window;
    private Grid? _rootGrid;
    private LauncherThemePlayback? _playback;
    private CancellationTokenSource? _previewCancellation;

    private bool _storeUnavailable;
    private bool _launchLoadingScreenOpen;
    private bool _returningFromLaunchLoading;
    private bool _inlineLaunchLoading;
    private bool _playbackHidesChrome;
    private string? _inlineLaunchHint;
    private double? _inlineLaunchProgress;
    private bool _inlineLaunchProgressVisible;
    private string _statusMessage = string.Empty;
    private bool _statusIsError;
    private bool _disposed;

    public ThemePackService(
        LocalizationService localization,
        ThemeService theme,
        NavigationService navigation,
        CancellationToken lifetime)
    {
        _localization = localization;
        _theme = theme;
        _navigation = navigation;
        _lifetime = lifetime;

        InitializeStore();

        _theme.ThemeChanged += OnThemeChanged;
        _localization.LanguageChanged += OnLanguageChanged;
    }

    public event EventHandler? ThemePacksChanged;
    public event EventHandler? LaunchStateChanged;
    public event Action<bool>? PlaybackChromeChanged;

    public IReadOnlyList<LauncherThemePack> InstalledPacks => _installedPacks;
    public LauncherThemePack? ActivePack => _activePack;
    public bool IsLaunchLoadingScreenOpen => _launchLoadingScreenOpen;
    public bool IsInlineLaunchLoading => _inlineLaunchLoading;
    public bool IsLaunchBusy => _launchLoadingScreenOpen || _inlineLaunchLoading;
    public bool IsPlaybackHidingChrome => _playbackHidesChrome;
    public string? InlineLaunchHint => _inlineLaunchHint;
    public double? InlineLaunchProgress => _inlineLaunchProgress;
    public bool InlineLaunchProgressVisible => _inlineLaunchProgressVisible;
    public string StatusMessage => _statusMessage;
    public bool StatusIsError => _statusIsError;

    public static bool HasIntroContent(LauncherThemePack? theme) =>
        theme is not null &&
        (theme.LauncherIntroFrames.Count > 0 || theme.LauncherIntroVideo is not null || theme.SupportsLayeredScenePlayback);

    public static bool HasLoadingContent(LauncherThemePack? theme) =>
        theme is not null &&
        (theme.GameLaunchIntroFrames.Count > 0 || theme.GameLaunchLoopFrames.Count > 0 || theme.SupportsLayeredScenePlayback);

    public void Attach(Window window, Grid rootGrid, LauncherThemePlayback playback)
    {
        _window = window;
        _rootGrid = rootGrid;
        _playback = playback;

        playback.CaptionLanguage = _localization.Language;
        playback.ReturnRequested += OnPlaybackReturnRequested;
        playback.PlaybackPresentationChanged += OnPlaybackPresentationChanged;
        SyncPlaybackState();
    }

    private void InitializeStore()
    {
        try
        {
            var store = new LauncherThemePackStore();
            _store = store;
            try
            {
                _installedPacks = store.LoadInstalled();
            }
            catch (Exception error) when (IsThemeStoreError(error))
            {
                _storeUnavailable = true;
                _installedPacks = Array.Empty<LauncherThemePack>();
            }
        }
        catch (Exception error) when (IsThemeStoreError(error))
        {
            _storeUnavailable = true;
            _store = null;
            _installedPacks = Array.Empty<LauncherThemePack>();
        }

        SyncActiveThemeAndAccent();
        if (_storeUnavailable)
            SetStatus(_localization.Get("themePackInvalidInstalled"), error: true);
    }

    private void OnThemeChanged(object? sender, EventArgs args)
    {
        if (_disposed)
            return;

        SyncActiveThemeAndAccent();
        SyncPlaybackState();
        ThemePacksChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        if (_disposed)
            return;

        if (_playback is not null)
            _playback.CaptionLanguage = _localization.Language;
        ThemePacksChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPlaybackReturnRequested(object? sender, EventArgs args)
    {
        PlaySound("back");
        _ = ReturnFromLaunchLoadingAsync();
    }

    private void OnPlaybackPresentationChanged(bool presenting)
    {
        if (_disposed || _playbackHidesChrome == presenting)
            return;

        _playbackHidesChrome = presenting;
        OnPropertyChanged(nameof(IsPlaybackHidingChrome));
        PlaybackChromeChanged?.Invoke(presenting);
    }

    private void SyncActiveThemeAndAccent()
    {
        var settings = _theme.Settings;
        _activePack = _installedPacks.FirstOrDefault(theme => theme.Id == settings.ActiveThemePackId);
        string? accent = settings.UseThemeColorOverride ? _activePack?.DanmakuAccent : null;
        _theme.SetThemePackAccentOverride(accent);
    }

    private void SyncPlaybackState()
    {
        if (_playback is null)
            return;

        var settings = _theme.Settings;
        string? accent = settings.UseThemeColorOverride ? _activePack?.DanmakuAccent : null;
        _playback.CaptionLanguage = _localization.Language;
        _playback.SetPalette(_theme.Palette, _theme.HighContrast, accent);
        _playback.SetLoadingScale(settings.LoadingStatusBarScalePercent);
    }

    public void RefreshInstalledPacks()
    {
        if (_store is null)
        {
            _installedPacks = Array.Empty<LauncherThemePack>();
            _activePack = null;
            SyncActiveThemeAndAccent();
            SyncPlaybackState();
            NotifyPacksChanged();
            return;
        }

        try
        {
            _installedPacks = _store.LoadInstalled();
            _storeUnavailable = false;
        }
        catch (Exception error) when (IsThemeStoreError(error))
        {
            _installedPacks = Array.Empty<LauncherThemePack>();
            _storeUnavailable = true;
            SetStatus(_localization.Get("themePackInvalidInstalled"), error: true);
        }

        SyncActiveThemeAndAccent();
        SyncPlaybackState();
        NotifyPacksChanged();
    }

    public void SelectActiveThemePack(string? selectedId)
    {
        string? normalizedId = string.IsNullOrWhiteSpace(selectedId) ? null : selectedId;
        var theme = _installedPacks.FirstOrDefault(item => item.Id == normalizedId);
        bool hasIntro = HasIntroContent(theme);
        bool hasColor = theme?.DanmakuAccent is not null;
        bool hasLoading = HasLoadingContent(theme);

        _statusMessage = string.Empty;
        _statusIsError = false;

        _theme.UpdateSettings(_theme.Settings with
        {
            ActiveThemePackId = normalizedId,
            UseLauncherIntro = hasIntro,
            UseThemeColorOverride = hasColor,
            UseGameLoadingScreen = hasLoading,
            SelectedKeySoundProfileId = null
        });
        NotifyPacksChanged();
    }

    public async Task InstallThemePackAsync()
    {
        if (_disposed || _window is null)
            return;

        if (_store is not { } store)
        {
            SetStatus(_localization.Get("themePackInvalidInstalled"), error: true);
            return;
        }

        try
        {
            var picker = new FileOpenPicker(_window.AppWindow.Id);
            picker.FileTypeFilter.Add(".vitheme");
            picker.CommitButtonText = _localization.Get("themePackInstall");
            var selectedFile = await picker.PickSingleFileAsync();
            if (selectedFile is null || _disposed)
                return;

            LauncherThemePack installed = await store.InstallArchiveAsync(selectedFile.Path, _lifetime);
            if (_disposed)
                return;

            RefreshInstalledPacks();
            SetStatus(string.Format(_localization.Get("themePackInstalledFormat"), installed.DisplayName));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (LauncherThemePackAlreadyInstalledException)
        {
            if (!_disposed)
                SetStatus(_localization.Get("themePackInstallConflict"), error: true);
        }
        catch (Exception error) when (IsThemeStoreError(error) || error is InvalidDataException or InvalidOperationException or COMException)
        {
            if (!_disposed)
                SetStatus(_localization.Get("themePackInstallFailed"), error: true);
        }
    }

    public async Task UninstallThemePackAsync(string id)
    {
        if (_disposed || _rootGrid?.XamlRoot is not { } xamlRoot || _store is not { } store)
            return;

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            RequestedTheme = _rootGrid.RequestedTheme,
            CornerRadius = new CornerRadius(_theme.Settings.WindowStyle == AppearanceWindowStyle.Windows11 ? 8 : 0),
            Title = _localization.Get("themePackConfirmRemoveTitle"),
            Content = _localization.Get("themePackConfirmRemoveBody"),
            PrimaryButtonText = _localization.Get("themePackRemove"),
            CloseButtonText = _localization.Get("close"),
            DefaultButton = ContentDialogButton.Close
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || _disposed)
            return;

        try
        {
            bool wasActive = string.Equals(_theme.Settings.ActiveThemePackId, id, StringComparison.Ordinal);
            if (!store.Uninstall(id))
                return;

            if (wasActive)
            {
                _theme.UpdateSettings(_theme.Settings with
                {
                    ActiveThemePackId = null,
                    UseLauncherIntro = false,
                    UseThemeColorOverride = false,
                    UseGameLoadingScreen = false,
                    SelectedKeySoundProfileId = null
                });
            }

            RefreshInstalledPacks();
            SetStatus(_localization.Get("themePackRemoved"));
        }
        catch (Exception error) when (IsThemeStoreError(error) || error is InvalidDataException)
        {
            if (!_disposed)
                SetStatus(_localization.Get("themePackInstallFailed"), error: true);
        }
    }

    public async Task PreviewThemeAsync(LauncherThemePreviewKind kind)
    {
        if (_disposed || _playback is null || IsLaunchBusy || _activePack is not { } theme)
            return;

        if (_navigation.IsSettingsOpen)
        {
            _navigation.CloseSettings();
            if (!_theme.ReduceMotion)
                await Task.Delay(260);
        }

        if (_disposed || IsLaunchBusy || _activePack is null)
            return;

        theme = _activePack;
        if (kind == LauncherThemePreviewKind.LauncherIntro)
        {
            if (!HasIntroContent(theme))
                return;

            await _playback.PlayLauncherIntroAsync(theme, _localization.Get, _theme.ReduceMotion);
            return;
        }

        await ShowGameLoadingPreviewAsync(theme);
    }

    public async Task PlayStartupIntroAsync(bool hasProtocolActivation)
    {
        if (_disposed || _playback is null || hasProtocolActivation || _navigation.IsSettingsOpen ||
            !_theme.Settings.UseLauncherIntro || _activePack is not { } theme || !HasIntroContent(theme))
            return;

        await _playback.PlayLauncherIntroAsync(theme, _localization.Get, _theme.ReduceMotion);
    }

    public async Task BeginGameLaunchLoadingAsync()
    {
        if (_disposed || IsLaunchBusy)
            return;

        if (_activePack is not { } theme || !_theme.Settings.UseGameLoadingScreen || _playback is null)
        {
            _inlineLaunchLoading = true;
            _inlineLaunchHint = null;
            _inlineLaunchProgress = null;
            _inlineLaunchProgressVisible = false;
            NotifyLaunchStateChanged();
            return;
        }

        _launchLoadingScreenOpen = true;
        _inlineLaunchHint = null;
        _inlineLaunchProgress = null;
        _inlineLaunchProgressVisible = false;
        NotifyLaunchStateChanged();

        bool attached = await _playback.ShowGameLaunchAsync(
            theme,
            _localization.Get,
            _theme.ReduceMotion,
            _theme.Settings.LoadingStatusBarScalePercent);

        if (!attached && !_disposed)
        {
            _launchLoadingScreenOpen = false;
            _inlineLaunchLoading = true;
            NotifyLaunchStateChanged();
        }
    }

    public void SetGameLaunchLoadingStatus(string? information, double? percentage = null)
    {
        var layout = _activePack?.LoadingTextLayout ?? LauncherThemeLoadingTextLayout.Vi;
        if (_launchLoadingScreenOpen && _playback is not null)
        {
            _playback.SetLoadingStatus(information, percentage);
            return;
        }

        if (_inlineLaunchLoading)
        {
            string caption = LauncherThemePlayback.FormatLoadingStatus(layout, information, percentage, _localization.Get);
            _inlineLaunchHint = string.IsNullOrWhiteSpace(information) ? null : caption;
            _inlineLaunchProgress = percentage is { } value ? Math.Clamp(value, 0, 100) : null;
            _inlineLaunchProgressVisible = true;
            NotifyLaunchStateChanged();
        }
    }

    public bool TryHandleInlineLaunchBackKey(VirtualKey key)
    {
        if (!_inlineLaunchLoading || key is not (VirtualKey.Escape or VirtualKey.Back))
            return false;

        PlaySound("back");
        _ = ReturnFromLaunchLoadingAsync();
        return true;
    }

    public async Task ReturnFromLaunchLoadingAsync()
    {
        if (_inlineLaunchLoading)
        {
            _inlineLaunchLoading = false;
            _inlineLaunchHint = null;
            _inlineLaunchProgress = null;
            _inlineLaunchProgressVisible = false;
            NotifyLaunchStateChanged();
            return;
        }

        if (!_launchLoadingScreenOpen || _returningFromLaunchLoading)
            return;

        _returningFromLaunchLoading = true;
        _previewCancellation?.Cancel();
        _previewCancellation?.Dispose();
        _previewCancellation = null;

        if (_playback is not null)
            await _playback.HideAsync();

        _launchLoadingScreenOpen = false;
        _returningFromLaunchLoading = false;
        if (!_disposed)
            NotifyLaunchStateChanged();
    }

    public void PlaySound(string actionId)
    {
        if (!_disposed && _theme.Settings.SelectedKeySoundProfileId is { } profileId)
            _soundPlayer.Play(_activePack, profileId, actionId);
    }

    private async Task ShowGameLoadingPreviewAsync(LauncherThemePack theme)
    {
        if (_disposed || _playback is null || IsLaunchBusy)
            return;

        _launchLoadingScreenOpen = true;
        NotifyLaunchStateChanged();

        _previewCancellation?.Cancel();
        _previewCancellation?.Dispose();
        _previewCancellation = new CancellationTokenSource();
        CancellationToken cancellation = _previewCancellation.Token;

        bool attached = await _playback.ShowGameLaunchAsync(
            theme,
            _localization.Get,
            _theme.ReduceMotion,
            _theme.Settings.LoadingStatusBarScalePercent);

        if (_disposed || cancellation.IsCancellationRequested)
            return;

        if (!attached)
        {
            await ReturnFromLaunchLoadingAsync();
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(12), cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }

        if (!cancellation.IsCancellationRequested && !_disposed)
            await ReturnFromLaunchLoadingAsync();
    }

    private void SetStatus(string message, bool error = false)
    {
        _statusMessage = message;
        _statusIsError = error;
        NotifyPacksChanged();
    }

    private void NotifyPacksChanged()
    {
        OnAllPropertiesChanged();
        ThemePacksChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyLaunchStateChanged()
    {
        OnAllPropertiesChanged();
        LaunchStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsThemeStoreError(Exception error) => error is LauncherThemePackStoreException or IOException or
        UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _theme.ThemeChanged -= OnThemeChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        if (_playback is not null)
        {
            _playback.ReturnRequested -= OnPlaybackReturnRequested;
            _playback.PlaybackPresentationChanged -= OnPlaybackPresentationChanged;
            _playback.DisposePlayback();
            _playback = null;
        }
        _previewCancellation?.Cancel();
        _previewCancellation?.Dispose();
        _previewCancellation = null;
        _soundPlayer.Dispose();
    }
}
