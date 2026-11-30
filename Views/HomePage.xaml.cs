using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using Windows.System;
using Color = Windows.UI.Color;

namespace LauncherVI.Views;

public sealed partial class HomePage : Page
{
    private enum DashboardCardKind { Progress, Timeline, Archive }

    private readonly AppServices _services = AppServices.Current;
    private readonly List<Control> _spatialControls = new();
    private readonly Dictionary<DashboardCardKind, LauncherDashboardCard> _dashboardCards = new();
    private readonly Dictionary<LauncherDashboardCard, int> _dashboardCardExits = new();

    private Storyboard? _greetingProfileTransition;
    private bool _greetingProfileHasIdentity;
    private int _dashboardCardExitGeneration;
    private bool _compactLayout;
    private bool _suppressRepoSelection;
    private bool _entrancePlayed;

    public HomePage()
    {
        InitializeComponent();
        ConfigureSpatialNavigation();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnAnyChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Config.ConfigChanged += OnConfigChanged;
        _services.Config.BackdropChanged += OnBackdropChanged;
        _services.Account.AccountChanged += OnAccountChanged;
        _services.Presence.PropertyChanged += OnPresenceChanged;
        _services.Dashboard.DashboardChanged += OnDashboardChanged;
        _services.ThemePacks.LaunchStateChanged += OnLaunchStateChanged;

        ApplyLocalization();
        ApplyStageAppearance();
        SyncRepositories();
        SyncAccount();
        SyncPresence();
        SyncDashboard();
        SyncLaunchState();
        UpdateResponsiveLayout(ActualWidth, ActualHeight);
        UpdateFocusTargets();

        if (!_entrancePlayed)
        {
            _entrancePlayed = true;
            if (_services.Theme.ReduceMotion)
            {
                GreetingPanel.Opacity = 1;
                ControlPanel.Opacity = 1;
            }
            else
            {
                AnimateEntrance(GreetingPanel, TimeSpan.FromMilliseconds(80));
                AnimateEntrance(ControlPanel, TimeSpan.FromMilliseconds(140));
            }
        }
        else
        {
            GreetingPanel.Opacity = 1;
            ControlPanel.Opacity = 1;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnAnyChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Config.ConfigChanged -= OnConfigChanged;
        _services.Config.BackdropChanged -= OnBackdropChanged;
        _services.Account.AccountChanged -= OnAccountChanged;
        _services.Presence.PropertyChanged -= OnPresenceChanged;
        _services.Dashboard.DashboardChanged -= OnDashboardChanged;
        _services.ThemePacks.LaunchStateChanged -= OnLaunchStateChanged;
    }

    private void OnAnyChanged(object? sender, EventArgs args)
    {
        ApplyLocalization();
        SyncAccount();
        SyncPresence();
        SyncDashboard();
        SyncLaunchState();
    }

    private void OnThemeChanged(object? sender, EventArgs args)
    {
        ApplyStageAppearance();
        ApplyDashboardCardsPalette();
    }

    private void OnConfigChanged(object? sender, EventArgs args) => SyncRepositories();
    private void OnBackdropChanged(object? sender, EventArgs args) => ApplyStageAppearance();
    private void OnAccountChanged(object? sender, EventArgs args) => SyncAccount();
    private void OnPresenceChanged(object? sender, PropertyChangedEventArgs args) => SyncPresence();
    private void OnDashboardChanged(object? sender, EventArgs args) => SyncDashboard();
    private void OnLaunchStateChanged(object? sender, EventArgs args) => SyncLaunchState();

    private void ApplyLocalization()
    {
        var loc = _services.Localization;
        RepositoryComboBox.PlaceholderText = loc.Get("repository");
        AutomationProperties.SetName(RepositoryComboBox, RepositoryComboBox.PlaceholderText);

        AutomationProperties.SetName(SettingsButton, loc.Get("settings"));
        ToolTipService.SetToolTip(SettingsButton, loc.Get("settings"));

        AutomationProperties.SetName(MoreButton, loc.Get("more"));
        ToolTipService.SetToolTip(MoreButton, loc.Get("more"));
        MoreEmptyText.Text = loc.Get("moreEmpty");

        string accountMenu = loc.Get("accountMenu");
        AutomationProperties.SetName(GreetingAvatarButton, accountMenu);
        ToolTipService.SetToolTip(GreetingAvatarButton, accountMenu);
        GreetingSignInItem.Text = loc.Get("accountMenuSignIn");
        GreetingAccountItem.Text = loc.Get("accountMenuOpen");
        GreetingPersonalCenterItem.Text = loc.Get("accountMenuPersonalCenter");
        GreetingSignOutItem.Text = loc.Get("accountMenuSignOut");

        SyncLaunchState();
    }

    private void ApplyStageAppearance()
    {
        var palette = _services.Theme.Palette;
        bool highContrast = _services.Theme.HighContrast;
        bool translucent = _services.Theme.HasTranslucentBackdrop;
        bool rounded = _services.Theme.Settings.WindowStyle == AppearanceWindowStyle.Windows11;

        var controlRadius = new CornerRadius(rounded ? 7 : 0);
        var overlayRadius = new CornerRadius(rounded ? 8 : 0);
        RepositoryComboBox.CornerRadius = controlRadius;
        SettingsButton.CornerRadius = controlRadius;
        LaunchButton.CornerRadius = controlRadius;
        MoreButton.CornerRadius = controlRadius;
        GreetingAvatarButton.CornerRadius = new CornerRadius(rounded ? 32 : 0);

        MoreFlyout.FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter))
        {
            Setters = { new Setter(Control.CornerRadiusProperty, overlayRadius) }
        };

        // Keep primary launch button hover/pressed colors synced with active accent.
        SetButtonResource("ButtonBackgroundPointerOver", highContrast ? palette.Accent :
            LauncherPalette.Mix(palette.Accent, palette.AccentText, 0.06));
        SetButtonResource("ButtonBackgroundPressed", highContrast ? palette.Accent :
            LauncherPalette.Mix(palette.Accent, palette.AccentText, 0.12));
        SetButtonResource("ButtonForegroundPointerOver", palette.AccentText);
        SetButtonResource("ButtonForegroundPressed", palette.AccentText);

        string configured = _services.Config.Configuration.Background.Color;
        bool hasColor = !highContrast &&
            !string.Equals(configured, "#FFF7FA", StringComparison.OrdinalIgnoreCase) &&
            LauncherPalette.TryParseColor(configured, out _);
        var baseColor = palette.Background;
        if (hasColor && LauncherPalette.TryParseColor(configured, out var color))
            baseColor = LauncherPalette.Mix(palette.Background, color, palette.IsDark ? 0.22 : 0.4);

        Stage.Background = !hasColor
            ? null
            : new SolidColorBrush(!translucent ? baseColor : LauncherPalette.WithAlpha(baseColor, 145));

        BackdropImage.Source = _services.Config.BackdropImage;
        bool showImage = !highContrast && BackdropImage.Source is not null;
        BackdropLayer.Visibility = BackdropWash.Visibility = showImage ? Visibility.Visible : Visibility.Collapsed;
        BackdropWash.Fill = new SolidColorBrush(LauncherPalette.WithAlpha(baseColor, palette.IsDark ? (byte)210 : (byte)184));
    }

    private void SetButtonResource(string key, Color color)
    {
        if (LaunchButton.Resources[key] is SolidColorBrush brush)
            brush.Color = color;
    }

    private void SyncRepositories()
    {
        GreetingText.Text = _services.Config.GreetingText;

        if (RepositoryComboBox.IsDropDownOpen)
            return;

        _suppressRepoSelection = true;
        try
        {
            string? selectedId = _services.Config.SelectedRepositoryId;
            RepositoryComboBox.Items.Clear();
            foreach (var repo in _services.Config.EnabledRepositories)
            {
                var item = new ComboBoxItem { Content = repo.Name, Tag = repo.Id };
                RepositoryComboBox.Items.Add(item);
                if (string.Equals(repo.Id, selectedId, StringComparison.Ordinal))
                    RepositoryComboBox.SelectedItem = item;
            }
        }
        finally
        {
            _suppressRepoSelection = false;
        }

        UpdateLaunchHint();
    }

    private void SyncLaunchState()
    {
        var packs = _services.ThemePacks;
        var loc = _services.Localization;
        bool starting = packs.IsLaunchBusy;

        if (starting && LaunchButton.FocusState != FocusState.Unfocused)
            RepositoryComboBox.Focus(FocusState.Programmatic);

        LaunchButton.IsEnabled = !starting;
        LaunchLabel.Text = loc.Get(starting ? "themeLoadingInlineLabel" : "launch");
        AutomationProperties.SetName(LaunchButton, LaunchLabel.Text);

        if (starting)
        {
            SetLaunchHint(packs.InlineLaunchHint);
            if (packs.InlineLaunchProgressVisible)
            {
                LaunchProgressBar.IsIndeterminate = packs.InlineLaunchProgress is null;
                if (packs.InlineLaunchProgress is { } pct)
                    LaunchProgressBar.Value = pct;
                LaunchProgressBar.Visibility = Visibility.Visible;
            }
            else
            {
                LaunchProgressBar.IsIndeterminate = false;
                LaunchProgressBar.Value = 0;
                LaunchProgressBar.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            LaunchProgressBar.IsIndeterminate = false;
            LaunchProgressBar.Value = 0;
            LaunchProgressBar.Visibility = Visibility.Collapsed;
            UpdateLaunchHint();
        }
    }

    private void UpdateLaunchHint()
    {
        if (_services.ThemePacks.IsLaunchBusy)
            return;

        SetLaunchHint(_services.Config.SelectedRepository is null
            ? _services.Localization.Get("chooseRepository")
            : null);
    }

    private void SetLaunchHint(string? value)
    {
        LaunchHint.Text = value ?? string.Empty;
        LaunchHint.Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SyncAccount()
    {
        var account = _services.Account;
        var loc = _services.Localization;
        bool hasIdentity = account.IsSignedIn && account.Account is { Uid: > 0 };

        GreetingIdentity.Visibility = account.IsSignedIn ? Visibility.Visible : Visibility.Collapsed;
        NicknameText.Text = account.DisplayNickname;

        NicknameBadgesPanel.ItemsSource = account.WornBadges;
        NicknameBadgesPanel.Visibility = account.WornBadges.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        GreetingAvatar.ProfilePicture = hasIdentity ? account.Avatar : null;
        GreetingAvatar.DisplayName = hasIdentity ? account.DisplayNickname : string.Empty;
        GreetingAvatar.Initials = hasIdentity ? account.DisplayInitials : string.Empty;

        GreetingUidText.Text = hasIdentity && account.Account is { } profile
            ? string.Format(loc.CurrentCulture, loc.Get("greetingUid"), profile.Uid.ToString(CultureInfo.InvariantCulture))
            : loc.Get("greetingSignedOut");

        if (_greetingProfileHasIdentity != hasIdentity)
        {
            _greetingProfileHasIdentity = hasIdentity;
            if (!_services.Theme.ReduceMotion && GreetingProfileRow.IsLoaded)
            {
                _greetingProfileTransition?.Stop();
                var storyboard = new Storyboard { FillBehavior = FillBehavior.Stop };
                foreach (var target in new FrameworkElement[] { GreetingAvatar, GreetingUidText })
                {
                    var fade = new DoubleAnimation
                    {
                        From = 0.45,
                        To = 1,
                        Duration = TimeSpan.FromMilliseconds(220),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(fade, target);
                    Storyboard.SetTargetProperty(fade, "Opacity");
                    storyboard.Children.Add(fade);
                }
                _greetingProfileTransition = storyboard;
                storyboard.Begin();
            }
        }

        FitNicknameColumn(GreetingPanel.ActualWidth);
    }

    private void SyncPresence()
    {
        var presence = _services.Presence;
        var loc = _services.Localization;

        string? formatted = presence.OnlineCount?.ToString("N0", loc.CurrentCulture);
        string label = formatted is null ? "—" : string.Format(loc.CurrentCulture, loc.Get("greetingOnlineCount"), formatted);
        string description = formatted is null
            ? loc.Get(presence.IsLoading ? "greetingOnlineLoading" : "greetingOnlineUnavailable")
            : string.Format(loc.CurrentCulture, loc.Get("greetingOnlineDescription"), formatted);

        var brush = (Brush)Application.Current.Resources[
            presence.OnlineCount.HasValue ? "AppOnlineBrush" : "AppTextSecondaryBrush"];
        bool changed = GreetingPresenceText.Text != label || !ReferenceEquals(GreetingPresenceDot.Fill, brush);
        GreetingPresenceText.Text = label;
        GreetingPresenceDot.Fill = brush;
        AutomationProperties.SetName(GreetingPresenceText, description);
        ToolTipService.SetToolTip(GreetingPresenceRow, description);

        if (changed && GreetingPresenceRow.IsLoaded && !_services.Theme.ReduceMotion)
            AnimateEntrance(GreetingPresenceRow, TimeSpan.Zero);
    }

    private void SyncDashboard()
    {
        var dashboard = _services.Dashboard;
        var options = dashboard.Options;
        var snapshot = dashboard.Snapshot;

        if (options.AnyEnabled)
            DashboardCardsHost.Visibility = Visibility.Visible;

        SyncDashboardCard(DashboardCardKind.Progress, options.ShowProjectProgress, 0, snapshot);
        SyncDashboardCard(DashboardCardKind.Timeline, options.ShowNewsTimeline, 65, snapshot);
        SyncDashboardCard(DashboardCardKind.Archive, options.ShowEngineeringArchive, 130, snapshot);
        LayoutDashboardCards();

        if (!options.AnyEnabled && DashboardCardsPanel.Children.Count == 0)
            DashboardCardsHost.Visibility = Visibility.Collapsed;
    }

    private void SyncDashboardCard(DashboardCardKind kind, bool enabled, int delayMs, LauncherDashboardCardsSnapshot? snapshot)
    {
        bool reduceMotion = _services.Theme.ReduceMotion;
        if (enabled)
        {
            if (!_dashboardCards.TryGetValue(kind, out var card))
            {
                card = new LauncherDashboardCard
                {
                    Width = DashboardCardsPanel.ActualWidth > 0 ? DashboardCardsPanel.ActualWidth : 365,
                    Height = 112,
                    IsTabStop = false,
                    IsHitTestVisible = false
                };
                SetDashboardCardContent(card, kind, snapshot);
                _dashboardCards.Add(kind, card);
                DashboardCardsPanel.Children.Add(card);
                ApplyDashboardCardPalette(card);
                card.AnimateIn(reduceMotion, delayMs);
            }
            else
            {
                bool revived = _dashboardCardExits.Remove(card);
                bool changed = SetDashboardCardContent(card, kind, snapshot);
                if (revived)
                    card.AnimateIn(reduceMotion, 0);
                else if (changed)
                    card.AnimateChange(reduceMotion);
            }
            return;
        }

        if (!_dashboardCards.TryGetValue(kind, out var existing) || _dashboardCardExits.ContainsKey(existing))
            return;

        int exitGeneration = ++_dashboardCardExitGeneration;
        _dashboardCardExits[existing] = exitGeneration;
        existing.AnimateOut(reduceMotion, () => CompleteDashboardCardExit(kind, existing, exitGeneration));
    }

    private void CompleteDashboardCardExit(DashboardCardKind kind, LauncherDashboardCard card, int generation)
    {
        if (!_dashboardCardExits.TryGetValue(card, out int currentGeneration) || currentGeneration != generation ||
            IsDashboardCardEnabled(kind))
            return;

        _dashboardCardExits.Remove(card);
        DashboardCardsPanel.Children.Remove(card);
        _dashboardCards.Remove(kind);
        if (_services.Dashboard.Options.AnyEnabled)
            LayoutDashboardCards();
        else if (DashboardCardsPanel.Children.Count == 0)
            DashboardCardsHost.Visibility = Visibility.Collapsed;
    }

    private bool IsDashboardCardEnabled(DashboardCardKind kind)
    {
        var opts = _services.Dashboard.Options;
        return kind switch
        {
            DashboardCardKind.Progress => opts.ShowProjectProgress,
            DashboardCardKind.Timeline => opts.ShowNewsTimeline,
            DashboardCardKind.Archive => opts.ShowEngineeringArchive,
            _ => false
        };
    }

    private bool SetDashboardCardContent(LauncherDashboardCard card, DashboardCardKind kind, LauncherDashboardCardsSnapshot? snapshot)
    {
        var loc = _services.Localization;
        var culture = loc.CurrentCulture;
        string stale = snapshot?.IsStale == true ? loc.Get("dashboardStale") : string.Empty;
        string title;
        string primary;
        string detail;
        string glyph;
        bool compactPrimary;

        switch (kind)
        {
            case DashboardCardKind.Progress:
                title = loc.Get("dashboardCardProgress");
                primary = snapshot?.ProgressScore is decimal score
                    ? $"{score.ToString("0.#", culture)}%"
                    : loc.Get("dashboardProgressUnavailable");
                detail = snapshot?.FurthestMilestone ??
                    (snapshot?.RankedCount is int ranked ? loc.Format("dashboardRankedCount", ranked.ToString("N0", culture)) : string.Empty);
                glyph = "\uE9D9";
                compactPrimary = false;
                break;
            case DashboardCardKind.Timeline:
                title = loc.Get("dashboardCardTimeline");
                primary = snapshot?.LatestNews?.Title ?? loc.Get("dashboardTimelineUnavailable");
                detail = snapshot?.LatestNews?.Date ?? string.Empty;
                glyph = "\uE787";
                compactPrimary = true;
                break;
            default:
                title = loc.Get("dashboardCardArchive");
                primary = snapshot?.ProjectCount is int projectCount
                    ? projectCount.ToString("N0", culture)
                    : loc.Get("dashboardArchiveUnavailable");
                detail = snapshot?.ActiveThisWeek is int active
                    ? loc.Format("dashboardActiveWeek", active.ToString("N0", culture))
                    : snapshot is null || snapshot.ProjectCount is null
                        ? string.Empty
                        : loc.Get("dashboardArchiveUnavailable");
                glyph = "\uE8B7";
                compactPrimary = false;
                break;
        }

        return card.SetContent(title, primary, detail, glyph, stale, compactPrimary);
    }

    private void ApplyDashboardCardsPalette()
    {
        foreach (var card in _dashboardCards.Values)
            ApplyDashboardCardPalette(card);
    }

    private void ApplyDashboardCardPalette(LauncherDashboardCard card)
    {
        var res = Application.Current.Resources;
        card.ApplyPalette(
            (Brush)res["AppSurfaceBrush"],
            (Brush)res["AppLineBrush"],
            (Brush)res["AppTextPrimaryBrush"],
            (Brush)res["AppTextSecondaryBrush"],
            (Brush)res["AppAccentStrongBrush"],
            (Brush)res["AppAccentSoftBrush"]);
    }

    private void DashboardCardsPanel_SizeChanged(object sender, SizeChangedEventArgs args) => LayoutDashboardCards();

    private void LayoutDashboardCards()
    {
        double width = DashboardCardsPanel.ActualWidth;
        if (width <= 0)
            return;

        foreach (var card in _dashboardCards.Values)
            card.Width = width;
    }

    private void Stage_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateResponsiveLayout(args.NewSize.Width, args.NewSize.Height);
        UpdateFocusTargets();
    }

    private void UpdateResponsiveLayout(double width, double height = 0)
    {
        if (width <= 0)
            return;

        const double compactBreakpoint = 620;
        bool compact = width < compactBreakpoint;
        if (_compactLayout != compact)
        {
            _compactLayout = compact;
            BottomDock.Margin = compact ? new Thickness(18, 0, 18, 18) : new Thickness(31, 0, 33, 28);
            BottomDock.ColumnSpacing = compact ? 0 : 18;
            Grid.SetRow(ControlPanel, compact ? 0 : 1);
            Grid.SetColumn(ControlPanel, compact ? 0 : 1);
            Grid.SetColumnSpan(ControlPanel, compact ? 2 : 1);
            Grid.SetColumnSpan(GreetingPanel, compact ? 2 : 1);
            ControlPanel.Width = compact ? double.NaN : ControlPanel.MaxWidth;
            ControlPanel.HorizontalAlignment = compact ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        }

        DashboardCardsHost.Width = compact ? Math.Max(260, width - 36) : 370;
        if (height > 0)
            DashboardCardsHost.MaxHeight = Math.Max(130, Math.Min(390, height - (compact ? 290 : 210)));
        LayoutDashboardCards();
    }

    private void GreetingPanel_SizeChanged(object sender, SizeChangedEventArgs args) => FitNicknameColumn(args.NewSize.Width);

    private void FitNicknameColumn(double availableWidth)
    {
        if (availableWidth <= 0)
            return;

        var badges = _services.Account.WornBadges;
        bool hasBadges = badges.Length > 0;
        double unit = _services.Localization.Language == "en" ? 90 : 44;
        double badgeRoom = Math.Min(3, badges.Length) * unit;
        bool stack = hasBadges && availableWidth < 180 + badgeRoom;

        Grid.SetColumnSpan(NicknameText, !hasBadges || stack ? 2 : 1);
        Grid.SetRow(NicknameBadgesPanel, stack ? 1 : 0);
        Grid.SetColumn(NicknameBadgesPanel, stack ? 0 : 1);
        Grid.SetColumnSpan(NicknameBadgesPanel, stack ? 2 : 1);

        double max = hasBadges && !stack
            ? Math.Max(120, availableWidth - badgeRoom - GreetingIdentity.ColumnSpacing)
            : double.PositiveInfinity;
        if (NicknameColumn.MaxWidth != max)
            NicknameColumn.MaxWidth = max;
    }

    private void ConfigureSpatialNavigation()
    {
        _spatialControls.AddRange(new Control[]
        {
            GreetingAvatarButton, RepositoryComboBox, SettingsButton, LaunchButton, MoreButton
        });
        Stage.PreviewKeyDown += SpatialControl_PreviewKeyDown;
        foreach (Control control in _spatialControls)
        {
            control.GotFocus += FocusControl_GotFocus;
            control.LostFocus += FocusControl_LostFocus;
        }
    }

    private void UpdateFocusTargets()
    {
        if (!ControlPanel.IsLoaded || !GreetingAvatarButton.IsLoaded)
            return;

        foreach (Control source in _spatialControls)
        {
            SetDirectionalTarget(source, FocusNavigationDirection.Left);
            SetDirectionalTarget(source, FocusNavigationDirection.Right);
            SetDirectionalTarget(source, FocusNavigationDirection.Up);
            SetDirectionalTarget(source, FocusNavigationDirection.Down);
        }
    }

    private void SetDirectionalTarget(Control source, FocusNavigationDirection direction)
    {
        Control? candidate = FindSpatialNeighbor(source, direction);
        switch (direction)
        {
            case FocusNavigationDirection.Left: source.XYFocusLeft = candidate; break;
            case FocusNavigationDirection.Right: source.XYFocusRight = candidate; break;
            case FocusNavigationDirection.Up: source.XYFocusUp = candidate; break;
            case FocusNavigationDirection.Down: source.XYFocusDown = candidate; break;
        }
    }

    private Control? FindSpatialNeighbor(Control source, FocusNavigationDirection direction)
    {
        if (ReferenceEquals(source, GreetingAvatarButton))
            return direction == FocusNavigationDirection.Right ? SettingsButton : null;
        if (ReferenceEquals(source, SettingsButton) && direction == FocusNavigationDirection.Left)
            return GreetingAvatarButton;
        if (ReferenceEquals(source, RepositoryComboBox) && direction == FocusNavigationDirection.Down)
            return LaunchButton;

        Point sourceCenter = GetCenter(source);
        Vector2 forward = direction switch
        {
            FocusNavigationDirection.Left => new Vector2(-1, 0),
            FocusNavigationDirection.Right => new Vector2(1, 0),
            FocusNavigationDirection.Up => new Vector2(0, -1),
            _ => new Vector2(0, 1)
        };

        Control? nearest = null;
        double bestScore = double.MaxValue;
        foreach (Control candidate in _spatialControls)
        {
            if (ReferenceEquals(candidate, source) || ReferenceEquals(candidate, GreetingAvatarButton) || !candidate.IsEnabled || !candidate.IsLoaded)
                continue;

            Point center = GetCenter(candidate);
            double dx = center.X - sourceCenter.X;
            double dy = center.Y - sourceCenter.Y;
            double forwardDistance = dx * forward.X + dy * forward.Y;
            if (forwardDistance <= 2)
                continue;

            double lateralDistance = Math.Abs(dx * forward.Y - dy * forward.X);
            double score = forwardDistance + (1.65 * lateralDistance) + (lateralDistance * lateralDistance / (forwardDistance + 1));
            if (score >= bestScore)
                continue;
            bestScore = score;
            nearest = candidate;
        }
        return nearest;
    }

    private Point GetCenter(FrameworkElement element)
    {
        GeneralTransform transform = element.TransformToVisual(ControlPanel);
        return transform.TransformPoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
    }

    private void SpatialControl_PreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Handled || _services.Navigation.IsSettingsOpen || RepositoryComboBox.IsDropDownOpen || args.KeyStatus.IsMenuKeyDown)
            return;

        FocusNavigationDirection? direction = args.Key switch
        {
            VirtualKey.Left => FocusNavigationDirection.Left,
            VirtualKey.Right => FocusNavigationDirection.Right,
            VirtualKey.Up => FocusNavigationDirection.Up,
            VirtualKey.Down => FocusNavigationDirection.Down,
            _ => null
        };
        if (direction is null || XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not Control focused ||
            !_spatialControls.Contains(focused))
            return;

        args.Handled = true;
        if (FindSpatialNeighbor(focused, direction.Value) is { } target)
        {
            target.Focus(FocusState.Keyboard);
            _services.ThemePacks.PlaySound("select");
        }
    }

    private void FocusControl_GotFocus(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement element && !_services.Theme.ReduceMotion)
            AnimateFocus(element, 1.035, TimeSpan.FromMilliseconds(230));
    }

    private void FocusControl_LostFocus(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement element && !_services.Theme.ReduceMotion)
            AnimateFocus(element, 1.0, TimeSpan.FromMilliseconds(190));
    }

    private static void AnimateFocus(FrameworkElement element, double targetScale, TimeSpan duration)
    {
        if (element.RenderTransform is not ScaleTransform scale)
            return;

        static SplineDoubleKeyFrame CreateFrame(double value, KeyTime time) => new()
        {
            Value = value,
            KeyTime = time,
            KeySpline = new KeySpline { ControlPoint1 = new Point(0.22, 1), ControlPoint2 = new Point(0.36, 1) }
        };

        var xAnimation = new DoubleAnimationUsingKeyFrames();
        xAnimation.KeyFrames.Add(CreateFrame(targetScale, KeyTime.FromTimeSpan(duration)));
        Storyboard.SetTarget(xAnimation, scale);
        Storyboard.SetTargetProperty(xAnimation, "ScaleX");

        var yAnimation = new DoubleAnimationUsingKeyFrames();
        yAnimation.KeyFrames.Add(CreateFrame(targetScale, KeyTime.FromTimeSpan(duration)));
        Storyboard.SetTarget(yAnimation, scale);
        Storyboard.SetTargetProperty(yAnimation, "ScaleY");

        var storyboard = new Storyboard();
        storyboard.Children.Add(xAnimation);
        storyboard.Children.Add(yAnimation);
        storyboard.Begin();
    }

    private static void AnimateEntrance(FrameworkElement element, TimeSpan delay)
    {
        var translation = new TranslateTransform { Y = 9 };
        element.RenderTransform = translation;
        var storyboard = new Storyboard();
        var opacity = new DoubleAnimation
        {
            From = 0,
            To = 1,
            BeginTime = delay,
            Duration = TimeSpan.FromMilliseconds(380),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(opacity, element);
        Storyboard.SetTargetProperty(opacity, "Opacity");
        storyboard.Children.Add(opacity);

        var movement = new DoubleAnimation
        {
            From = 9,
            To = 0,
            BeginTime = delay,
            Duration = TimeSpan.FromMilliseconds(460),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(movement, translation);
        Storyboard.SetTargetProperty(movement, "Y");
        storyboard.Children.Add(movement);
        storyboard.Begin();
    }

    private void RepositoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_suppressRepoSelection)
            return;

        string? id = (RepositoryComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        _services.Config.SelectRepository(id);
        UpdateLaunchHint();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs args)
    {
        if (_services.ThemePacks.IsLaunchBusy)
            return;

        _services.ThemePacks.PlaySound("selected");
        _services.Navigation.OpenSettings(null);
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs args)
    {
        if (_services.Navigation.IsSettingsOpen || _services.ThemePacks.IsLaunchBusy)
            return;

        _services.ThemePacks.PlaySound("selected");
        if (RepositoryComboBox.SelectedItem is null)
        {
            RepositoryComboBox.Focus(FocusState.Programmatic);
            RepositoryComboBox.IsDropDownOpen = true;
            return;
        }

        await _services.ThemePacks.BeginGameLaunchLoadingAsync();
    }

    private void GreetingAvatarMenu_Opening(object? sender, object args)
    {
        bool signedIn = _services.Account.IsSignedIn;
        GreetingSignInItem.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
        GreetingAccountItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        GreetingPersonalCenterItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        GreetingSignOutItem.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void GreetingSignInItem_Click(object sender, RoutedEventArgs args)
    {
        GreetingAvatarMenu.Hide();
        _services.Navigation.NavigateToSettings(SettingsSection.Account);
        if (!_services.Account.IsSignedIn && !_services.Account.IsSigningIn)
            _ = _services.Account.StartSignInAsync();
    }

    private void GreetingAccountItem_Click(object sender, RoutedEventArgs args)
    {
        GreetingAvatarMenu.Hide();
        _services.Navigation.NavigateToSettings(SettingsSection.Account);
    }

    private async void GreetingPersonalCenterItem_Click(object sender, RoutedEventArgs args)
    {
        GreetingAvatarMenu.Hide();
        await _services.Account.OpenPersonalCenterAsync();
    }

    private void GreetingSignOutItem_Click(object sender, RoutedEventArgs args)
    {
        GreetingAvatarMenu.Hide();
        _services.Account.SignOut();
    }
}
