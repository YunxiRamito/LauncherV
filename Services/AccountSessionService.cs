using System.Buffers.Binary;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using LauncherVI.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace LauncherVI.Services;

internal sealed class AccountSessionService : ObservableObject, IDisposable
{
    private static readonly string[] RankIds = ["owner", "admin", "moderator", "sponsor", "star-scout", "vice-city"];

    private readonly LocalizationService _localization;
    private readonly ThemeService _theme;
    private readonly NoticeService _notices;
    private readonly CancellationToken _lifetime;

    private DispatcherQueue? _dispatcher;
    private LauncherAccount? _account;
    private ImageSource? _avatar;
    private LauncherRankBadgeData[] _wornBadges = [];
    private CancellationTokenSource? _signIn;
    private Uri? _authorizationPage;
    private Uri? _openingAuthorizationPage;
    private bool _personalCenterOpening;
    private string? _statusKey;
    private bool _authorizationPageReady;

    private LauncherAccountPreferencesResponse? _preferences;
    private bool _preferencesBusy;
    private bool _preferencesLoadPending;
    private string? _preferencesStatus;
    private bool _disposed;

    public AccountSessionService(
        LocalizationService localization,
        ThemeService theme,
        NoticeService notices,
        CancellationToken lifetime)
    {
        _localization = localization;
        _theme = theme;
        _notices = notices;
        _lifetime = lifetime;
        _localization.LanguageChanged += (_, _) => RebuildBadgesAndNotify();
        _theme.ThemeChanged += (_, _) => RebuildBadgesAndNotify();
    }

    public event EventHandler? AccountChanged;
    public event EventHandler? PreferencesChanged;

    public LauncherAccount? Account => _account;
    public ImageSource? Avatar => _avatar;
    public LauncherRankBadgeData[] WornBadges => _wornBadges;
    public bool IsSignedIn => _account is not null;
    public bool IsSigningIn => _signIn is not null;
    public bool AuthorizationPageReady => _authorizationPageReady;
    public bool CanEditPreferences => LauncherAccountClient.CanEditPreferences;
    public string? StatusKey => _statusKey;
    public LauncherAccountPreferencesResponse? Preferences => _preferences;
    public bool PreferencesBusy => _preferencesBusy;
    public string? PreferencesStatus => _preferencesStatus;

    public string DisplayNickname => _account is null
        ? string.Empty
        : string.IsNullOrWhiteSpace(_account.Nickname)
            ? _localization.Get("accountNoNickname")
            : _account.Nickname;

    public string DisplayInitials => string.IsNullOrWhiteSpace(DisplayNickname)
        ? string.Empty
        : StringInfo.GetNextTextElement(DisplayNickname.Trim());

    public void AttachDispatcher(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    public async Task ToggleSignInOrOutAsync()
    {
        if (_disposed)
            return;

        if (_signIn is not null)
        {
            _signIn.Cancel();
            return;
        }

        if (_account is not null)
        {
            SignOut();
            return;
        }

        await StartSignInAsync();
    }

    public void SignOut()
    {
        if (_disposed || _account is null)
            return;

        _account = null;
        _avatar = null;
        _statusKey = null;
        _preferences = null;
        _preferencesBusy = false;
        _preferencesLoadPending = false;
        _preferencesStatus = null;
        _ = LauncherAccountClient.RevokeAsync();
        _theme.SetAccountDanmakuStyle(null);
        RebuildBadgesAndNotify();
        PreferencesChanged?.Invoke(this, EventArgs.Empty);
        _notices.Show(_localization.Get("accountSignOut"), _localization.Get("guest"));
    }

    public async Task StartSignInAsync()
    {
        if (_disposed || _signIn is not null || _account is not null)
            return;

        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(attempt.Token, timeout.Token);
        var signInToken = cancellation.Token;
        var dispatcher = _dispatcher;

        _signIn = attempt;
        _statusKey = "accountConnecting";
        _authorizationPageReady = false;
        NotifyAccountChanged();

        try
        {
            var account = await LauncherAccountClient.SignInAsync(
                _localization.Language,
                _localization.Get("accountReturn"),
                _localization.Get("accountReturnOpen"),
                signInToken,
                uri =>
                {
                    void OnReady()
                    {
                        if (_disposed || signInToken.IsCancellationRequested || !ReferenceEquals(_signIn, attempt))
                            return;
                        _authorizationPage = uri;
                        _statusKey = "accountWaiting";
                        _authorizationPageReady = true;
                        NotifyAccountChanged();
                        _ = OpenPendingAuthorizationPageAsync(uri);
                    }

                    if (dispatcher is not null)
                    {
                        if (!dispatcher.TryEnqueue(OnReady))
                            throw new InvalidOperationException("The launcher dispatcher is shutting down.");
                    }
                    else
                    {
                        OnReady();
                    }
                });

            signInToken.ThrowIfCancellationRequested();

            var avatar = await ReadAccountAvatarAsync(account.Avatar);
            signInToken.ThrowIfCancellationRequested();

            _avatar = avatar;
            _account = account;
            _statusKey = LauncherAccountClient.CanEditPreferences ? null : "accountPreferencesReadOnly";
            _theme.SetAccountDanmakuStyle(account.DanmakuStyle);
            RebuildBadgesAndNotify();

            if (!_disposed)
            {
                _notices.Show(_localization.Get("account"), $"{_localization.Get("accountNickname")}: {DisplayNickname}");
                if (LauncherAccountClient.CanEditPreferences)
                    _ = LoadPreferencesAsync();
            }
        }
        catch (LauncherAuthorizationDeniedException)
        {
            _statusKey = "accountDenied";
            if (!_disposed)
                _notices.Show(_localization.Get("account"), _localization.Get("accountDenied"));
        }
        catch (OperationCanceledException)
        {
            _ = LauncherAccountClient.RevokeAsync();
            _statusKey = timeout.IsCancellationRequested && !attempt.IsCancellationRequested ? "accountTimedOut" : null;
            if (timeout.IsCancellationRequested && !attempt.IsCancellationRequested && !_disposed)
                _notices.Show(_localization.Get("account"), _localization.Get("accountTimedOut"));
        }
        catch (Exception error) when (error is LauncherAuthorizationFailedException or LauncherAuthorizationUnavailableException
            or HttpRequestException or IOException or SocketException or JsonException or InvalidDataException
            or Win32Exception or InvalidOperationException or TimeoutException)
        {
            _statusKey = error is TimeoutException ? "accountTimedOut" : "accountUnavailable";
            if (!_disposed)
                _notices.Show(_localization.Get("account"), _localization.Get(_statusKey));
        }
        finally
        {
            _signIn = null;
            _authorizationPage = null;
            _authorizationPageReady = false;
            if (!_disposed)
                NotifyAccountChanged();
        }
    }

    public async Task OpenAuthorizationPageAsync()
    {
        if (_authorizationPage is { } uri)
            await OpenPendingAuthorizationPageAsync(uri);
    }

    private async Task OpenPendingAuthorizationPageAsync(Uri uri)
    {
        if (_disposed || _signIn is not { IsCancellationRequested: false } || ReferenceEquals(_openingAuthorizationPage, uri))
            return;

        _openingAuthorizationPage = uri;
        bool opened;
        try
        {
            opened = await LauncherAccountClient.OpenAuthorizationPageAsync(uri);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException or COMException or OperationCanceledException)
        {
            opened = false;
        }
        finally
        {
            if (ReferenceEquals(_openingAuthorizationPage, uri))
                _openingAuthorizationPage = null;
        }

        if (_disposed || !ReferenceEquals(_authorizationPage, uri) || _signIn is not { IsCancellationRequested: false })
            return;

        string status = opened ? "accountWaiting" : "accountOpenFailed";
        if (_statusKey != status)
        {
            _statusKey = status;
            NotifyAccountChanged();
        }
    }

    public async Task OpenPersonalCenterAsync()
    {
        if (_disposed || _account is not { } account || _personalCenterOpening)
            return;

        _personalCenterOpening = true;
        try
        {
            Uri uri = await LauncherAccountClient.GetPersonalCenterUriAsync(_localization.Language, _lifetime);
            if (!_disposed && _account?.Uid == account.Uid &&
                !await LauncherAccountClient.OpenAuthorizationPageAsync(uri) && !_disposed)
            {
                _notices.Show(_localization.Get("accountMenuPersonalCenter"), _localization.Get("accountOpenFailed"));
            }
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException or COMException or OperationCanceledException)
        {
            if (!_disposed)
                _notices.Show(_localization.Get("accountMenuPersonalCenter"), _localization.Get("accountOpenFailed"));
        }
        finally
        {
            _personalCenterOpening = false;
        }
    }

    public async Task LoadPreferencesAsync()
    {
        if (_disposed || _account is null || !LauncherAccountClient.CanEditPreferences || _preferencesLoadPending)
            return;

        long accountUid = _account.Uid;
        _preferencesLoadPending = true;
        _preferencesBusy = true;
        _preferencesStatus = _localization.Get("accountPreferenceLoading");
        PreferencesChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            var result = await LauncherAccountClient.GetPreferencesAsync(_lifetime);
            if (_disposed || _account?.Uid != accountUid)
                return;

            _account = _account with { RankTags = result.Preferences.RankTags ?? result.RankTags };
            _preferences = result;
            _preferencesStatus = null;
            RebuildBadgesAndNotify();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidDataException or LauncherAuthorizationUnavailableException or OperationCanceledException)
        {
            if (!_disposed)
            {
                _preferences = null;
                _preferencesStatus = _localization.Get("accountPreferenceUnavailable");
            }
        }
        finally
        {
            _preferencesLoadPending = false;
            _preferencesBusy = false;
            if (!_disposed)
                PreferencesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task SavePreferencesAsync(string color, string[]? rankTags)
    {
        if (_disposed || _account is null || _preferencesBusy)
            return;

        long accountUid = _account.Uid;
        _preferencesBusy = true;
        _preferencesStatus = _localization.Get("accountPreferenceSaving");
        PreferencesChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            var saved = await LauncherAccountClient.SavePreferencesAsync(color, rankTags, _lifetime);
            if (_disposed || _account?.Uid != accountUid)
                return;

            _account = _account with
            {
                DanmakuStyle = saved.DanmakuStyle,
                RankTags = saved.Preferences.RankTags ?? _account.RankTags
            };
            _theme.SetAccountDanmakuStyle(saved.DanmakuStyle);
            RebuildBadgesAndNotify();

            var refreshed = await LauncherAccountClient.GetPreferencesAsync(_lifetime);
            if (!_disposed && _account?.Uid == accountUid)
            {
                _preferences = refreshed;
                _preferencesStatus = _localization.Get("accountPreferenceSaved");
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidDataException or LauncherAuthorizationUnavailableException or OperationCanceledException)
        {
            if (!_disposed)
                _preferencesStatus = _localization.Get("accountPreferenceSaveFailed");
        }
        finally
        {
            _preferencesBusy = false;
            if (!_disposed)
                PreferencesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RebuildBadgesAndNotify()
    {
        string[] ranks = _account is null
            ? []
            : RankIds.Where(id => _account.RankTags.Contains(id, StringComparer.Ordinal)).ToArray();

        _wornBadges = LauncherRankBadgeData.Create(
            ranks,
            _localization.Get,
            _account?.DanmakuStyle?.Id,
            _theme.HighContrast,
            _theme.ReduceMotion);

        NotifyAccountChanged();
    }

    private void NotifyAccountChanged()
    {
        OnAllPropertiesChanged();
        AccountChanged?.Invoke(this, EventArgs.Empty);
    }

    private static async Task<ImageSource?> ReadAccountAvatarAsync(string? data)
    {
        const string prefix = "data:image/png;base64,";
        const int maxBytes = 72 * 1024;
        if (data is null || data.Length > prefix.Length + ((maxBytes + 2) / 3 * 4) ||
            !data.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        byte[] png = new byte[maxBytes];
        if (!Convert.TryFromBase64Chars(data.AsSpan(prefix.Length), png, out int count) || count < 24 ||
            BinaryPrimitives.ReadUInt64BigEndian(png) != 0x89504E470D0A1A0A ||
            !png.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)) != 128 ||
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)) != 128)
            return null;

        try
        {
            using var memory = new MemoryStream(png, 0, count, writable: false);
            using var stream = memory.AsRandomAccessStream();
            var image = new BitmapImage { DecodePixelWidth = 128 };
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception error) when (error is COMException or ArgumentException or IOException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _signIn?.Cancel();
        _ = LauncherAccountClient.RevokeAsync();
    }
}
