using System.Globalization;
using LauncherVI.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace LauncherVI.Views.Settings;

public sealed partial class AppearanceSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private readonly PointerEventHandler _sliderReleaseHandler;
    private bool _loading = true;

    public AppearanceSettingsPage()
    {
        InitializeComponent();
        _sliderReleaseHandler = ThemeStatusBarScaleSlider_PointerReleased;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnChanged;
        _services.Account.AccountChanged += OnChanged;
        _services.ThemePacks.ThemePacksChanged += OnChanged;
        ThemeStatusBarScaleSlider.AddHandler(UIElement.PointerReleasedEvent, _sliderReleaseHandler, handledEventsToo: true);

        SyncAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnChanged;
        _services.Account.AccountChanged -= OnChanged;
        _services.ThemePacks.ThemePacksChanged -= OnChanged;
        ThemeStatusBarScaleSlider.RemoveHandler(UIElement.PointerReleasedEvent, _sliderReleaseHandler);
    }

    private void OnChanged(object? sender, EventArgs args) => SyncAll();

    private void SyncAll()
    {
        _loading = true;
        try
        {
            var loc = _services.Localization;
            var theme = _services.Theme;
            var settings = theme.Settings;
            var packs = _services.ThemePacks;

            PageRoot.Padding = theme.PagePadding;
            PageRoot.Spacing = theme.PageSpacing;

            PageHeading.Text = loc.Get("personalization");
            PalettePreviewTitle.Text = loc.Get("appearancePalettePreview");
            PalettePreviewSubtitle.Text = loc.Get("appearancePaletteSubtitle");
            CanvasSwatch.Background = new SolidColorBrush(theme.Palette.Background);

            ThemeLabel.Text = loc.Get("appearanceTheme");
            SetComboLabels(ThemeComboBox, loc.Get("appearanceDark"), loc.Get("appearanceLight"), loc.Get("appearanceSystem"));
            SelectByTag(ThemeComboBox, settings.Theme.ToString());

            MaterialLabel.Text = loc.Get("appearanceMaterial");
            SetComboLabels(MaterialComboBox,
                loc.Get("appearanceMica"),
                loc.Get("appearanceMicaAlt"),
                loc.Get("appearanceAcrylicThin"),
                loc.Get("appearanceAcrylicBase"),
                loc.Get("appearanceSolid"));
            SelectByTag(MaterialComboBox, settings.Material.ToString());

            WindowStyleLabel.Text = loc.Get("appearanceWindowStyle");
            SelectByTag(WindowStyleComboBox, settings.WindowStyle.ToString());

            DensityLabel.Text = loc.Get("appearanceDensity");
            DensityHint.Text = loc.Get("appearanceDensityHint");
            SetComboLabels(DensityComboBox,
                loc.Get("appearanceDensityCompact"),
                loc.Get("appearanceDensityStandard"),
                loc.Get("appearanceDensityComfortable"));
            SelectByTag(DensityComboBox, settings.Density.ToString());

            AccountStyleLabel.Text = loc.Get("appearanceAccountStyle");
            var style = theme.AccountStyle;
            string styleKey = style?.LabelKey ?? (_services.Account.IsSignedIn ? "styleUnavailable" : "styleSignIn");
            AccountStyleValue.Text = loc.Get(styleKey);
            LimitedStyleLabel.Text = loc.Get("styleLimited");
            LimitedStyleLabel.Visibility = style?.Limited == true ? Visibility.Visible : Visibility.Collapsed;
            AccountStyleSwatch.Fill = new SolidColorBrush(theme.Palette.Accent);
            AccountStyleSwatch.Visibility = style is null ? Visibility.Collapsed : Visibility.Visible;

            SyncThemePackControls(loc, theme, settings, packs);

            SaveStatusText.Text = loc.Get("appearanceSaveUnavailable");
            SaveStatusText.Visibility = theme.SaveFailed ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _loading = false;
        }
    }

    private void SyncThemePackControls(
        LocalizationService loc,
        ThemeService theme,
        LauncherAppearanceSettings settings,
        ThemePackService packs)
    {
        ThemePacksHeading.Text = loc.Get("themePacksHeading");
        ThemePacksDescription.Text = loc.Get("themePacksDescription");
        ThemePackLabel.Text = loc.Get("themePackLabel");
        ThemeGroupsLabel.Text = loc.Get("themeGroupsLabel");
        ThemeIntroToggle.Header = loc.Get("themeIntroGroup");
        ThemeColorOverrideToggle.Header = loc.Get("themeColorOverrideGroup");
        ThemeLoadingToggle.Header = loc.Get("themeLoadingGroup");
        ThemeIntroToggle.OnContent = ThemeColorOverrideToggle.OnContent = ThemeLoadingToggle.OnContent = loc.Get("themeGroupOn");
        ThemeIntroToggle.OffContent = ThemeColorOverrideToggle.OffContent = ThemeLoadingToggle.OffContent = loc.Get("themeGroupOff");
        ThemePackInstallButton.Content = loc.Get("themePackInstall");
        ThemePackPreviewIntroButton.Content = loc.Get("themePackPreviewLauncher");
        ThemePackPreviewLoadingButton.Content = loc.Get("themePackPreviewGame");
        ThemePackRemoveButton.Content = loc.Get("themePackRemove");
        ThemeKeySoundLabel.Text = loc.Get("themeKeySound");
        ThemeSoundDescription.Text = loc.Get("themeSoundDescription");
        ThemeStatusBarScaleLabel.Text = loc.Get("themeStatusBarScale");

        AutomationProperties.SetLabeledBy(ActiveThemePackComboBox, ThemePackLabel);
        AutomationProperties.SetLabeledBy(ThemeKeySoundComboBox, ThemeKeySoundLabel);
        AutomationProperties.SetLabeledBy(ThemeStatusBarScaleSlider, ThemeStatusBarScaleLabel);
        AutomationProperties.SetName(ThemePackColorSwatch, loc.Get("themePackLabel"));

        // Populate installed theme packs without DropDown disruption.
        if (!ActiveThemePackComboBox.IsDropDownOpen)
        {
            ActiveThemePackComboBox.Items.Clear();
            ActiveThemePackComboBox.Items.Add(new ComboBoxItem { Content = loc.Get("themePackNone"), Tag = string.Empty });
            foreach (var pack in packs.InstalledPacks)
                ActiveThemePackComboBox.Items.Add(new ComboBoxItem { Content = pack.DisplayName, Tag = pack.Id });

            string activeId = packs.ActivePack?.Id ?? string.Empty;
            SelectByTag(ActiveThemePackComboBox, activeId);
        }

        var selectedTheme = packs.ActivePack;
        bool hasIntro = ThemePackService.HasIntroContent(selectedTheme);
        ThemeIntroToggle.IsEnabled = hasIntro;
        ThemeIntroToggle.IsOn = selectedTheme is not null && settings.UseLauncherIntro;
        ThemeColorOverrideToggle.IsEnabled = selectedTheme?.DanmakuAccent is not null;
        ThemeColorOverrideToggle.IsOn = selectedTheme?.DanmakuAccent is not null && settings.UseThemeColorOverride;
        ThemeLoadingToggle.IsEnabled = selectedTheme is not null;
        ThemeLoadingToggle.IsOn = selectedTheme is not null && settings.UseGameLoadingScreen;

        if (selectedTheme?.DanmakuAccent is { } accent && LauncherPalette.TryParseColor(accent, out var color))
        {
            ThemePackColorSwatch.Fill = new SolidColorBrush(color);
            ThemePackColorSwatch.Visibility = Visibility.Visible;
            var culture = loc.Language switch
            {
                "en" => CultureInfo.GetCultureInfo("en-US"),
                "ja" => CultureInfo.GetCultureInfo("ja-JP"),
                _ => CultureInfo.CurrentCulture
            };
            ThemePackColorValue.Text = string.Format(
                culture,
                loc.Get("themePackColorFormat"),
                ThemeColorLabel(loc, selectedTheme.DanmakuColorId, selectedTheme.GameVariant),
                accent.ToUpperInvariant());
            ThemePackColorValue.Visibility = Visibility.Visible;
        }
        else
        {
            ThemePackColorSwatch.Visibility = Visibility.Collapsed;
            ThemePackColorValue.Text = loc.Get("themePackColorNone");
            ThemePackColorValue.Visibility = selectedTheme is null ? Visibility.Collapsed : Visibility.Visible;
        }

        if (!ThemeKeySoundComboBox.IsDropDownOpen)
        {
            ThemeKeySoundComboBox.Items.Clear();
            ThemeKeySoundComboBox.Items.Add(new ComboBoxItem { Content = loc.Get("themeKeySoundOff"), Tag = string.Empty });
            if (selectedTheme is not null)
            {
                foreach (var group in selectedTheme.ButtonSounds.GroupBy(sound => sound.ProfileId, StringComparer.Ordinal))
                {
                    var first = group.First();
                    ThemeKeySoundComboBox.Items.Add(new ComboBoxItem
                    {
                        Content = SoundProfileLabel(loc, first.ProfileLabel, group.Key),
                        Tag = group.Key
                    });
                }
            }
            string activeSound = settings.SelectedKeySoundProfileId ?? string.Empty;
            if (!TrySelectByTag(ThemeKeySoundComboBox, activeSound))
                ThemeKeySoundComboBox.SelectedIndex = 0;
        }

        ThemeKeySoundComboBox.IsEnabled = selectedTheme?.ButtonSounds.Count > 0;
        ThemePackPreviewIntroButton.IsEnabled = hasIntro;
        ThemePackPreviewLoadingButton.IsEnabled = selectedTheme is not null;
        ThemePackRemoveButton.IsEnabled = selectedTheme is not null;

        int clampedScale = Math.Clamp(settings.LoadingStatusBarScalePercent, 75, 140);
        ThemeStatusBarScaleSlider.Value = clampedScale;
        ThemeStatusBarScaleValue.Text = string.Format(loc.Get("themeStatusBarScaleFormat"), clampedScale);

        string status = packs.StatusMessage;
        if (string.IsNullOrEmpty(status) && packs.InstalledPacks.Count == 0)
            status = loc.Get("themePackEmpty");
        ThemePackStatus.Text = status;
        ThemePackStatus.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
        if (packs.StatusIsError && !theme.HighContrast && LauncherPalette.TryParseColor("#B42318", out var errorColor))
            ThemePackStatus.Foreground = new SolidColorBrush(errorColor);
        else
            ThemePackStatus.Foreground = (Brush)Application.Current.Resources["AppAccentStrongBrush"];
    }

    private static string ThemeColorLabel(LocalizationService loc, string? colorId, string variant) => colorId switch
    {
        "liberty-city-yellow" => loc.Get("styleLibertyCityYellow"),
        "los-santos-green" => loc.Get("styleLosSantosGreen"),
        "vice-city-pink" => loc.Get("styleViceCityPink"),
        _ => colorId ?? variant
    };

    private static string SoundProfileLabel(LocalizationService loc, string label, string id) => id switch
    {
        "gta-iv" => loc.Get("soundProfileGtaIv"),
        "gta-v" => loc.Get("soundProfileGtaV"),
        "gta-vi" => loc.Get("soundProfileGtaVi"),
        "vi-extracted" => loc.Get("soundProfileViExtracted"),
        _ => label
    };

    private static void SetComboLabels(ComboBox combo, params string[] labels)
    {
        for (int i = 0; i < combo.Items.Count && i < labels.Length; i++)
        {
            if (combo.Items[i] is ComboBoxItem item)
                item.Content = labels[i];
        }
    }

    private static void SelectByTag(ComboBox combo, string tag) => _ = TrySelectByTag(combo, tag);

    private static bool TrySelectByTag(ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && string.Equals(item.Tag as string, tag, StringComparison.Ordinal))
            {
                combo.SelectedIndex = i;
                return true;
            }
        }
        return false;
    }

    private void SettingCombo_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loading)
            return;

        var current = _services.Theme.Settings;
        var theme = Enum.TryParse<AppearanceTheme>((ThemeComboBox.SelectedItem as ComboBoxItem)?.Tag as string, out var parsedTheme)
            ? parsedTheme : current.Theme;
        var material = Enum.TryParse<AppearanceMaterial>((MaterialComboBox.SelectedItem as ComboBoxItem)?.Tag as string, out var parsedMat)
            ? parsedMat : current.Material;
        var style = Enum.TryParse<AppearanceWindowStyle>((WindowStyleComboBox.SelectedItem as ComboBoxItem)?.Tag as string, out var parsedStyle)
            ? parsedStyle : current.WindowStyle;
        var density = Enum.TryParse<AppearanceDensity>((DensityComboBox.SelectedItem as ComboBoxItem)?.Tag as string, out var parsedDensity)
            ? parsedDensity : current.Density;

        _services.ThemePacks.PlaySound("selected");
        _services.Theme.UpdateSettings(current with
        {
            Theme = theme,
            Material = material,
            WindowStyle = style,
            Density = density
        });
    }

    private void ActiveThemePackComboBox_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loading || (ActiveThemePackComboBox.SelectedItem as ComboBoxItem)?.Tag is not string id)
            return;

        _services.ThemePacks.PlaySound("selected");
        _services.ThemePacks.SelectActiveThemePack(id);
    }

    private void ThemeIntroToggle_Toggled(object sender, RoutedEventArgs args)
    {
        if (_loading)
            return;

        _services.ThemePacks.PlaySound("toggle");
        _services.Theme.UpdateSettings(_services.Theme.Settings with { UseLauncherIntro = ThemeIntroToggle.IsOn });
    }

    private void ThemeColorOverrideToggle_Toggled(object sender, RoutedEventArgs args)
    {
        if (_loading)
            return;

        _services.ThemePacks.PlaySound("toggle");
        _services.Theme.UpdateSettings(_services.Theme.Settings with { UseThemeColorOverride = ThemeColorOverrideToggle.IsOn });
    }

    private void ThemeLoadingToggle_Toggled(object sender, RoutedEventArgs args)
    {
        if (_loading)
            return;

        _services.ThemePacks.PlaySound("toggle");
        _services.Theme.UpdateSettings(_services.Theme.Settings with { UseGameLoadingScreen = ThemeLoadingToggle.IsOn });
    }

    private void ThemeKeySoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loading || (ThemeKeySoundComboBox.SelectedItem as ComboBoxItem)?.Tag is not string id)
            return;

        _services.Theme.UpdateSettings(_services.Theme.Settings with
        {
            SelectedKeySoundProfileId = string.IsNullOrEmpty(id) ? null : id
        });
        _services.ThemePacks.PlaySound("selected");
    }

    private void ThemeStatusBarScaleSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs args)
    {
        int scale = Math.Clamp((int)Math.Round(args.NewValue / 5d, MidpointRounding.AwayFromZero) * 5, 75, 140);
        ThemeStatusBarScaleValue.Text = string.Format(_services.Localization.Get("themeStatusBarScaleFormat"), scale);
        if (_loading || _services.Theme.Settings.LoadingStatusBarScalePercent == scale)
            return;

        _services.Theme.UpdateSettings(_services.Theme.Settings with { LoadingStatusBarScalePercent = scale });
    }

    private void ThemeStatusBarScaleSlider_PointerReleased(object sender, PointerRoutedEventArgs args)
    {
        if (sender is not Slider { IsEnabled: true } slider)
            return;

        var point = args.GetCurrentPoint(slider);
        if (point.PointerDeviceType != PointerDeviceType.Mouse ||
            point.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonReleased)
        {
            _services.ThemePacks.PlaySound("progress");
        }
    }

    private async void ThemePackInstallButton_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        await _services.ThemePacks.InstallThemePackAsync();
    }

    private async void ThemePackRemoveButton_Click(object sender, RoutedEventArgs args)
    {
        if (_services.ThemePacks.ActivePack is { } theme)
        {
            _services.ThemePacks.PlaySound("selected");
            await _services.ThemePacks.UninstallThemePackAsync(theme.Id);
        }
    }

    private async void ThemePackPreviewIntroButton_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        await _services.ThemePacks.PreviewThemeAsync(LauncherThemePreviewKind.LauncherIntro);
    }

    private async void ThemePackPreviewLoadingButton_Click(object sender, RoutedEventArgs args)
    {
        _services.ThemePacks.PlaySound("selected");
        await _services.ThemePacks.PreviewThemeAsync(LauncherThemePreviewKind.GameLoading);
    }
}
