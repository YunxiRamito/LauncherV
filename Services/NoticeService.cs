using Windows.UI;

namespace LauncherVI.Services;

internal sealed class NoticeService : IDisposable
{
    private readonly LauncherInfoWindowClient _client = new();
    private readonly ThemeService _theme;

    public NoticeService(ThemeService theme)
    {
        _theme = theme;
    }

    public void Show(string title, string detail)
    {
        var settings = _theme.Settings;
        Color accent = _theme.Palette.AccentStrong;
        string accentHex = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        _client.Show(title, detail, settings.Theme.ToString(), settings.Material.ToString(),
            settings.WindowStyle.ToString(), accentHex);
    }

    public void Dispose() => _client.Dispose();
}
