using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views;

public sealed partial class SavesAndPathsPage : Page
{
    private readonly AppServices _services = AppServices.Current;

    public SavesAndPathsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Locations.StateChanged += OnChanged;

        ApplyDensity();
        SyncAll();
        UpdateResponsiveLayout(ActualWidth);
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Locations.StateChanged -= OnChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs args) => ApplyDensity();
    private void OnChanged(object? sender, EventArgs args) => SyncAll();
    private void OnSizeChanged(object sender, SizeChangedEventArgs args) => UpdateResponsiveLayout(args.NewSize.Width);

    private void ApplyDensity()
    {
        PageRoot.Padding = _services.Theme.PagePadding;
        PageRoot.Spacing = _services.Theme.PageSpacing;
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
            return;

        bool stack = width < 580;

        ArrangeCardAction(GamePathInfo, GamePathButton, stack);
        ArrangeCardAction(RepoPathInfo, RepositoryPathButton, stack);
        ArrangeCardAction(SavesCardInfo, SavesBrowseButton, stack);

        Grid.SetRow(ShaderButtonsPanel, stack ? 1 : 0);
        Grid.SetColumn(ShaderButtonsPanel, stack ? 0 : 1);
        Grid.SetColumnSpan(ShaderButtonsPanel, stack ? 2 : 1);
        ShaderButtonsPanel.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private static void ArrangeCardAction(FrameworkElement info, FrameworkElement action, bool stack)
    {
        Grid.SetColumnSpan(info, stack ? 2 : 1);
        Grid.SetRow(action, stack ? 1 : 0);
        Grid.SetColumn(action, stack ? 1 : 2);
        Grid.SetColumnSpan(action, stack ? 2 : 1);
        action.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private void SyncAll()
    {
        var loc = _services.Localization;
        var state = _services.Locations;

        PageHeading.Text = loc.Get("savesPathsHeading");
        PageSubtitle.Text = loc.Get("savesPathsSubtitle");
        PreviewNoticeText.Text = loc.Get("gameLocationsPreviewNotice");

        LocationsHeading.Text = loc.Get("gameLocationsHeading");
        GamePathLabel.Text = loc.Get("gameExecutableLabel");
        GamePathHint.Text = loc.Get("gameExecutableHint");
        GamePathValue.Text = state.GamePathDisplay;
        GamePathButton.Content = state.GameActionLabel;
        AutomationProperties.SetName(GamePathButton, $"{GamePathLabel.Text} · {GamePathButton.Content}");

        RepositoryPathLabel.Text = loc.Get("repositoryDirectoryLabel");
        RepositoryPathValue.Text = state.RepositoryPathDisplay;
        RepositoryPathButton.Content = state.RepositoryActionLabel;
        AutomationProperties.SetName(RepositoryPathButton, $"{RepositoryPathLabel.Text} · {RepositoryPathButton.Content}");

        ShaderPathLabel.Text = loc.Get("shaderCachePathLabel");
        ShaderPathValue.Text = state.ShaderPathDisplay;
        ShaderSizeLabel.Text = loc.Get("shaderCacheSizeLabel");
        ShaderSizeValue.Text = state.ShaderSizeDisplay;
        ShaderPathButton.Content = state.ShaderActionLabel;
        ShaderClearButton.Content = loc.Get("shaderCacheClear");
        ShaderPathButton.IsEnabled = state.DemoGameSelected;
        ShaderClearButton.IsEnabled = state.DemoGameSelected;
        AutomationProperties.SetName(ShaderPathButton, $"{ShaderPathLabel.Text} · {ShaderPathButton.Content}");

        LocationsStatusText.Text = state.StatusText ?? string.Empty;
        LocationsStatusText.Visibility = state.HasStatus ? Visibility.Visible : Visibility.Collapsed;

        SavesHeading.Text = loc.Get("savesHeading");
        SavesUnavailableTitle.Text = loc.Get("savesUnavailableTitle");
        SavesUnavailableBody.Text = loc.Get("savesUnavailableBody");
        SavesBrowseButton.Content = loc.Get("savesBrowsePreviewAction");
        SavesNoticeText.Text = loc.Get("savesBrowsePreviewUnavailable");
        SavesNoticeText.Visibility = state.SavesNoticeVisible ? Visibility.Visible : Visibility.Collapsed;

        SavesEmptyTitle.Text = loc.Get("savesEmptyTitle");
        SavesEmptyBody.Text = loc.Get("savesEmptyBody");
    }

    private void GamePathButton_Click(object sender, RoutedEventArgs args) => _services.Locations.ToggleGamePath();
    private void RepositoryPathButton_Click(object sender, RoutedEventArgs args) => _services.Locations.ToggleRepositoryPath();
    private void ShaderPathButton_Click(object sender, RoutedEventArgs args) => _services.Locations.ToggleShaderPath();
    private void ShaderClearButton_Click(object sender, RoutedEventArgs args) => _services.Locations.ClearShaderCache();
    private void SavesBrowse_Click(object sender, RoutedEventArgs args) => _services.Locations.TriggerSavesBrowsePreview();
}
