using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using LauncherVI.Core;
using LauncherVI.Updates;

namespace LauncherVI.Services;

internal sealed class UpdateCoordinator : ObservableObject, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly NoticeService _notices;
    private readonly CancellationToken _lifetime;

    private UpdateFeedClient? _feed;
    private UpdateRelease? _availableUpdate;
    private string? _verifiedPackage;
    private CancellationTokenSource? _activeAction;

    private string _statusKey = "updateSourceNotConfigured";
    private bool _isConfigured;
    private bool _isWorking;
    private double? _progress;
    private bool _disposed;

    public UpdateCoordinator(LocalizationService localization, NoticeService notices, CancellationToken lifetime)
    {
        _localization = localization;
        _notices = notices;
        _lifetime = lifetime;
        Initialize();
        _localization.LanguageChanged += (_, _) => NotifyChanged();
    }

    public event EventHandler? StateChanged;

    public bool IsConfigured => _isConfigured;
    public bool IsWorking => _isWorking;
    public bool CanInstall => _availableUpdate is not null && !_isWorking;
    public string? AvailableVersion => _availableUpdate?.Version;
    public double? Progress => _progress;
    public string StatusText => _localization.Get(_statusKey);

    private void Initialize()
    {
        try
        {
            if (!UpdateTrustConfiguration.Compiled.IsConfigured)
            {
                _isConfigured = false;
                _statusKey = "updateSourceNotConfigured";
                return;
            }

            _feed = new UpdateFeedClient();
            _isConfigured = true;
            _statusKey = "updateLatest";
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or CryptographicException)
        {
            _isConfigured = false;
            _statusKey = "updateFailed";
        }
    }

    public async Task CheckForUpdatesAsync()
    {
        if (_disposed || _activeAction is not null)
            return;

        if (_feed is null || !UpdateTrustConfiguration.Compiled.IsConfigured)
        {
            _statusKey = "updateSourceNotConfigured";
            NotifyChanged();
            return;
        }

        using var action = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _activeAction = action;
        _isWorking = true;
        _progress = null;
        _statusKey = "updateChecking";
        NotifyChanged();

        string resultKey = "updateLatest";
        try
        {
            using var client = CreateOperationClient();
            UpdateRelease? release = await client.CheckAsync(LauncherBuildInfo.Version, action.Token);
            if (_disposed || action.IsCancellationRequested)
                return;

            _availableUpdate = release;
            _verifiedPackage = null;
            if (release is null)
            {
                resultKey = "updateLatest";
                return;
            }

            resultKey = "updateAvailable";
            _notices.Show(_localization.Get("updateAvailable"), _localization.Format("updateAvailableFormat", release.Version));
        }
        catch (OperationCanceledException) when (action.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException
            or InvalidDataException or CryptographicException or JsonException or ArgumentException)
        {
            if (!_disposed)
            {
                resultKey = "updateFailed";
                _notices.Show(_localization.Get("updates"), _localization.Get("updateFailed"));
            }
        }
        finally
        {
            if (ReferenceEquals(_activeAction, action))
            {
                _activeAction = null;
                _isWorking = false;
                _statusKey = resultKey;
                if (!_disposed)
                    NotifyChanged();
            }
        }
    }

    public async Task DownloadAndInstallAsync(Action closeWindow)
    {
        if (_disposed || _activeAction is not null || _feed is null || _availableUpdate is null)
            return;

        using var action = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _activeAction = action;
        UpdateRelease release = _availableUpdate;
        bool installFailed = false;
        _isWorking = true;
        _statusKey = "updateDownloading";
        NotifyChanged();

        try
        {
            using var client = CreateOperationClient();
            _verifiedPackage = await client.DownloadVerifiedAsync(release, UpdateStagingDirectory(), action.Token);
            if (_disposed || action.IsCancellationRequested)
                return;

            _statusKey = "updateStartingHelper";
            NotifyChanged();

            await UpdateHelperLauncher.LaunchAsync(release, _verifiedPackage, LauncherBuildInfo.Version, action.Token);
            _activeAction = null;
            _isWorking = false;
            closeWindow();
        }
        catch (OperationCanceledException) when (action.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException
            or InvalidDataException or CryptographicException or JsonException or ArgumentException
            or UnauthorizedAccessException or SecurityException or Win32Exception)
        {
            if (!_disposed)
            {
                installFailed = true;
                _statusKey = "updateFailed";
                _notices.Show(_localization.Get("updates"), _localization.Get("updateFailed"));
            }
        }
        finally
        {
            if (ReferenceEquals(_activeAction, action))
            {
                _activeAction = null;
                _isWorking = false;
            }
            if (!_disposed && _activeAction is null && _availableUpdate is not null)
            {
                _statusKey = installFailed ? "updateFailed" : "updateAvailable";
                NotifyChanged();
            }
        }
    }

    public async Task ReportHealthIfRequestedAsync()
    {
        try
        {
            string[] arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
            await UpdateHealthReporter.ReportIfRequestedAsync(arguments, _lifetime);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or TimeoutException or ArgumentException)
        {
            Trace.TraceError("Update health handshake failed: {0}", error.GetType().Name);
        }
    }

    private static UpdateFeedClient CreateOperationClient() =>
        new(LauncherConnectionHttp.CreateHandler(LauncherConnectionRuntime.Settings, LauncherNetworkScope.Download));

    private static string UpdateStagingDirectory()
    {
        string? configured = Environment.GetEnvironmentVariable("LAUNCHER_UPDATE_DATA_DIR");
        string root = configured is not null && Path.IsPathFullyQualified(configured)
            ? Path.GetFullPath(configured)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ramirinko", "LauncherVI", "Updates");
        string staging = Path.Combine(root, "staging");
        EnsureUpdatePath(staging);
        Directory.CreateDirectory(staging);
        EnsureUpdatePath(staging);
        return staging;
    }

    private static void EnsureUpdatePath(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if (!Directory.Exists(current) && !File.Exists(current))
                continue;
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Update staging cannot use a reparse point.");
        }
    }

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
        _activeAction?.Cancel();
        _activeAction?.Dispose();
        _activeAction = null;
        _feed?.Dispose();
        _feed = null;
    }
}
