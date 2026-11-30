using System.Numerics;
using LauncherVI.Services;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;

namespace LauncherVI.Views.Settings;

public sealed partial class SettingsOverlay : UserControl
{
    private readonly AppServices _services = AppServices.Current;

    private bool _isOpenVisual;
    private bool _isChildVisualOpen;
    private SettingsSection? _renderedChildSection;
    private SettingsSection _lastFocusedSection = SettingsSection.General;
    private SettingsSection? _focusedParentSection;
    private int _overlayGeneration;
    private int _childGeneration;
    private bool _narrowMode;

    public SettingsOverlay()
    {
        InitializeComponent();
        DrawerVersionText.Text = "v" + LauncherBuildInfo.DisplayVersion;

        ElementCompositionPreview.SetIsTranslationEnabled(ParentDrawer, true);
        ElementCompositionPreview.SetIsTranslationEnabled(ChildPanel, true);

        foreach (var section in Enum.GetValues<SettingsSection>())
        {
            var button = GetCategoryButton(section);
            button.GotFocus += (_, _) =>
            {
                _focusedParentSection = section;
                _lastFocusedSection = section;
                UpdateCategoryVisuals();
            };
            button.LostFocus += (_, _) =>
            {
                if (_focusedParentSection == section)
                {
                    _focusedParentSection = null;
                    UpdateCategoryVisuals();
                }
            };
        }

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public event EventHandler? OverlayClosed;

    public bool IsOverlayOpen => _services.Navigation.IsSettingsOpen;

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnLocalizationChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        ApplyLocalization();
        ApplyOverlayBrushes();
        UpdateResponsiveLayout(ActualWidth);
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnLocalizationChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
    }

    private void OnLocalizationChanged(object? sender, EventArgs args) => ApplyLocalization();
    private void OnThemeChanged(object? sender, EventArgs args)
    {
        ApplyOverlayBrushes();
        UpdateCategoryVisuals();
    }

    public void SyncWithNavigation()
    {
        var nav = _services.Navigation;
        if (!nav.IsSettingsOpen)
        {
            if (_isOpenVisual)
                AnimateCloseOverlay();
            return;
        }

        ApplyLocalization();
        ApplyOverlayBrushes();

        if (!_isOpenVisual)
        {
            AnimateOpenOverlay(nav.ActiveSettingsSection);
            return;
        }

        if (nav.ActiveSettingsSection is { } targetSection)
        {
            _lastFocusedSection = targetSection;
            OpenOrSwitchChild(targetSection);
        }
        else if (_isChildVisualOpen)
        {
            AnimateCloseChild(returnFocusToParent: true);
        }

        UpdateCategoryVisuals();
    }

    /// <summary>
    /// Handles GTA 6 two-stage back navigation:
    /// Stage 2 (child open) -> retract child left & focus parent menu item.
    /// Stage 1 (only parent open) -> retract parent drawer left & fade out blur.
    /// Returns true if handled.
    /// </summary>
    public bool TryHandleBackKey(VirtualKey key)
    {
        if (!_services.Navigation.IsSettingsOpen)
            return false;

        if (key != VirtualKey.Escape && key != VirtualKey.Back)
            return false;

        var focused = XamlRoot is not null ? FocusManager.GetFocusedElement(XamlRoot) : null;

        // Never hijack Backspace while the user is editing text inside a TextBox / PasswordBox / NumberBox.
        if (key == VirtualKey.Back && IsTextInputElement(focused))
            return false;

        // Let an open ComboBox dropdown close naturally on Escape before retracting the panel.
        if (key == VirtualKey.Escape && IsOpenComboBoxFocused(focused))
            return false;

        if (_services.Navigation.ActiveSettingsSection is not null)
        {
            _services.ThemePacks.PlaySound("back");
            _services.Navigation.CollapseSettingsSection();
            return true;
        }

        _services.ThemePacks.PlaySound("back");
        _services.Navigation.CloseSettings();
        return true;
    }

    private static bool IsTextInputElement(object? element)
    {
        for (var current = element as DependencyObject; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is TextBox or PasswordBox or RichEditBox or AutoSuggestBox)
                return true;
        }
        return false;
    }

    private static bool IsOpenComboBoxFocused(object? element)
    {
        for (var current = element as DependencyObject; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ComboBox { IsDropDownOpen: true })
                return true;
        }
        return false;
    }

    private void AnimateOpenOverlay(SettingsSection? initialSection)
    {
        int gen = ++_overlayGeneration;
        _childGeneration++;
        _isOpenVisual = true;
        Visibility = Visibility.Visible;
        OverlayRoot.IsHitTestVisible = true;
        UpdateResponsiveLayout(ActualWidth);

        bool reduceMotion = _services.Theme.ReduceMotion;
        var backdropVisual = ElementCompositionPreview.GetElementVisual(BackdropLayer);
        var drawerVisual = ElementCompositionPreview.GetElementVisual(ParentDrawer);
        float drawerWidth = (float)(ParentDrawerColumn.Width.Value > 0 ? ParentDrawerColumn.Width.Value : 264);

        if (reduceMotion)
        {
            backdropVisual.StopAnimation("Opacity");
            drawerVisual.StopAnimation("Translation");
            drawerVisual.StopAnimation("Opacity");
            backdropVisual.Opacity = 1f;
            drawerVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            drawerVisual.Opacity = 1f;
        }
        else
        {
            var compositor = drawerVisual.Compositor;
            var enterEase = CreateEnterBezier(compositor);

            backdropVisual.StopAnimation("Opacity");
            backdropVisual.Opacity = 0f;
            var fadeBg = compositor.CreateScalarKeyFrameAnimation();
            fadeBg.Duration = TimeSpan.FromMilliseconds(280);
            fadeBg.InsertKeyFrame(0f, 0f);
            fadeBg.InsertKeyFrame(1f, 1f, enterEase);
            backdropVisual.StartAnimation("Opacity", fadeBg);

            drawerVisual.StopAnimation("Translation");
            drawerVisual.StopAnimation("Opacity");
            drawerVisual.Properties.InsertVector3("Translation", new Vector3(-drawerWidth, 0f, 0f));
            drawerVisual.Opacity = 0f;

            var slideIn = compositor.CreateVector3KeyFrameAnimation();
            slideIn.Duration = TimeSpan.FromMilliseconds(360);
            slideIn.InsertKeyFrame(0f, new Vector3(-drawerWidth, 0f, 0f));
            slideIn.InsertKeyFrame(1f, Vector3.Zero, enterEase);
            drawerVisual.StartAnimation("Translation", slideIn);

            var fadeDrawer = compositor.CreateScalarKeyFrameAnimation();
            fadeDrawer.Duration = TimeSpan.FromMilliseconds(220);
            fadeDrawer.InsertKeyFrame(0f, 0f);
            fadeDrawer.InsertKeyFrame(1f, 1f, enterEase);
            drawerVisual.StartAnimation("Opacity", fadeDrawer);
        }

        if (initialSection is { } section)
        {
            _lastFocusedSection = section;
            OpenOrSwitchChild(section, delayMs: reduceMotion ? 0 : 90);
        }
        else
        {
            _isChildVisualOpen = false;
            ChildPanel.Visibility = Visibility.Collapsed;
            UpdateCategoryVisuals();
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_overlayGeneration == gen && _isOpenVisual && !_isChildVisualOpen)
                {
                    _focusedParentSection = _lastFocusedSection;
                    GetCategoryButton(_lastFocusedSection).Focus(FocusState.Programmatic);
                    UpdateCategoryVisuals();
                }
            });
        }
    }

    private void AnimateCloseOverlay()
    {
        int gen = ++_overlayGeneration;
        _childGeneration++;
        _isOpenVisual = false;
        OverlayRoot.IsHitTestVisible = false;

        bool reduceMotion = _services.Theme.ReduceMotion;
        var backdropVisual = ElementCompositionPreview.GetElementVisual(BackdropLayer);
        var drawerVisual = ElementCompositionPreview.GetElementVisual(ParentDrawer);
        var childVisual = ElementCompositionPreview.GetElementVisual(ChildPanel);
        float drawerWidth = (float)(ParentDrawer.ActualWidth > 0 ? ParentDrawer.ActualWidth : 264);

        if (reduceMotion)
        {
            ChildPanel.Visibility = Visibility.Collapsed;
            _isChildVisualOpen = false;
            Visibility = Visibility.Collapsed;
            OverlayClosed?.Invoke(this, EventArgs.Empty);
            return;
        }

        var compositor = drawerVisual.Compositor;
        var exitEase = CreateExitBezier(compositor);
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

        if (_isChildVisualOpen)
        {
            var slideChildOut = compositor.CreateVector3KeyFrameAnimation();
            slideChildOut.Duration = TimeSpan.FromMilliseconds(180);
            slideChildOut.InsertKeyFrame(1f, new Vector3(-60f, 0f, 0f), exitEase);
            childVisual.StartAnimation("Translation", slideChildOut);

            var fadeChildOut = compositor.CreateScalarKeyFrameAnimation();
            fadeChildOut.Duration = TimeSpan.FromMilliseconds(140);
            fadeChildOut.InsertKeyFrame(1f, 0f, exitEase);
            childVisual.StartAnimation("Opacity", fadeChildOut);
        }

        var slideDrawerOut = compositor.CreateVector3KeyFrameAnimation();
        slideDrawerOut.Duration = TimeSpan.FromMilliseconds(250);
        slideDrawerOut.InsertKeyFrame(1f, new Vector3(-drawerWidth, 0f, 0f), exitEase);
        drawerVisual.StartAnimation("Translation", slideDrawerOut);

        var fadeDrawerOut = compositor.CreateScalarKeyFrameAnimation();
        fadeDrawerOut.Duration = TimeSpan.FromMilliseconds(200);
        fadeDrawerOut.InsertKeyFrame(1f, 0f, exitEase);
        drawerVisual.StartAnimation("Opacity", fadeDrawerOut);

        var fadeBgOut = compositor.CreateScalarKeyFrameAnimation();
        fadeBgOut.Duration = TimeSpan.FromMilliseconds(220);
        fadeBgOut.InsertKeyFrame(1f, 0f, exitEase);
        backdropVisual.StartAnimation("Opacity", fadeBgOut);

        batch.End();
        batch.Completed += (_, _) =>
        {
            if (_overlayGeneration != gen || _isOpenVisual)
                return;

            _isChildVisualOpen = false;
            ChildPanel.Visibility = Visibility.Collapsed;
            Visibility = Visibility.Collapsed;
            OverlayClosed?.Invoke(this, EventArgs.Empty);
        };
    }

    private void OpenOrSwitchChild(SettingsSection section, int delayMs = 0)
    {
        int gen = ++_childGeneration;
        bool wasOpen = _isChildVisualOpen;
        _isChildVisualOpen = true;
        ChildPanel.Visibility = Visibility.Visible;
        ChildPanel.IsHitTestVisible = true;
        UpdateResponsiveLayout(ActualWidth);

        if (_renderedChildSection != section || ChildFrame.Content is null)
        {
            _renderedChildSection = section;
            Type pageType = section switch
            {
                SettingsSection.Account => typeof(AccountSettingsPage),
                SettingsSection.Connection => typeof(ConnectionSettingsPage),
                SettingsSection.Appearance => typeof(AppearanceSettingsPage),
                SettingsSection.Updates => typeof(UpdatesSettingsPage),
                SettingsSection.About => typeof(AboutSettingsPage),
                _ => typeof(GeneralSettingsPage)
            };
            ChildFrame.Navigate(pageType, null, new SuppressNavigationTransitionInfo());
        }

        ChildSectionTitle.Text = GetSectionDisplayName(section);
        UpdateCategoryVisuals();

        var childVisual = ElementCompositionPreview.GetElementVisual(ChildPanel);
        bool reduceMotion = _services.Theme.ReduceMotion;

        if (reduceMotion)
        {
            childVisual.StopAnimation("Translation");
            childVisual.StopAnimation("Opacity");
            childVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            childVisual.Opacity = 1f;
        }
        else
        {
            var compositor = childVisual.Compositor;
            var enterEase = CreateEnterBezier(compositor);
            float startX = wasOpen ? -28f : -64f;
            float startOpacity = wasOpen ? 0.25f : 0f;
            int durationMs = wasOpen ? 260 : 340;
            TimeSpan delay = TimeSpan.FromMilliseconds(delayMs);

            childVisual.StopAnimation("Translation");
            childVisual.StopAnimation("Opacity");
            childVisual.Properties.InsertVector3("Translation", new Vector3(startX, 0f, 0f));
            childVisual.Opacity = startOpacity;

            var slideOutRight = compositor.CreateVector3KeyFrameAnimation();
            slideOutRight.DelayTime = delay;
            slideOutRight.Duration = TimeSpan.FromMilliseconds(durationMs);
            slideOutRight.InsertKeyFrame(0f, new Vector3(startX, 0f, 0f));
            slideOutRight.InsertKeyFrame(1f, Vector3.Zero, enterEase);
            childVisual.StartAnimation("Translation", slideOutRight);

            var fadeIn = compositor.CreateScalarKeyFrameAnimation();
            fadeIn.DelayTime = delay;
            fadeIn.Duration = TimeSpan.FromMilliseconds(Math.Max(160, durationMs - 80));
            fadeIn.InsertKeyFrame(0f, startOpacity);
            fadeIn.InsertKeyFrame(1f, 1f, enterEase);
            childVisual.StartAnimation("Opacity", fadeIn);
        }

        // Move focus into the popped-out child panel so keyboard navigation works immediately.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_childGeneration == gen && _isChildVisualOpen)
                ChildBackButton.Focus(FocusState.Programmatic);
        });
    }

    private void AnimateCloseChild(bool returnFocusToParent)
    {
        int gen = ++_childGeneration;
        _isChildVisualOpen = false;
        ChildPanel.IsHitTestVisible = false;
        UpdateCategoryVisuals();

        if (returnFocusToParent)
        {
            _focusedParentSection = _lastFocusedSection;
            GetCategoryButton(_lastFocusedSection).Focus(FocusState.Programmatic);
            UpdateCategoryVisuals();
        }

        var childVisual = ElementCompositionPreview.GetElementVisual(ChildPanel);
        if (_services.Theme.ReduceMotion)
        {
            childVisual.StopAnimation("Translation");
            childVisual.StopAnimation("Opacity");
            ChildPanel.Visibility = Visibility.Collapsed;
            UpdateResponsiveLayout(ActualWidth);
            return;
        }

        var compositor = childVisual.Compositor;
        var exitEase = CreateExitBezier(compositor);
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

        var retractLeft = compositor.CreateVector3KeyFrameAnimation();
        retractLeft.Duration = TimeSpan.FromMilliseconds(220);
        retractLeft.InsertKeyFrame(1f, new Vector3(-56f, 0f, 0f), exitEase);
        childVisual.StartAnimation("Translation", retractLeft);

        var fadeOut = compositor.CreateScalarKeyFrameAnimation();
        fadeOut.Duration = TimeSpan.FromMilliseconds(160);
        fadeOut.InsertKeyFrame(1f, 0f, exitEase);
        childVisual.StartAnimation("Opacity", fadeOut);

        batch.End();
        batch.Completed += (_, _) =>
        {
            if (_childGeneration != gen || _isChildVisualOpen)
                return;

            ChildPanel.Visibility = Visibility.Collapsed;
            UpdateResponsiveLayout(ActualWidth);
        };
    }

    private static CubicBezierEasingFunction CreateEnterBezier(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1.0f), new Vector2(0.30f, 1.0f));

    private static CubicBezierEasingFunction CreateExitBezier(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new Vector2(0.40f, 0.0f), new Vector2(0.20f, 1.0f));

    private void ApplyLocalization()
    {
        var loc = _services.Localization;
        ParentHeading.Text = loc.Get("settings");
        ChildBackLabel.Text = loc.Get("settings");
        AutomationProperties.SetName(DrawerCloseButton, loc.Get("close"));
        AutomationProperties.SetName(ChildCloseButton, loc.Get("close"));
        ToolTipService.SetToolTip(DrawerCloseButton, loc.Get("close"));
        ToolTipService.SetToolTip(ChildCloseButton, loc.Get("close"));

        SetCategoryLabel(GeneralButton, GeneralLabel, loc.Get("general"));
        SetCategoryLabel(AccountButton, AccountLabel, loc.Get("account"));
        SetCategoryLabel(ConnectionButton, ConnectionLabel, loc.Get("connection"));
        SetCategoryLabel(AppearanceButton, AppearanceLabel, loc.Get("personalization"));
        SetCategoryLabel(UpdatesButton, UpdatesLabel, loc.Get("updates"));
        SetCategoryLabel(AboutButton, AboutLabel, loc.Get("about"));

        if (_services.Navigation.ActiveSettingsSection is { } section)
            ChildSectionTitle.Text = GetSectionDisplayName(section);
    }

    private static void SetCategoryLabel(Button button, TextBlock label, string text)
    {
        label.Text = text;
        AutomationProperties.SetName(button, text);
    }

    private string GetSectionDisplayName(SettingsSection section) => _services.Localization.Get(section switch
    {
        SettingsSection.Account => "account",
        SettingsSection.Connection => "connection",
        SettingsSection.Appearance => "personalization",
        SettingsSection.Updates => "updates",
        SettingsSection.About => "about",
        _ => "general"
    });

    private void ApplyOverlayBrushes()
    {
        var palette = _services.Theme.Palette;
        bool hc = _services.Theme.HighContrast;

        if (hc)
        {
            BackdropLayer.Background = new SolidColorBrush(LauncherPalette.WithAlpha(palette.Background, 235));
            ParentDrawer.Background = new SolidColorBrush(palette.Surface);
            ChildPanel.Background = new SolidColorBrush(palette.Surface);
            return;
        }

        BackdropBlurBrush.TintColor = palette.Background;
        BackdropBlurBrush.TintOpacity = palette.IsDark ? 0.44 : 0.34;
        BackdropBlurBrush.TintLuminosityOpacity = palette.IsDark ? 0.54 : 0.62;
        BackdropBlurBrush.FallbackColor = LauncherPalette.WithAlpha(palette.Background, palette.IsDark ? (byte)208 : (byte)196);
        BackdropLayer.Background = BackdropBlurBrush;

        ParentDrawerBrush.TintColor = palette.NavRail;
        ParentDrawerBrush.TintOpacity = palette.IsDark ? 0.86 : 0.84;
        ParentDrawerBrush.TintLuminosityOpacity = palette.IsDark ? 0.92 : 0.94;
        ParentDrawerBrush.FallbackColor = LauncherPalette.WithAlpha(palette.NavRail, 244);
        ParentDrawer.Background = ParentDrawerBrush;

        ChildPanelBrush.TintColor = palette.Surface;
        ChildPanelBrush.TintOpacity = palette.IsDark ? 0.84 : 0.86;
        ChildPanelBrush.TintLuminosityOpacity = palette.IsDark ? 0.90 : 0.94;
        ChildPanelBrush.FallbackColor = LauncherPalette.WithAlpha(palette.Surface, 246);
        ChildPanel.Background = ChildPanelBrush;
    }

    private void UpdateCategoryVisuals()
    {
        var active = _services.Navigation.ActiveSettingsSection;
        var focused = active is null ? _focusedParentSection : null;
        var accentSoft = (Brush)Application.Current.Resources["AppAccentSoftBrush"];
        var onAccentSoft = (Brush)Application.Current.Resources["AppOnAccentSoftBrush"];
        var elevated = (Brush)Application.Current.Resources["AppSurfaceElevatedBrush"];
        var primary = (Brush)Application.Current.Resources["AppTextPrimaryBrush"];
        var muted = (Brush)Application.Current.Resources["AppTextSecondaryBrush"];
        var transparent = new SolidColorBrush(Colors.Transparent);

        ApplyCategoryState(GeneralButton, GeneralMarker, GeneralChevron, active == SettingsSection.General, focused == SettingsSection.General, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
        ApplyCategoryState(AccountButton, AccountMarker, AccountChevron, active == SettingsSection.Account, focused == SettingsSection.Account, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
        ApplyCategoryState(ConnectionButton, ConnectionMarker, ConnectionChevron, active == SettingsSection.Connection, focused == SettingsSection.Connection, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
        ApplyCategoryState(AppearanceButton, AppearanceMarker, AppearanceChevron, active == SettingsSection.Appearance, focused == SettingsSection.Appearance, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
        ApplyCategoryState(UpdatesButton, UpdatesMarker, UpdatesChevron, active == SettingsSection.Updates, focused == SettingsSection.Updates, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
        ApplyCategoryState(AboutButton, AboutMarker, AboutChevron, active == SettingsSection.About, focused == SettingsSection.About, accentSoft, onAccentSoft, elevated, primary, muted, transparent);
    }

    private static void ApplyCategoryState(
        Button button,
        Border marker,
        FontIcon chevron,
        bool selected,
        bool focusedInStage1,
        Brush selBg,
        Brush selFg,
        Brush focusBg,
        Brush focusFg,
        Brush normalFg,
        Brush transparent)
    {
        marker.Opacity = selected ? 1.0 : focusedInStage1 ? 0.55 : 0.0;
        button.Background = selected ? selBg : focusedInStage1 ? focusBg : transparent;
        button.Foreground = selected ? selFg : focusedInStage1 ? focusFg : normalFg;
        chevron.Opacity = selected ? 1.0 : focusedInStage1 ? 0.85 : 0.55;
    }

    private Button GetCategoryButton(SettingsSection section) => section switch
    {
        SettingsSection.Account => AccountButton,
        SettingsSection.Connection => ConnectionButton,
        SettingsSection.Appearance => AppearanceButton,
        SettingsSection.Updates => UpdatesButton,
        SettingsSection.About => AboutButton,
        _ => GeneralButton
    };

    private void Overlay_SizeChanged(object sender, SizeChangedEventArgs args) => UpdateResponsiveLayout(args.NewSize.Width);

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
            return;

        // On very narrow viewports, let ChildPanel span full overlay width over ParentDrawer cleanly
        // so sub-page controls NEVER clip horizontally regardless of window aspect ratio.
        bool narrow = width < 700;
        _narrowMode = narrow;

        double drawerWidth = width < 860 ? 224 : 264;
        ParentDrawerColumn.Width = new GridLength(drawerWidth);

        if (narrow)
        {
            Grid.SetColumn(ChildHostGrid, 0);
            Grid.SetColumnSpan(ChildHostGrid, 2);
            Canvas.SetZIndex(ChildHostGrid, 3);
            ChildPanel.MaxWidth = double.PositiveInfinity;
            ChildPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            Grid.SetColumn(ChildHostGrid, 1);
            Grid.SetColumnSpan(ChildHostGrid, 1);
            Canvas.SetZIndex(ChildHostGrid, 1);
            double available = Math.Max(360, width - drawerWidth);
            double desiredChildWidth = Math.Min(740, available);
            ChildPanel.MaxWidth = desiredChildWidth;
            ChildPanel.Width = desiredChildWidth;
            ChildPanel.HorizontalAlignment = HorizontalAlignment.Left;
        }

        if (_narrowMode)
            ChildPanel.Width = double.NaN;
    }

    private void CategoryButton_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<SettingsSection>(tag, out var section))
        {
            _lastFocusedSection = section;
            _services.ThemePacks.PlaySound("selected");
            _services.Navigation.SelectSettingsSection(section);
        }
    }

    private void CategoryButton_PreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key is VirtualKey.Up or VirtualKey.Down)
        {
            _services.ThemePacks.PlaySound("select");
            return;
        }

        if (args.Key == VirtualKey.Right &&
            sender is Button { Tag: string tag } &&
            Enum.TryParse<SettingsSection>(tag, out var section))
        {
            args.Handled = true;
            _lastFocusedSection = section;
            _services.ThemePacks.PlaySound("selected");
            _services.Navigation.SelectSettingsSection(section);
        }
    }

    private void ChildBackButton_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("back");
        _services.Navigation.CollapseSettingsSection();
    }

    private void CloseOverlay_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("back");
        _services.Navigation.CloseSettings();
    }

    private void BackdropLayer_Tapped(object sender, TappedRoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("back");
        if (_services.Navigation.ActiveSettingsSection is not null)
            _services.Navigation.CollapseSettingsSection();
        else
            _services.Navigation.CloseSettings();
    }
}
