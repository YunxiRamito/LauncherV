using System.IO;
using System.Net.Http;
using System.Text.Json;
using LauncherVI.Core;

namespace LauncherVI.Services;

internal sealed class DashboardService : ObservableObject, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly CancellationToken _lifetime;

    private LauncherDashboardCardOptions _options;
    private LauncherDashboardCardsSnapshot? _snapshot;
    private CancellationTokenSource? _request;
    private long _generation;
    private bool _isLoading;
    private bool _saveFailed;
    private bool _disposed;

    public DashboardService(LocalizationService localization, CancellationToken lifetime)
    {
        _localization = localization;
        _lifetime = lifetime;
        _options = LauncherDashboardCardsPreferences.Load();
        _localization.LanguageChanged += (_, _) =>
        {
            if (_options.AnyEnabled)
                _ = RefreshAsync();
        };
    }

    public event EventHandler? DashboardChanged;

    public LauncherDashboardCardOptions Options => _options;
    public LauncherDashboardCardsSnapshot? Snapshot => _snapshot;
    public bool IsLoading => _isLoading;
    public bool SaveFailed => _saveFailed;

    public bool UpdateOptions(LauncherDashboardCardOptions options)
    {
        _options = options;
        bool saved = LauncherDashboardCardsPreferences.Save(options);
        _saveFailed = !saved;
        OnPropertyChanged(nameof(Options));
        OnPropertyChanged(nameof(SaveFailed));
        DashboardChanged?.Invoke(this, EventArgs.Empty);

        if (options.AnyEnabled)
            _ = RefreshAsync();
        else
            CancelPending();

        return saved;
    }

    public async Task RefreshAsync()
    {
        if (_disposed || !_options.AnyEnabled)
            return;

        long generation = CancelPending();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _request = request;
        _isLoading = true;
        OnPropertyChanged(nameof(IsLoading));
        DashboardChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            var snapshot = await LauncherDashboardCardsClient.FetchAsync(_localization.Language, request.Token);
            if (!_disposed && generation == _generation && ReferenceEquals(_request, request))
                _snapshot = snapshot;
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException
            or JsonException or InvalidOperationException or NotSupportedException or UriFormatException or OperationCanceledException)
        {
            if (!_disposed && generation == _generation && ReferenceEquals(_request, request))
                _snapshot = null;
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                request.Dispose();
                _isLoading = false;
                if (!_disposed)
                {
                    OnAllPropertiesChanged();
                    DashboardChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    public async Task OpenWebsiteAsync()
    {
        var origin = LauncherData.ServiceOrigin("LAUNCHER_SITE_ORIGIN", "https://vi.ramirinko.top");
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(origin);
        }
        catch
        {
            // Ignore shell launch errors.
        }
    }

    private long CancelPending()
    {
        long generation = ++_generation;
        var current = _request;
        _request = null;
        if (current is not null)
        {
            current.Cancel();
            current.Dispose();
        }
        return generation;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CancelPending();
    }
}
