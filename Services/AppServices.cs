using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace LauncherVI.Services;

internal sealed class AppServices : IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private DispatcherQueueTimer? _periodicTimer;
    private bool _disposed;

    public static AppServices Current { get; private set; } = null!;

    public LocalizationService Localization { get; }
    public ThemeService Theme { get; }
    public NavigationService Navigation { get; }
    public ThemePackService ThemePacks { get; }
    public NoticeService Notices { get; }
    public AccountSessionService Account { get; }
    public LauncherConfigService Config { get; }
    public PresenceService Presence { get; }
    public DashboardService Dashboard { get; }
    public ConnectionService Connection { get; }
    public UpdateCoordinator Updates { get; }
    public RepositoryPreviewService Repositories { get; }
    public GameLocationsPreviewService Locations { get; }

    public Action? RequestCloseWindow { get; set; }

    private AppServices()
    {
        var appearance = LauncherAppearanceFile.Load();
        Localization = new LocalizationService(appearance.Language);
        Theme = new ThemeService(appearance, Localization);
        Navigation = new NavigationService();
        ThemePacks = new ThemePackService(Localization, Theme, Navigation, _lifetime.Token);
        Notices = new NoticeService(Theme);
        Account = new AccountSessionService(Localization, Theme, Notices, _lifetime.Token);
        Config = new LauncherConfigService(Localization, _lifetime.Token);
        Presence = new PresenceService(_lifetime.Token);
        Dashboard = new DashboardService(Localization, _lifetime.Token);
        Connection = new ConnectionService();
        Updates = new UpdateCoordinator(Localization, Notices, _lifetime.Token);
        Repositories = new RepositoryPreviewService(Localization);
        Locations = new GameLocationsPreviewService(Localization);
    }

    public static AppServices Initialize()
    {
        Current = new AppServices();
        return Current;
    }

    public void AttachWindow(Window window, FrameworkElement root)
    {
        Account.AttachDispatcher(window.DispatcherQueue);
        Theme.AttachWindow(window, root);

        _periodicTimer = window.DispatcherQueue.CreateTimer();
        _periodicTimer.Interval = TimeSpan.FromSeconds(30);
        _periodicTimer.Tick += (_, _) =>
        {
            Config.UpdateGreeting();
            _ = Presence.RefreshAsync();
        };
        _periodicTimer.Start();

        _ = Presence.RefreshAsync();
        _ = Config.RefreshAsync();
        _ = Updates.ReportHealthIfRequestedAsync();
        if (Dashboard.Options.AnyEnabled)
            _ = Dashboard.RefreshAsync();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _periodicTimer?.Stop();
        _ = Connection.CancelPendingProbe();
        Connection.Dispose();
        Account.Dispose();
        Dashboard.Dispose();
        Updates.Dispose();
        Repositories.Dispose();
        ThemePacks.Dispose();
        Theme.Dispose();
        Notices.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
