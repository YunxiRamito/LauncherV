using LauncherVI.Core;

namespace LauncherVI.Services;

internal sealed class ConnectionService : ObservableObject, IDisposable
{
    private LauncherConnectionSettings _settings;
    private CancellationTokenSource? _probeCancellation;
    private Task _probeTask = Task.CompletedTask;
    private bool _startupProbeStarted;
    private bool _probeFailed;
    private bool _saveFailed;
    private bool _disposed;

    public ConnectionService()
    {
        _settings = LauncherConnectionRuntime.Settings.Normalize();
    }

    public event EventHandler? ConnectionChanged;

    public LauncherConnectionSettings Settings => _settings;
    public bool IsProbing => _probeCancellation is { IsCancellationRequested: false };
    public bool ProbeFailed => _probeFailed;
    public bool SaveFailed => _saveFailed;
    public bool HasProbeResults => LauncherConnectionRuntime.HasProbeResults;
    public IReadOnlyDictionary<LauncherConnectionSource, LauncherProbeResult> ProbeResults =>
        LauncherConnectionRuntime.LastProbeResults;

    public void EnsureStartupProbe()
    {
        if (_startupProbeStarted || _disposed)
            return;
        _startupProbeStarted = true;
        StartLatencyProbe();
    }

    public bool ApplySettings(LauncherConnectionSettings candidate)
    {
        var current = LauncherConnectionRuntime.Settings;
        bool changed = candidate != current;
        bool probeTransportChanged = !HasSameProbeTransport(candidate, current);
        bool hasProbeResults = LauncherConnectionRuntime.HasProbeResults;
        var previousResults = LauncherConnectionRuntime.LastProbeResults;

        bool saved;
        if (changed)
        {
            if (probeTransportChanged)
            {
                _ = CancelPendingProbe();
                _probeFailed = false;
            }
            saved = LauncherConnectionRuntime.Apply(candidate);
            if (!probeTransportChanged && hasProbeResults)
                LauncherConnectionRuntime.PublishProbeResults(candidate, previousResults);
        }
        else
        {
            saved = LauncherConnectionFile.Save(current);
        }

        _settings = LauncherConnectionRuntime.Settings;
        _saveFailed = !saved;
        NotifyChanged();
        return saved;
    }

    public void StartLatencyProbe()
    {
        if (_disposed || _probeCancellation is not null)
            return;

        var cancellation = new CancellationTokenSource();
        var measuredSettings = _settings;
        _probeCancellation = cancellation;
        _probeFailed = false;
        NotifyChanged();
        _probeTask = RunLatencyProbeAsync(cancellation, measuredSettings);
    }

    public Task CancelPendingProbe()
    {
        if (_probeCancellation is null)
            return _probeTask;

        _probeCancellation.Cancel();
        NotifyChanged();
        return _probeTask;
    }

    private async Task RunLatencyProbeAsync(CancellationTokenSource cancellation, LauncherConnectionSettings measuredSettings)
    {
        try
        {
            var results = await LauncherConnectionRoutes.ProbeAsync(measuredSettings, cancellation.Token);
            var currentSettings = LauncherConnectionRuntime.Settings;
            if (cancellation.IsCancellationRequested || !HasSameProbeTransport(currentSettings, measuredSettings))
                return;

            LauncherConnectionRuntime.PublishProbeResults(currentSettings, results);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (!cancellation.IsCancellationRequested && HasSameProbeTransport(LauncherConnectionRuntime.Settings, measuredSettings))
                _probeFailed = true;
        }
        finally
        {
            if (ReferenceEquals(_probeCancellation, cancellation))
            {
                _probeCancellation = null;
                _probeTask = Task.CompletedTask;
            }
            cancellation.Dispose();
            if (!_disposed)
                NotifyChanged();
        }
    }

    private static bool HasSameProbeTransport(LauncherConnectionSettings left, LauncherConnectionSettings right) =>
        left.ProxyMode == right.ProxyMode &&
        left.ProxyProtocol == right.ProxyProtocol &&
        left.ProxyHost == right.ProxyHost &&
        left.ProxyPort == right.ProxyPort &&
        left.ProxyDownloads == right.ProxyDownloads;

    private void NotifyChanged()
    {
        OnAllPropertiesChanged();
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _probeCancellation?.Cancel();
    }
}
