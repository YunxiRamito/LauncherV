using System.Runtime.InteropServices;
using LauncherVI.Services;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;

namespace LauncherVI.Views;

public sealed partial class ShellWindow : Window
{
    private const int DefaultDipWidth = 1180;
    private const int DefaultDipHeight = 720;
    private const int MinDipWidth = 760;
    private const int MinDipHeight = 500;

    private readonly AppServices _services;
    private AppRoute? _renderedRoute;
    private bool _hasProtocolActivation;
    private bool _customTitleBarRegistered;
    private bool _playbackHidesChrome;
    private bool _closed;

    public ShellWindow()
    {
        InitializeComponent();
        _services = AppServices.Current;
        _services.RequestCloseWindow = Close;

        Title = $"Launcher VI · v{LauncherBuildInfo.DisplayVersion}";
        VersionBadgeText.Text = "v" + LauncherBuildInfo.DisplayVersion;

        ConfigureWindowChrome();
        ConfigureInitialBounds();

        _services.Navigation.NavigationChanged += OnNavigationChanged;
        _services.Localization.LanguageChanged += OnLanguageChanged;
        _services.Account.AccountChanged += OnAccountChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.ThemePacks.PlaybackChromeChanged += OnPlaybackChromeChanged;
        SettingsHost.OverlayClosed += OnSettingsOverlayClosed;

        RootGrid.Loaded += OnRootLoaded;
        RootGrid.SizeChanged += OnRootSizeChanged;
        RootGrid.PreviewKeyDown += OnRootPreviewKeyDown;
        AppTitleBar.Loaded += (_, _) => UpdateCaptionInset();
        AppTitleBar.SizeChanged += (_, _) => UpdateCaptionInset();

        Closed += (_, _) =>
        {
            _closed = true;
            _services.Navigation.NavigationChanged -= OnNavigationChanged;
            _services.Localization.LanguageChanged -= OnLanguageChanged;
            _services.Account.AccountChanged -= OnAccountChanged;
            _services.Theme.ThemeChanged -= OnThemeChanged;
            _services.ThemePacks.PlaybackChromeChanged -= OnPlaybackChromeChanged;
            SettingsHost.OverlayClosed -= OnSettingsOverlayClosed;
            _services.Dispose();
        };

        ApplyLocalization();
        UpdateAccountAvatar();
    }

    internal void HandleProtocolActivation(LauncherProtocolActivation activation)
    {
        _hasProtocolActivation = true;
        if (activation != LauncherProtocolActivation.Account)
            return;

        if (RootGrid.IsLoaded)
            _services.Navigation.NavigateToSettings(SettingsSection.Account);
        else
            RootGrid.Loaded += OnProtocolLoaded;
    }

    private void OnProtocolLoaded(object sender, RoutedEventArgs args)
    {
        RootGrid.Loaded -= OnProtocolLoaded;
        _services.Navigation.NavigateToSettings(SettingsSection.Account);
    }

    private void OnRootLoaded(object sender, RoutedEventArgs args)
    {
        RootGrid.Loaded -= OnRootLoaded;
        _services.AttachWindow(this, RootGrid);
        _services.ThemePacks.Attach(this, RootGrid, ThemePlayback);
        UpdateCaptionInset();
        RenderCurrentRoute(initial: true);
        _ = _services.ThemePacks.PlayStartupIntroAsync(_hasProtocolActivation);
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs args)
    {
        VersionBadge.Visibility = args.NewSize.Width >= 520 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRootPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Handled)
            return;

        if (!args.KeyStatus.WasKeyDown && _services.ThemePacks.TryHandleInlineLaunchBackKey(args.Key))
        {
            args.Handled = true;
            return;
        }

        if (SettingsHost.TryHandleBackKey(args.Key))
            args.Handled = true;
    }

    private void OnSettingsOverlayClosed(object? sender, EventArgs args)
    {
        if (_closed)
            return;

        ContentFrame.IsHitTestVisible = !_playbackHidesChrome;

        // Restore focus cleanly without triggering a lingering keyboard focus ring on SettingsNavButton.
        Button activeNav = _services.Navigation.CurrentRoute switch
        {
            AppRoute.Repositories => ReposNavButton,
            AppRoute.SavesAndPaths => SavesNavButton,
            _ => HomeNavButton
        };
        activeNav.Focus(FocusState.Programmatic);
    }

    private void OnPlaybackChromeChanged(bool hideChrome)
    {
        if (_closed || _playbackHidesChrome == hideChrome)
            return;

        _playbackHidesChrome = hideChrome;
        if (hideChrome)
        {
            ApplyPlaybackChromeState(hidden: true);
            return;
        }

        // Restore after the playback layer finishes tearing down its XAML tree.
        _ = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_closed && !_playbackHidesChrome)
                ApplyPlaybackChromeState(hidden: false);
        });
    }

    private void ApplyPlaybackChromeState(bool hidden)
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
            return;

        if (hidden)
        {
            ContentFrame.IsHitTestVisible = false;
            NavRail.IsHitTestVisible = false;
            TitleBarContainer.Visibility = Visibility.Collapsed;
            NavRail.Visibility = Visibility.Collapsed;
            if (_customTitleBarRegistered)
            {
                SetTitleBar(null);
                _customTitleBarRegistered = false;
            }
            if (presenter.HasTitleBar || !presenter.HasBorder)
                presenter.SetBorderAndTitleBar(true, false);
            return;
        }

        if (!presenter.HasTitleBar || !presenter.HasBorder)
            presenter.SetBorderAndTitleBar(true, true);

        NavRail.Visibility = Visibility.Visible;
        NavRail.IsHitTestVisible = true;
        ContentFrame.IsHitTestVisible = !_services.Navigation.IsSettingsOpen;

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            TitleBarContainer.Visibility = Visibility.Visible;
            if (!ExtendsContentIntoTitleBar)
                ExtendsContentIntoTitleBar = true;
            if (!_customTitleBarRegistered)
            {
                SetTitleBar(AppTitleBar);
                _customTitleBarRegistered = true;
            }
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            _services.Theme.ApplyTitleBarColors();
        }
        else
        {
            TitleBarContainer.Visibility = Visibility.Collapsed;
        }
        UpdateCaptionInset();
    }

    private void ConfigureWindowChrome()
    {
        double scale = GetWindowDpiScale();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)Math.Round(MinDipWidth * scale);
            presenter.PreferredMinimumHeight = (int)Math.Round(MinDipHeight * scale);
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
        }

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            _customTitleBarRegistered = true;
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }
        else
        {
            TitleBarContainer.Visibility = Visibility.Collapsed;
        }
    }

    private void ConfigureInitialBounds()
    {
        double scale = GetWindowDpiScale();
        int desiredWidth = (int)Math.Round(DefaultDipWidth * scale);
        int desiredHeight = (int)Math.Round(DefaultDipHeight * scale);
        int minWidth = (int)Math.Round(MinDipWidth * scale);
        int minHeight = (int)Math.Round(MinDipHeight * scale);

        try
        {
            var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            var workArea = display.WorkArea;
            int maxWidth = Math.Max(minWidth, workArea.Width - 64);
            int maxHeight = Math.Max(minHeight, workArea.Height - 64);
            int width = Math.Min(desiredWidth, maxWidth);
            int height = Math.Min(desiredHeight, maxHeight);
            int x = workArea.X + Math.Max(0, (workArea.Width - width) / 2);
            int y = workArea.Y + Math.Max(0, (workArea.Height - height) / 2);
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
        catch
        {
            AppWindow.Resize(new SizeInt32(desiredWidth, desiredHeight));
        }
    }

    private double GetWindowDpiScale()
    {
        nint hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);
        uint dpi = hwnd != 0 ? GetDpiForWindow(hwnd) : 96;
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetDpiForWindow(nint hwnd);

    private void UpdateCaptionInset()
    {
        if (!ExtendsContentIntoTitleBar || AppTitleBar.XamlRoot is not { } root || root.RasterizationScale <= 0)
            return;

        double rightInset = AppWindow.TitleBar.RightInset / root.RasterizationScale;
        RightCaptionInset.Width = new GridLength(Math.Max(0, rightInset));
    }

    private void OnNavigationChanged(object? sender, EventArgs args)
    {
        if (!_closed)
            RenderCurrentRoute(initial: false);
    }

    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        if (!_closed)
            ApplyLocalization();
    }

    private void OnAccountChanged(object? sender, EventArgs args)
    {
        if (!_closed)
            UpdateAccountAvatar();
    }

    private void OnThemeChanged(object? sender, EventArgs args)
    {
        if (!_closed)
            UpdateNavSelectionVisuals();
    }

    private void ApplyLocalization()
    {
        var loc = _services.Localization;
        SetNavLabel(HomeNavButton, HomeNavLabel, loc.Get("navHome"));
        SetNavLabel(ReposNavButton, ReposNavLabel, loc.Get("navRepositories"));
        SetNavLabel(SavesNavButton, SavesNavLabel, loc.Get("navSavesPaths"));
        SetNavLabel(SettingsNavButton, SettingsNavLabel, loc.Get("navSettings"));

        string accountMenu = loc.Get("accountMenu");
        AutomationProperties.SetName(RailAvatarButton, accountMenu);
        ToolTipService.SetToolTip(RailAvatarButton, _services.Account.IsSignedIn
            ? _services.Account.DisplayNickname
            : loc.Get("homeSignInHint"));

        RailSignInItem.Text = loc.Get("accountMenuSignIn");
        RailAccountItem.Text = loc.Get("accountMenuOpen");
        RailPersonalCenterItem.Text = loc.Get("accountMenuPersonalCenter");
        RailSignOutItem.Text = loc.Get("accountMenuSignOut");
    }

    private static void SetNavLabel(Button button, TextBlock label, string text)
    {
        label.Text = text;
        AutomationProperties.SetName(button, text);
        ToolTipService.SetToolTip(button, text);
    }

    private void UpdateAccountAvatar()
    {
        var account = _services.Account;
        RailAvatarPicture.ProfilePicture = account.IsSignedIn ? account.Avatar : null;
        RailAvatarPicture.DisplayName = account.IsSignedIn ? account.DisplayNickname : string.Empty;
        RailAvatarPicture.Initials = account.IsSignedIn ? account.DisplayInitials : string.Empty;
        RailAvatarOnlineDot.Visibility = account.IsSignedIn ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(RailAvatarButton, account.IsSignedIn
            ? account.DisplayNickname
            : _services.Localization.Get("homeSignInHint"));
    }

    private void RenderCurrentRoute(bool initial)
    {
        var nav = _services.Navigation;
        var route = nav.CurrentRoute;
        UpdateNavSelectionVisuals();

        if (_renderedRoute != route)
        {
            _renderedRoute = route;
            Type targetPage = route switch
            {
                AppRoute.Repositories => typeof(RepositoriesPage),
                AppRoute.SavesAndPaths => typeof(SavesAndPathsPage),
                _ => typeof(HomePage)
            };

            NavigationTransitionInfo transition = initial || _services.Theme.ReduceMotion
                ? new SuppressNavigationTransitionInfo()
                : new EntranceNavigationTransitionInfo();

            ContentFrame.Navigate(targetPage, null, transition);
        }

        ContentFrame.IsHitTestVisible = !nav.IsSettingsOpen && !_playbackHidesChrome;
        SettingsHost.SyncWithNavigation();
    }

    private void UpdateNavSelectionVisuals()
    {
        var nav = _services.Navigation;
        var route = nav.CurrentRoute;
        bool settingsOpen = nav.IsSettingsOpen;

        var accentSoft = (Brush)Application.Current.Resources["AppAccentSoftBrush"];
        var onAccentSoft = (Brush)Application.Current.Resources["AppOnAccentSoftBrush"];
        var muted = (Brush)Application.Current.Resources["AppTextSecondaryBrush"];
        var transparent = new SolidColorBrush(Colors.Transparent);

        ApplyNavItemState(HomeNavButton, HomeIndicator, !settingsOpen && route == AppRoute.Home, accentSoft, onAccentSoft, muted, transparent);
        ApplyNavItemState(ReposNavButton, ReposIndicator, !settingsOpen && route == AppRoute.Repositories, accentSoft, onAccentSoft, muted, transparent);
        ApplyNavItemState(SavesNavButton, SavesIndicator, !settingsOpen && route == AppRoute.SavesAndPaths, accentSoft, onAccentSoft, muted, transparent);
        ApplyNavItemState(SettingsNavButton, SettingsIndicator, settingsOpen, accentSoft, onAccentSoft, muted, transparent);
    }

    private static void ApplyNavItemState(
        Button button,
        Border indicator,
        bool selected,
        Brush selectedBg,
        Brush selectedFg,
        Brush normalFg,
        Brush transparent)
    {
        indicator.Opacity = selected ? 1 : 0;
        button.Background = selected ? selectedBg : transparent;
        button.Foreground = selected ? selectedFg : normalFg;
    }

    private void NavHome_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        _services.Navigation.Navigate(AppRoute.Home);
    }

    private void NavRepositories_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        _services.Navigation.Navigate(AppRoute.Repositories);
    }

    private void NavSaves_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        _services.Navigation.Navigate(AppRoute.SavesAndPaths);
    }

    private void NavSettings_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound(_services.Navigation.IsSettingsOpen ? "back" : "selected");
        _services.Navigation.ToggleSettings();
    }

    private void RailAvatarMenu_Opening(object? sender, object args)
    {
        bool signedIn = _services.Account.IsSignedIn;
        RailSignInItem.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
        RailAccountItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        RailPersonalCenterItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        RailSignOutSeparator.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        RailSignOutItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RailSignInItem_Click(object sender, RoutedEventArgs args)
    {
        RailAvatarMenu.Hide();
        _services.Navigation.NavigateToSettings(SettingsSection.Account);
        if (!_services.Account.IsSignedIn && !_services.Account.IsSigningIn)
            _ = _services.Account.StartSignInAsync();
    }

    private void RailAccountItem_Click(object sender, RoutedEventArgs args)
    {
        RailAvatarMenu.Hide();
        _services.Navigation.NavigateToSettings(SettingsSection.Account);
    }

    private async void RailPersonalCenterItem_Click(object sender, RoutedEventArgs args)
    {
        RailAvatarMenu.Hide();
        await _services.Account.OpenPersonalCenterAsync();
    }

    private void RailSignOutItem_Click(object sender, RoutedEventArgs args)
    {
        RailAvatarMenu.Hide();
        _services.Account.SignOut();
    }
}
