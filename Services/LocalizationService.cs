using System.Globalization;
using LauncherVI.Core;

namespace LauncherVI.Services;

internal sealed class LocalizationService : ObservableObject
{
    private LauncherText _text;
    private string _languageOverride;

    public LocalizationService(string languageOverride)
    {
        _languageOverride = LauncherAppearanceSettings.NormalizeLanguage(languageOverride);
        _text = new LauncherText(_languageOverride, CultureInfo.CurrentUICulture);
    }

    public event EventHandler? LanguageChanged;

    public string LanguageOverride => _languageOverride;

    public string Language => _text.Language;

    public LauncherText Text => _text;

    public CultureInfo CurrentCulture => CultureInfo.GetCultureInfo(Language switch
    {
        "zh-Hant" => "zh-TW",
        "en" => "en-US",
        "ja" => "ja-JP",
        _ => "zh-CN"
    });

    public string Get(string key) => _text.Get(key);

    public string GetConnection(string key) => LauncherConnectionText.Get(Language, key);

    public string Greeting(LauncherGreeting entry) => _text.Greeting(entry);

    public string Format(string key, params object[] args) =>
        string.Format(CurrentCulture, Get(key), args);

    public void SetLanguage(string languageOverride)
    {
        string normalized = LauncherAppearanceSettings.NormalizeLanguage(languageOverride);
        if (string.Equals(_languageOverride, normalized, StringComparison.Ordinal))
            return;

        _languageOverride = normalized;
        _text = new LauncherText(_languageOverride, CultureInfo.CurrentUICulture);
        OnAllPropertiesChanged();
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }
}
