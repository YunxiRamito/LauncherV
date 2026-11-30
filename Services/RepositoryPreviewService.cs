using System.Collections.ObjectModel;
using LauncherVI.Core;
using Microsoft.UI.Xaml;

namespace LauncherVI.Services;

internal sealed class RepositoryCandidateItem : ObservableObject
{
    private double _demoProgress;
    private bool _isDemoActive;
    private string _demoStatusText = string.Empty;
    private string _statusText = string.Empty;

    public RepositoryCandidateItem(string name, bool showUpdatePreview)
    {
        Name = name;
        ShowUpdatePreview = showUpdatePreview;
    }

    public string Name { get; }
    public bool ShowUpdatePreview { get; }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public bool IsDemoActive
    {
        get => _isDemoActive;
        set => SetProperty(ref _isDemoActive, value);
    }

    public double DemoProgress
    {
        get => _demoProgress;
        set => SetProperty(ref _demoProgress, value);
    }

    public string DemoStatusText
    {
        get => _demoStatusText;
        set => SetProperty(ref _demoStatusText, value);
    }
}

internal sealed class RepositoryPreviewService : ObservableObject, IDisposable
{
    private static readonly string[] RepositoryNames =
    [
        "VIctory-NVIDIA",
        "VIctory-7900XTX",
        "AnyXboxX",
        "VIctory-Belobug-AMD",
        "DexNom/VIctory",
        "naixue2233/Yuk1-nvdia-gta6"
    ];

    private readonly LocalizationService _localization;
    private readonly DispatcherTimer _demoTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };

    private RepositoryCandidateItem? _activeDemoItem;
    private bool _demoRunning;
    private bool _demoVisible;
    private double _demoProgress;
    private string? _actionNoticeKey;
    private bool _disposed;

    public RepositoryPreviewService(LocalizationService localization)
    {
        _localization = localization;
        Items = new ObservableCollection<RepositoryCandidateItem>(
            RepositoryNames.Select((name, index) => new RepositoryCandidateItem(name, showUpdatePreview: index == 0)));

        _demoTimer.Tick += OnDemoTick;
        _noticeTimer.Tick += OnNoticeTimeout;
        _localization.LanguageChanged += (_, _) => RefreshLocalizedStrings();
        RefreshLocalizedStrings();
    }

    public event EventHandler? StateChanged;

    public ObservableCollection<RepositoryCandidateItem> Items { get; }
    public bool IsDemoVisible => _demoVisible;
    public bool IsDemoRunning => _demoRunning;
    public double DemoProgress => _demoProgress;
    public string DemoPercentText => $"{(int)_demoProgress}%";
    public string DemoStepText => _localization.Get(DemoStepKey());
    public string? ActionNoticeText => _actionNoticeKey is null ? null : _localization.Get(_actionNoticeKey);
    public bool HasActionNotice => _actionNoticeKey is not null;

    public void StartDemo(RepositoryCandidateItem item)
    {
        _demoTimer.Stop();
        _demoRunning = false;
        ResetPreviousDemoItem();

        _activeDemoItem = item;
        _demoProgress = 0;
        _demoRunning = true;
        _demoVisible = true;
        item.IsDemoActive = true;
        item.DemoProgress = 0;
        item.DemoStatusText = _localization.Format("repositoryDemoRowProgressFormat", 0);

        NotifyChanged();
        _demoTimer.Start();
    }

    public void StopDemo()
    {
        if (!_demoRunning)
            return;

        _demoTimer.Stop();
        _demoRunning = false;
        if (_activeDemoItem is not null)
            _activeDemoItem.DemoStatusText = _localization.Get("repositoryDemoStepStopped");
        NotifyChanged();
    }

    public void ShowActionNotice(string key)
    {
        _noticeTimer.Stop();
        _actionNoticeKey = key;
        NotifyChanged();
        _noticeTimer.Start();
    }

    private void ResetPreviousDemoItem()
    {
        if (_activeDemoItem is null)
            return;

        _activeDemoItem.IsDemoActive = false;
        _activeDemoItem.DemoProgress = 0;
        _activeDemoItem.DemoStatusText = string.Empty;
        _activeDemoItem = null;
    }

    private void OnDemoTick(object? sender, object args)
    {
        if (!_demoRunning || _activeDemoItem is null)
            return;

        _demoProgress = Math.Min(100, _demoProgress + 1.8);
        _activeDemoItem.DemoProgress = _demoProgress;
        if (_demoProgress < 100)
        {
            _activeDemoItem.DemoStatusText = _localization.Format("repositoryDemoRowProgressFormat", (int)_demoProgress);
            NotifyChanged();
            return;
        }

        _demoTimer.Stop();
        _demoRunning = false;
        _activeDemoItem.DemoStatusText = _localization.Get("repositoryDemoStepComplete");
        NotifyChanged();
    }

    private void OnNoticeTimeout(object? sender, object args)
    {
        _noticeTimer.Stop();
        _actionNoticeKey = null;
        NotifyChanged();
    }

    private void RefreshLocalizedStrings()
    {
        string statusUnknown = _localization.Get("repositoryStatusUnknown");
        foreach (var item in Items)
            item.StatusText = statusUnknown;

        if (_activeDemoItem is not null)
        {
            _activeDemoItem.DemoStatusText = _demoRunning
                ? _localization.Format("repositoryDemoRowProgressFormat", (int)_demoProgress)
                : _localization.Get(_demoProgress >= 100 ? "repositoryDemoStepComplete" : "repositoryDemoStepStopped");
        }
        NotifyChanged();
    }

    private string DemoStepKey() => !_demoRunning
        ? _demoProgress >= 100 ? "repositoryDemoStepComplete" : "repositoryDemoStepStopped"
        : _demoProgress < 12 ? "repositoryDemoStepPreparing"
        : _demoProgress < 64 ? "repositoryDemoStepDownloading"
        : "repositoryDemoStepInstalling";

    private void NotifyChanged()
    {
        OnAllPropertiesChanged();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _demoTimer.Stop();
        _noticeTimer.Stop();
    }
}
