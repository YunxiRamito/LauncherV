using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using LauncherVI.Core;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace LauncherVI.Services;

internal sealed class LauncherConfigService : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly CancellationToken _lifetime;

    private LauncherConfiguration _configuration = LauncherConfiguration.BuiltIn();
    private LauncherRepository[] _enabledRepositories = [];
    private string? _selectedRepositoryId;
    private string _greetingText = string.Empty;
    private ImageSource? _backdropImage;

    public LauncherConfigService(LocalizationService localization, CancellationToken lifetime)
    {
        _localization = localization;
        _lifetime = lifetime;
        ApplyConfiguration(_configuration);
        _localization.LanguageChanged += (_, _) => UpdateGreeting();
    }

    public event EventHandler? ConfigChanged;
    public event EventHandler? BackdropChanged;

    public LauncherConfiguration Configuration => _configuration;
    public LauncherRepository[] EnabledRepositories => _enabledRepositories;
    public string? SelectedRepositoryId => _selectedRepositoryId;
    public LauncherRepository? SelectedRepository =>
        _enabledRepositories.FirstOrDefault(r => string.Equals(r.Id, _selectedRepositoryId, StringComparison.Ordinal));
    public string GreetingText => _greetingText;
    public ImageSource? BackdropImage => _backdropImage;

    public void SelectRepository(string? repositoryId)
    {
        if (string.Equals(_selectedRepositoryId, repositoryId, StringComparison.Ordinal))
            return;

        _selectedRepositoryId = repositoryId;
        OnPropertyChanged(nameof(SelectedRepositoryId));
        OnPropertyChanged(nameof(SelectedRepository));
        ConfigChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshAsync()
    {
        try
        {
            var config = await LauncherConfiguration.FetchAsync(_lifetime);
            if (config is null || _lifetime.IsCancellationRequested)
                return;

            ApplyConfiguration(config);

            if (Uri.TryCreate(config.Background.ImageUrl, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo))
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
                attempt.CancelAfter(TimeSpan.FromSeconds(8));
                var data = await LauncherData.GetAsync(uri, 8 * 1024 * 1024, attempt.Token);
                if (_lifetime.IsCancellationRequested)
                    return;

                var image = await DecodeImageAsync(data, 1600);
                if (!_lifetime.IsCancellationRequested && image is not null)
                {
                    _backdropImage = image;
                    OnPropertyChanged(nameof(BackdropImage));
                    BackdropChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            // Keep built-in defaults gracefully when offline.
        }
    }

    public void UpdateGreeting()
    {
        var now = DateTime.Now;
        var entry = _configuration.Greetings.FirstOrDefault(item => item is not null && item.Matches(now));
        var greeting = NormalizeGreeting(entry is null ? _localization.Get("unknownGreeting") : _localization.Greeting(entry));
        if (_greetingText != greeting)
        {
            _greetingText = greeting;
            OnPropertyChanged(nameof(GreetingText));
            ConfigChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyConfiguration(LauncherConfiguration config)
    {
        _configuration = config;
        _enabledRepositories = config.Repositories
            .Where(r => r is { Enabled: true, Name.Length: > 0 and <= 80, Id.Length: > 0 and <= 64 })
            .ToArray();

        if (_selectedRepositoryId is not null &&
            !_enabledRepositories.Any(r => string.Equals(r.Id, _selectedRepositoryId, StringComparison.Ordinal)))
        {
            _selectedRepositoryId = null;
        }

        UpdateGreeting();
        OnAllPropertiesChanged();
        ConfigChanged?.Invoke(this, EventArgs.Empty);
        BackdropChanged?.Invoke(this, EventArgs.Empty);
    }

    private string NormalizeGreeting(string value)
    {
        const int compactLimit = 8;
        var words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return _localization.Get("unknownGreeting");

        var line = new StringInfo(string.Join(' ', words));
        if (_localization.Language == "en")
            return words.Length <= compactLimit && line.LengthInTextElements <= 36
                ? line.String
                : _localization.Get("unknownGreeting");

        return line.LengthInTextElements <= compactLimit
            ? line.String
            : line.SubstringByTextElements(0, compactLimit).TrimEnd();
    }

    private static async Task<ImageSource?> DecodeImageAsync(byte[] data, int width)
    {
        try
        {
            using var memory = new MemoryStream(data, writable: false);
            using var stream = memory.AsRandomAccessStream();
            var image = new BitmapImage { DecodePixelWidth = width };
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception error) when (error is COMException or ArgumentException or IOException)
        {
            return null;
        }
    }
}
