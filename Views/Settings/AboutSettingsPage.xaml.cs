using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views.Settings;

public sealed partial class AboutSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;

    public AboutSettingsPage()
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
        var loc = _services.Localization;
        PageHeading.Text = loc.Get("about");
        AboutDescriptionText.Text = loc.Get("aboutDescription");
        AboutVersionLabel.Text = loc.Get("aboutVersion");
        AboutVersionValue.Text = LauncherBuildInfo.DisplayVersion;
        AboutFileVersionLabel.Text = loc.Get("aboutFileVersion");
        AboutFileVersionValue.Text = LauncherBuildInfo.Version;
        ProtocolHeading.Text = loc.Get("aboutProtocolHeading");
        ProtocolBody.Text = loc.Get("aboutProtocolBody");
    }
}
