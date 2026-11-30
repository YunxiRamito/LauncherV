using System.Globalization;
using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LauncherVI.Views.Settings;

public sealed partial class AccountSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private bool _prefsReady;

    public AccountSettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Account.AccountChanged += OnChanged;
        _services.Account.PreferencesChanged += OnPreferencesChanged;

        ApplyDensity();
        SyncAccount();
        SyncPreferences();

        if (_services.Account.IsSignedIn && _services.Account.CanEditPreferences && _services.Account.Preferences is null)
            _ = _services.Account.LoadPreferencesAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Account.AccountChanged -= OnChanged;
        _services.Account.PreferencesChanged -= OnPreferencesChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs args) => ApplyDensity();
    private void OnChanged(object? sender, EventArgs args) => SyncAccount();
    private void OnPreferencesChanged(object? sender, EventArgs args) => SyncPreferences();

    private void ApplyDensity()
    {
        PageRoot.Padding = _services.Theme.PagePadding;
        PageRoot.Spacing = _services.Theme.PageSpacing;
    }

    private void SyncAccount()
    {
        var loc = _services.Localization;
        var acct = _services.Account;

        PageHeading.Text = loc.Get("account");
        UsernameLabel.Text = loc.Get("accountUsername");
        UidLabel.Text = loc.Get("accountUid");
        RankLabel.Text = loc.Get("accountRank");
        DanmakuStyleLabel.Text = loc.Get("accountDanmakuStyle");
        OpenAuthPageLabel.Text = loc.Get("accountOpenPage");
        AuthPageHint.Text = loc.Get("accountOpenHint");
        PersonalCenterLabel.Text = loc.Get("accountMenuPersonalCenter");

        AccountAvatar.ProfilePicture = acct.IsSignedIn ? acct.Avatar : null;
        AccountAvatar.DisplayName = acct.IsSignedIn ? acct.DisplayNickname : string.Empty;
        AccountAvatar.Initials = acct.IsSignedIn ? acct.DisplayInitials : string.Empty;

        NicknameText.Text = acct.IsSignedIn ? acct.DisplayNickname : loc.Get("guest");

        string? status = acct.StatusKey is { } key ? loc.Get(key) : null;
        StatusText.Text = status ?? string.Empty;
        StatusText.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;

        bool showAuthOpen = acct.IsSigningIn && acct.AuthorizationPageReady;
        OpenAuthPageButton.Visibility = showAuthOpen ? Visibility.Visible : Visibility.Collapsed;
        AuthPageHint.Visibility = showAuthOpen ? Visibility.Visible : Visibility.Collapsed;

        DetailsCard.Visibility = acct.IsSignedIn ? Visibility.Visible : Visibility.Collapsed;
        PersonalCenterButton.Visibility = acct.IsSignedIn ? Visibility.Visible : Visibility.Collapsed;

        if (acct.Account is { } profile)
        {
            UsernameValue.Text = profile.Username;
            UidValue.Text = profile.Uid.ToString(CultureInfo.InvariantCulture);

            RankBadgesControl.ItemsSource = acct.WornBadges;
            RankBadgesControl.Visibility = acct.WornBadges.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            RankEmptyText.Text = loc.Get("accountNoRank");
            RankEmptyText.Visibility = acct.WornBadges.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            var style = profile.DanmakuStyle;
            DanmakuStyleValue.Text = loc.Get(style?.LabelKey ?? "styleUnavailable");
            DanmakuLimitedText.Text = loc.Get("styleLimited");
            DanmakuLimitedBadge.Visibility = style?.Limited == true ? Visibility.Visible : Visibility.Collapsed;
            if (style is not null && LauncherPalette.TryParseColor(style.Accent, out var color))
            {
                DanmakuSwatch.Fill = new SolidColorBrush(color);
                DanmakuSwatch.Visibility = Visibility.Visible;
            }
            else
            {
                DanmakuSwatch.Visibility = Visibility.Collapsed;
            }
        }

        if (acct.IsSigningIn)
        {
            AccountActionIcon.Glyph = "\uE711";
            AccountActionLabel.Text = loc.Get("accountCancel");
        }
        else if (acct.IsSignedIn)
        {
            AccountActionIcon.Glyph = "\uF3B1";
            AccountActionLabel.Text = loc.Get("accountSignOut");
        }
        else
        {
            AccountActionIcon.Glyph = "\uE774";
            AccountActionLabel.Text = loc.Get("accountSignIn");
        }

        AutomationProperties.SetName(AccountActionButton, AccountActionLabel.Text);
    }

    private void SyncPreferences()
    {
        var loc = _services.Localization;
        var acct = _services.Account;

        PreferencesHeading.Text = loc.Get("accountPreferencesHeading");
        ColorPrefLabel.Text = loc.Get("accountPreferenceColor");
        TitlePrefLabel.Text = loc.Get("accountPreferenceTitle");
        TitlePrefHint.Text = loc.Get("accountPreferenceTitleHint");
        SavePrefsButton.Content = loc.Get("accountPreferenceSave");
        BundlesLabel.Text = loc.Get("accountBundlesHeading");
        BundlesEmptyText.Text = loc.Get("accountBundlesEmpty");

        if (!acct.IsSignedIn || !acct.CanEditPreferences)
        {
            PreferencesCard.Visibility = Visibility.Collapsed;
            _prefsReady = false;
            return;
        }

        var result = acct.Preferences;
        PrefsStatusText.Text = acct.PreferencesStatus ?? string.Empty;

        if (result is null)
        {
            PreferencesCard.Visibility = string.IsNullOrWhiteSpace(acct.PreferencesStatus) ? Visibility.Collapsed : Visibility.Visible;
            SavePrefsButton.IsEnabled = false;
            _prefsReady = false;
            return;
        }

        _prefsReady = false;
        PreferencesCard.Visibility = Visibility.Visible;

        var bundles = (result.Bundles ?? [])
            .Select(id => new LauncherPreferenceOption(id, loc.Get(LauncherPreferenceLabels.Bundle(id)!)))
            .ToArray();
        BundlesControl.ItemsSource = bundles;
        BundlesControl.Visibility = bundles.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BundlesEmptyText.Visibility = bundles.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BundlesSection.Visibility = result.Bundles is null ? Visibility.Collapsed : Visibility.Visible;

        ColorPrefComboBox.ItemsSource = result.Colors
            .Select(id => new LauncherPreferenceOption(id, loc.Get(LauncherPreferenceLabels.Color(id))))
            .ToArray();

        TitleModeComboBox.ItemsSource = new[]
        {
            new LauncherPreferenceOption("auto", loc.Get("accountPreferenceAuto")),
            new LauncherPreferenceOption("none", loc.Get("accountPreferenceNone")),
            new LauncherPreferenceOption("custom", loc.Get("accountPreferenceCustom"))
        };

        var titleOptions = LauncherRankBadgeData.Create(
            result.RankTags,
            loc.Get,
            result.Preferences.Color,
            _services.Theme.HighContrast,
            _services.Theme.ReduceMotion);
        CustomTitlesListView.ItemsSource = titleOptions;

        ColorPrefComboBox.SelectedValue = result.Preferences.Color;
        string mode = result.Preferences.RankTags is null ? "auto" : result.Preferences.RankTags.Length == 0 ? "none" : "custom";
        TitleModeComboBox.SelectedValue = mode;

        CustomTitlesListView.SelectedItems.Clear();
        if (result.Preferences.RankTags is { Length: > 0 } selectedRanks)
        {
            foreach (var opt in titleOptions.Where(o => selectedRanks.Contains(o.Id, StringComparer.Ordinal)))
                CustomTitlesListView.SelectedItems.Add(opt);
        }

        bool isCustom = mode == "custom";
        CustomTitlesListView.IsEnabled = isCustom;
        CustomTitlesListView.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        SavePrefsButton.IsEnabled = !acct.PreferencesBusy;
        _prefsReady = true;
    }

    private void PreferenceSelection_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (_prefsReady && !_services.Account.PreferencesBusy)
            SavePrefsButton.IsEnabled = true;
    }

    private void TitleMode_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        bool isCustom = TitleModeComboBox.SelectedValue as string == "custom";
        CustomTitlesListView.IsEnabled = isCustom;
        CustomTitlesListView.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        if (_prefsReady && !_services.Account.PreferencesBusy)
            SavePrefsButton.IsEnabled = true;
    }

    private void CustomTitles_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_prefsReady && !_services.Account.PreferencesBusy && TitleModeComboBox.SelectedValue as string == "custom")
            SavePrefsButton.IsEnabled = true;
    }

    private void SavePrefs_Click(object sender, RoutedEventArgs args)
    {
        if (!_prefsReady || _services.Account.PreferencesBusy ||
            ColorPrefComboBox.SelectedValue is not string color ||
            TitleModeComboBox.SelectedValue is not string mode)
            return;

        string[]? tags = mode switch
        {
            "auto" => null,
            "none" => [],
            "custom" => CustomTitlesListView.SelectedItems
                .OfType<LauncherRankBadgeData>()
                .Select(o => o.Id)
                .Distinct(StringComparer.Ordinal)
                .ToArray(),
            _ => null
        };

        _ = _services.Account.SavePreferencesAsync(color, tags);
    }

    private void AccountAction_Click(object sender, RoutedEventArgs args) => _ = _services.Account.ToggleSignInOrOutAsync();
    private void OpenAuthPage_Click(object sender, RoutedEventArgs args) => _ = _services.Account.OpenAuthorizationPageAsync();
    private void PersonalCenter_Click(object sender, RoutedEventArgs args) => _ = _services.Account.OpenPersonalCenterAsync();
}
