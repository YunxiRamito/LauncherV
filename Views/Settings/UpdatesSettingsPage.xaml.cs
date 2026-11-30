using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views.Settings;

public sealed partial class UpdatesSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;

    public UpdatesSettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Updates.StateChanged += OnChanged;

        ApplyDensity();
        SyncAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Updates.StateChanged -= OnChanged;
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
        var loc = _services.Localization;
        var upd = _services.Updates;

        PageHeading.Text = loc.Get("updates");
        CurrentVersionLabel.Text = loc.Get("updateCurrentVersion");
        DisplayVersionValue.Text = "v" + LauncherBuildInfo.DisplayVersion;
        FileVersionValue.Text = $"({LauncherBuildInfo.Version})";

        UpdateSourceLabel.Text = loc.Get("updateSource");
        UpdateSourceValue.Text = loc.Get(upd.IsConfigured ? "updateSourceConfigured" : "updateSourceNotConfigured");

        UpdateStatusLabel.Text = loc.Get("updateStatus");
        UpdateStatusValue.Text = upd.StatusText;

        UpdateProgressRing.IsActive = upd.IsWorking;
        UpdateProgressRing.Visibility = upd.IsWorking ? Visibility.Visible : Visibility.Collapsed;

        UpdateProgressBar.Visibility = upd.Progress.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (upd.Progress is { } pct)
            UpdateProgressBar.Value = pct;

        if (upd.AvailableVersion is { } ver)
        {
            UpdateAvailableValue.Text = loc.Format("updateAvailableFormat", ver);
            UpdateAvailableValue.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateAvailableValue.Visibility = Visibility.Collapsed;
        }

        CheckUpdatesButton.Content = loc.Get("updateCheck");
        CheckUpdatesButton.IsEnabled = !upd.IsWorking;

        InstallUpdateButton.Content = loc.Get("updateInstall");
        InstallUpdateButton.Visibility = upd.AvailableVersion is not null ? Visibility.Visible : Visibility.Collapsed;
        InstallUpdateButton.IsEnabled = upd.CanInstall;

        SafetyNoteText.Text = loc.Get("updateSafetyNote");
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs args) => _ = _services.Updates.CheckForUpdatesAsync();

    private void InstallUpdate_Click(object sender, RoutedEventArgs args) =>
        _ = _services.Updates.DownloadAndInstallAsync(() => _services.RequestCloseWindow?.Invoke());
}
