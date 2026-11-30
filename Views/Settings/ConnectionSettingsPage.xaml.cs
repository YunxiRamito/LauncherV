using System.Globalization;
using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views.Settings;

public sealed partial class ConnectionSettingsPage : Page
{
    private readonly AppServices _services = AppServices.Current;
    private bool _loading;

    public ConnectionSettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Connection.ConnectionChanged += OnChanged;

        ApplyDensity();
        SyncAll();
        _services.Connection.EnsureStartupProbe();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Connection.ConnectionChanged -= OnChanged;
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
            var conn = _services.Connection;
            var settings = conn.Settings;

            PageHeading.Text = loc.Get("connection");
            RouteTitle.Text = loc.GetConnection("routeTitle");
            RouteHint.Text = loc.GetConnection("routeHint");
            LatencyButtonLabel.Text = loc.GetConnection("runTest");
            LatencyButton.IsEnabled = !conn.IsProbing;
            AutomationProperties.SetName(LatencyButton, LatencyButtonLabel.Text);

            AutoTitle.Text = loc.GetConnection("autoTitle");
            AutomaticToggle.OnContent = loc.GetConnection("on");
            AutomaticToggle.OffContent = loc.GetConnection("off");
            AutomaticToggle.IsOn = settings.AutomaticSource;

            ProxyTitle.Text = loc.GetConnection("proxyTitle");
            ProxyHint.Text = loc.GetConnection("proxyHint");
            DirectRadio.Content = loc.GetConnection("proxyDisabled");
            SystemRadio.Content = loc.GetConnection("proxySystem");
            CustomRadio.Content = loc.GetConnection("proxyCustom");
            DirectRadio.IsChecked = settings.ProxyMode == LauncherProxyMode.Disabled;
            SystemRadio.IsChecked = settings.ProxyMode == LauncherProxyMode.System;
            CustomRadio.IsChecked = settings.ProxyMode == LauncherProxyMode.Custom;

            ProtocolLabel.Text = loc.GetConnection("proxyProtocol");
            HostLabel.Text = loc.GetConnection("proxyHost");
            PortLabel.Text = loc.GetConnection("proxyPort");
            ProtocolSelector.SelectedIndex = (int)settings.ProxyProtocol;

            if (HostBox.FocusState == FocusState.Unfocused)
                HostBox.Text = settings.ProxyHost;
            if (PortBox.FocusState == FocusState.Unfocused)
                PortBox.Text = settings.ProxyPort.ToString(CultureInfo.InvariantCulture);

            CustomProxyPanel.Visibility = settings.ProxyMode == LauncherProxyMode.Custom
                ? Visibility.Visible
                : Visibility.Collapsed;

            DownloadTitle.Text = loc.GetConnection("proxyDownloads");
            DownloadHint.Text = loc.GetConnection("proxyDownloadsHint");
            DownloadToggle.OnContent = loc.GetConnection("on");
            DownloadToggle.OffContent = loc.GetConnection("off");
            DownloadToggle.IsOn = settings.ProxyDownloads;

            WebsiteTitle.Text = loc.GetConnection("proxyWebsite");
            WebsiteHint.Text = loc.GetConnection("proxyWebsiteHint");
            WebsiteToggle.OnContent = loc.GetConnection("on");
            WebsiteToggle.OffContent = loc.GetConnection("off");
            WebsiteToggle.IsOn = settings.ProxyWebsite;

            InvalidAddressText.Text = loc.GetConnection("proxyInvalid");
            SaveStatusText.Text = conn.SaveFailed ? loc.GetConnection("saveError") : string.Empty;
            SaveStatusText.Visibility = conn.SaveFailed ? Visibility.Visible : Visibility.Collapsed;

            RefreshSourceOptions(settings);
            UpdateRouteStatus(settings);
        }
        finally
        {
            _loading = false;
        }
    }

    private void RefreshSourceOptions(LauncherConnectionSettings settings)
    {
        if (SourceSelector.IsDropDownOpen)
            return;

        var conn = _services.Connection;
        SourceSelector.Items.Clear();
        foreach (var route in LauncherConnectionRoutes.All)
        {
            string label = conn.HasProbeResults || conn.ProbeFailed
                ? $"{route.Label} · {FormatProbe(route.Source)}"
                : route.Label;
            var item = new ComboBoxItem { Content = label, Tag = route.Source };
            AutomationProperties.SetName(item, label);
            SourceSelector.Items.Add(item);
            if (route.Source == settings.ManualSource)
                SourceSelector.SelectedItem = item;
        }
    }

    private string FormatProbe(LauncherConnectionSource source)
    {
        var loc = _services.Localization;
        var conn = _services.Connection;
        if (conn.ProbeFailed)
            return loc.GetConnection("testUnavailable");
        if (!conn.HasProbeResults)
            return loc.GetConnection("testNotRun");
        if (!conn.ProbeResults.TryGetValue(source, out var result))
            return loc.GetConnection("testUnavailable");
        return result.State switch
        {
            LauncherProbeState.Reachable => $"{result.Milliseconds} ms",
            LauncherProbeState.TimedOut => loc.GetConnection("testTimeout"),
            _ => loc.GetConnection("testUnavailable")
        };
    }

    private void UpdateRouteStatus(LauncherConnectionSettings settings)
    {
        var loc = _services.Localization;
        var conn = _services.Connection;
        var results = conn.ProbeResults;
        var active = LauncherConnectionRoutes.Select(settings, results);
        string activeLabel = LauncherConnectionRoutes.All.FirstOrDefault(r => r.Source == active)?.Label ?? "GitHub";

        string routeKey = settings.AutomaticSource && (!conn.HasProbeResults ||
            !results.TryGetValue(active, out var result) || result.State != LauncherProbeState.Reachable)
            ? "routeFallback"
            : "routeActive";

        EffectiveRouteText.Text = string.Format(loc.CurrentCulture, loc.GetConnection(routeKey), activeLabel);

        if (conn.IsProbing)
        {
            TestStatusText.Text = loc.GetConnection("testInProgress");
        }
        else if (conn.ProbeFailed)
        {
            TestStatusText.Text = loc.GetConnection("testUnavailable");
        }
        else if (conn.HasProbeResults)
        {
            int reachable = results.Values.Count(r => r.State == LauncherProbeState.Reachable);
            TestStatusText.Text = string.Format(loc.CurrentCulture, loc.GetConnection("testComplete"), reachable, LauncherConnectionRoutes.All.Count);
        }
        else
        {
            TestStatusText.Text = loc.GetConnection("testNotRun");
        }
    }

    private void CommitChanges()
    {
        if (_loading)
            return;

        var current = _services.Connection.Settings;
        var mode = CustomRadio.IsChecked == true ? LauncherProxyMode.Custom
            : SystemRadio.IsChecked == true ? LauncherProxyMode.System
            : LauncherProxyMode.Disabled;

        var protocol = ProtocolSelector.SelectedIndex switch
        {
            (int)LauncherProxyProtocol.Https => LauncherProxyProtocol.Https,
            (int)LauncherProxyProtocol.Socks5 => LauncherProxyProtocol.Socks5,
            _ => LauncherProxyProtocol.Http
        };

        var selectedSource = SourceSelector.SelectedItem is ComboBoxItem { Tag: LauncherConnectionSource source }
            ? source
            : current.ManualSource;

        var candidate = current with
        {
            ManualSource = selectedSource,
            AutomaticSource = AutomaticToggle.IsOn,
            ProxyMode = mode,
            ProxyProtocol = protocol,
            ProxyDownloads = DownloadToggle.IsOn,
            ProxyWebsite = WebsiteToggle.IsOn
        };

        if (mode == LauncherProxyMode.Custom)
        {
            if (LauncherConnectionSettings.TryNormalizeHost(HostBox.Text, out string host) &&
                LauncherConnectionSettings.TryParsePort(PortBox.Text, out int port))
            {
                candidate = candidate with { ProxyHost = host, ProxyPort = port };
                InvalidAddressText.Visibility = Visibility.Collapsed;
            }
            else
            {
                InvalidAddressText.Visibility = Visibility.Visible;
            }
        }
        else
        {
            InvalidAddressText.Visibility = Visibility.Collapsed;
        }

        _services.Connection.ApplySettings(candidate);
    }

    private void Source_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (!_loading && SourceSelector.SelectedItem is ComboBoxItem { Tag: LauncherConnectionSource })
            CommitChanges();
    }

    private void Automatic_Toggled(object sender, RoutedEventArgs args) => CommitChanges();
    private void ProxyMode_Checked(object sender, RoutedEventArgs args) => CommitChanges();
    private void Protocol_Changed(object sender, SelectionChangedEventArgs args) => CommitChanges();
    private void Scope_Toggled(object sender, RoutedEventArgs args) => CommitChanges();

    private void Address_TextChanged(object sender, TextChangedEventArgs args)
    {
        if (_loading || CustomRadio.IsChecked != true)
            return;

        if (LauncherConnectionSettings.TryNormalizeHost(HostBox.Text, out _) &&
            LauncherConnectionSettings.TryParsePort(PortBox.Text, out _))
        {
            InvalidAddressText.Visibility = Visibility.Collapsed;
            CommitChanges();
        }
        else
        {
            InvalidAddressText.Visibility = Visibility.Visible;
        }
    }

    private void Address_LostFocus(object sender, RoutedEventArgs args)
    {
        if (CustomRadio.IsChecked == true &&
            (!LauncherConnectionSettings.TryNormalizeHost(HostBox.Text, out _) ||
             !LauncherConnectionSettings.TryParsePort(PortBox.Text, out _)))
        {
            InvalidAddressText.Visibility = Visibility.Visible;
        }
    }

    private void Latency_Click(object sender, RoutedEventArgs args) => _services.Connection.StartLatencyProbe();
}
