using LauncherVI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LauncherVI.Views;

public sealed partial class RepositoriesPage : Page
{
    private readonly AppServices _services = AppServices.Current;

    public RepositoriesPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged += OnStateChanged;
        _services.Theme.ThemeChanged += OnThemeChanged;
        _services.Repositories.StateChanged += OnStateChanged;

        ApplyDensity();
        ApplyLocalization();
        SyncState();
        ApplyFilter();
        UpdateResponsiveGrid(ActualWidth);
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _services.Localization.LanguageChanged -= OnStateChanged;
        _services.Theme.ThemeChanged -= OnThemeChanged;
        _services.Repositories.StateChanged -= OnStateChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs args) => ApplyDensity();

    private void OnStateChanged(object? sender, EventArgs args)
    {
        ApplyLocalization();
        SyncState();
    }

    private void ApplyDensity()
    {
        PageRoot.Padding = _services.Theme.PagePadding;
        PageRoot.Spacing = _services.Theme.PageSpacing;
    }

    private void ApplyLocalization()
    {
        var loc = _services.Localization;
        PageHeading.Text = loc.Get("repositoryHeading");
        PageSubtitle.Text = loc.Get("repositoryDescription");
        DemoBannerTitle.Text = loc.Get("repositoryDemoBannerTitle");
        DemoBannerBody.Text = loc.Get("repositoryDemoBannerBody");

        LocalHeading.Text = loc.Get("repositoryLocalHeading");
        LocalCountBadge.Text = loc.Get("repositoryLocalCount");
        LocalEmptyTitle.Text = loc.Get("repositoryLocalEmptyTitle");
        LocalEmptyBody.Text = loc.Get("repositoryLocalEmptyBody");

        LocalActionsTitle.Text = loc.Get("repositoryLocalActionsPreviewTitle");
        LocalActionsBody.Text = loc.Get("repositoryLocalActionsPreviewBody");
        LocalUpdatePreviewButton.Content = loc.Get("repositoryUpdatePreviewAction");
        ToolTipService.SetToolTip(LocalUpdatePreviewButton, loc.Get("repositoryUpdatePreviewTooltip"));

        string menuTip = loc.Get("repositoryLocalActionsPreviewTooltip");
        ToolTipService.SetToolTip(LocalMorePreviewButton, menuTip);
        AutomationProperties.SetName(LocalMorePreviewButton, menuTip);
        LocalMoveUpItem.Text = loc.Get("repositoryMoveUpAction");
        LocalMoveDownItem.Text = loc.Get("repositoryMoveDownAction");
        LocalUninstallItem.Text = loc.Get("repositoryUninstallAction");

        CandidatesHeading.Text = loc.Get("repositoryCandidatesHeading");
        CandidatesDescription.Text = loc.Get("repositoryCandidatesDescription");
        FilterTextBox.PlaceholderText = loc.Get("repositoriesSearchPlaceholder");

        DemoProgressTitle.Text = loc.Get("repositoryDemoProgressTitle");
        DemoCancelLabel.Text = loc.Get("repositoryDemoCancel");
        AutomationProperties.SetName(DemoCancelButton, DemoCancelLabel.Text);
    }

    private void SyncState()
    {
        var repo = _services.Repositories;
        var loc = _services.Localization;

        DemoProgressCard.Visibility = repo.IsDemoVisible ? Visibility.Visible : Visibility.Collapsed;
        DemoProgressBar.Value = repo.DemoProgress;
        DemoProgressPercent.Text = repo.DemoPercentText;
        DemoProgressStep.Text = repo.DemoStepText;
        DemoCancelButton.Visibility = repo.IsDemoRunning ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(DemoProgressBar,
            loc.Format("repositoryDemoProgressAutomationFormat", (int)repo.DemoProgress));

        ActionNoticeBanner.Visibility = repo.HasActionNotice ? Visibility.Visible : Visibility.Collapsed;
        ActionNoticeText.Text = repo.ActionNoticeText ?? string.Empty;
    }

    private void ApplyFilter()
    {
        string query = FilterTextBox.Text?.Trim() ?? string.Empty;
        var items = _services.Repositories.Items;
        CandidatesRepeater.ItemsSource = string.IsNullOrEmpty(query)
            ? items
            : items.Where(i => i.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs args) => UpdateResponsiveGrid(args.NewSize.Width);

    private void UpdateResponsiveGrid(double width)
    {
        if (width <= 0)
            return;

        bool stackLocal = width < 700;
        Grid.SetRow(LocalActionsCard, stackLocal ? 1 : 0);
        Grid.SetColumn(LocalActionsCard, stackLocal ? 0 : 1);
        Grid.SetColumnSpan(LocalActionsCard, stackLocal ? 2 : 1);
        Grid.SetColumnSpan(LocalSummaryCard, stackLocal ? 2 : 1);

        bool stackFilter = width < 620;
        Grid.SetColumnSpan(CandidatesHeaderCopy, stackFilter ? 2 : 1);
        Grid.SetRow(FilterTextBox, stackFilter ? 1 : 0);
        Grid.SetColumn(FilterTextBox, stackFilter ? 0 : 1);
        Grid.SetColumnSpan(FilterTextBox, stackFilter ? 2 : 1);
        FilterColumn.Width = stackFilter ? new GridLength(0) : new GridLength(240);
    }

    private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs args) => ApplyFilter();

    private void DemoCancel_Click(object sender, RoutedEventArgs args) => _services.Repositories.StopDemo();

    private void LocalUpdatePreview_Click(object sender, RoutedEventArgs args) =>
        _services.Repositories.ShowActionNotice("repositoryUpdatePreviewTooltip");

    private void LocalMenuPreview_Click(object sender, RoutedEventArgs args) =>
        _services.Repositories.ShowActionNotice("repositoryActionUnavailable");

    private void RowUpdateButton_Loaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Button btn)
            return;
        var loc = _services.Localization;
        btn.Content = loc.Get("repositoryUpdatePreviewAction");
        ToolTipService.SetToolTip(btn, loc.Get("repositoryUpdatePreviewTooltip"));
    }

    private void RowInstallButton_Loaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Button btn || btn.Tag is not RepositoryCandidateItem item)
            return;
        var loc = _services.Localization;
        ToolTipService.SetToolTip(btn, loc.Get("repositoryInstallTooltip"));
        AutomationProperties.SetName(btn, loc.Format("repositoryInstallActionFormat", item.Name));
    }

    private void RowUpdatePreview_Click(object sender, RoutedEventArgs args) =>
        _services.Repositories.ShowActionNotice("repositoryUpdatePreviewTooltip");

    private void RowInstall_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: RepositoryCandidateItem item })
            _services.Repositories.StartDemo(item);
    }
}
