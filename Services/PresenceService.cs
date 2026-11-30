using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using LauncherVI.Core;

namespace LauncherVI.Services;

internal sealed class PresenceService : ObservableObject
{
    private readonly Guid _pageId = Guid.NewGuid();
    private readonly CancellationToken _lifetime;
    private bool _inFlight;
    private bool _isLoading = true;
    private int? _onlineCount;

    public PresenceService(CancellationToken lifetime)
    {
        _lifetime = lifetime;
    }

    public int? OnlineCount => _onlineCount;
    public bool IsLoading => _isLoading;

    public async Task RefreshAsync()
    {
        if (_lifetime.IsCancellationRequested || _inFlight)
            return;

        _inFlight = true;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            var origin = LauncherData.ServiceOrigin("LAUNCHER_TRAFFIC_ORIGIN", "https://vi.ramirinko.top");
            using var heartbeat = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "/api/traffic"))
            {
                Content = JsonContent.Create(new { pageId = _pageId, visit = false }, options: LauncherData.Json),
            };
            heartbeat.Headers.Add("Origin", origin.GetLeftPart(UriPartial.Authority));

            byte[] payload;
            try
            {
                // The public proxy allowlist rejects all request bodies. Keep this anonymous
                // heartbeat on the existing direct, cookie-free client instead.
                payload = await LauncherData.RequestAsync(heartbeat, 2048, timeout.Token);
            }
            catch (HttpRequestException error) when (error.StatusCode is not null && !timeout.IsCancellationRequested)
            {
                payload = await LauncherData.GetPublicAsync(new Uri(origin, "/api/traffic?scope=combined"), 2048, timeout.Token);
            }

            var sample = JsonSerializer.Deserialize<LauncherTraffic>(payload, LauncherData.Json);
            if (!_lifetime.IsCancellationRequested)
            {
                _isLoading = false;
                _onlineCount = sample?.Online is >= 0 ? sample.Online : null;
                OnAllPropertiesChanged();
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException)
        {
            if (!_lifetime.IsCancellationRequested)
            {
                _isLoading = false;
                _onlineCount = null;
                OnAllPropertiesChanged();
            }
        }
        finally
        {
            _inFlight = false;
        }
    }

    private sealed record LauncherTraffic(int? Online);
}
