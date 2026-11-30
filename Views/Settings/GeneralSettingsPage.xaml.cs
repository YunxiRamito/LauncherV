using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views.Settings;

public sealed partial class GeneralSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private bool _loading;

    public GeneralSettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        ApplyDensity();
        SyncAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs args) => ApplyDensity();
    private void OnChanged(object? sender, EventArgs args) => SyncAll();

    private void ApplyDensity()
    {
        PageRoot.Padding = _services.Theme.PagePadding;
        PageRoot.Spacing = _services.Theme.PageSpacing;
    }

    private void SyncAll()
    {
        _loading = true;
        try
        {
            var loc = _services.Localization;
            PageHeading.Text = loc.Get("general");

            LanguageLabel.Text = loc.Get("appearanceLanguage");
            LanguageHint.Text = loc.Get("appearanceLanguageHint");
            if (LanguageComboBox.Items[0] is ComboBoxItem autoItem)
                autoItem.Content = loc.Get("appearanceLanguageAuto");
            AutomationProperties.SetLabeledBy(LanguageComboBox, LanguageLabel);

            string currentLang = _services.Theme.Settings.Language;
            for (int i = 0; i < LanguageComboBox.Items.Count; i++)
            {
                if (LanguageComboBox.Items[i] is ComboBoxItem item && string.Equals(item.Tag as string, currentLang, StringComparison.Ordinal))
                {
                    LanguageComboBox.SelectedIndex = i;
                    break;
                }
            }

            DashboardHeading.Text = loc.Get("dashboardCardsHeading");
            DashboardDescription.Text = loc.Get("dashboardCardsDescription");
            ProgressTitle.Text = loc.Get("dashboardProgress");
            ProgressDescription.Text = loc.Get("dashboardProgressOptionDescription");
            TimelineTitle.Text = loc.Get("dashboardTimeline");
            TimelineDescription.Text = loc.Get("dashboardTimelineOptionDescription");
            ArchiveTitle.Text = loc.Get("dashboardArchive");
            ArchiveDescription.Text = loc.Get("dashboardArchiveOptionDescription");

            var options = _services.Dashboard.Options;
            ProgressToggle.IsOn = options.ShowProjectProgress;
            TimelineToggle.IsOn = options.ShowNewsTimeline;
            ArchiveToggle.IsOn = options.ShowEngineeringArchive;

            AutomationProperties.SetName(ProgressToggle, ProgressTitle.Text);
            AutomationProperties.SetName(TimelineToggle, TimelineTitle.Text);
            AutomationProperties.SetName(ArchiveToggle, ArchiveTitle.Text);
        }
        finally
        {
            _loading = false;
        }
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loading || LanguageComboBox.SelectedItem is not ComboBoxItem { Tag: string lang })
            return;

        var updated = _services.Theme.Settings with { Language = lang };
        _services.Theme.UpdateSettings(updated);
    }

    private void DashboardOption_Toggled(object sender, RoutedEventArgs args)
    {
        if (_loading)
            return;

        var options = new LauncherDashboardCardOptions(ProgressToggle.IsOn, TimelineToggle.IsOn, ArchiveToggle.IsOn);
        bool saved = _services.Dashboard.UpdateOptions(options);
        DashboardStatusText.Text = _services.Localization.Get(saved ? "dashboardSettingsSaved" : "dashboardSettingsSaveUnavailable");
        DashboardStatusText.Visibility = Visibility.Visible;
    }
}
