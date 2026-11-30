using LauncherVI.Core;

namespace LauncherVI.Services;

internal sealed class GameLocationsPreviewService : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _demoGameSelected;
    private bool _demoRepositorySelected;
    private bool _demoShaderCustom;
    private int _demoCacheSizeMb;
    private string? _statusKey;
    private bool _savesNoticeVisible;

    public GameLocationsPreviewService(LocalizationService localization)
    {
        _localization = localization;
        _localization.LanguageChanged += (_, _) => NotifyChanged();
    }

    public event EventHandler? StateChanged;

    public bool DemoGameSelected => _demoGameSelected;
    public bool DemoRepositorySelected => _demoRepositorySelected;
    public bool DemoShaderCustom => _demoShaderCustom;
    public int DemoCacheSizeMb => _demoCacheSizeMb;
    public bool SavesNoticeVisible => _savesNoticeVisible;
    public string? StatusText => _statusKey is null ? null : _localization.Get(_statusKey);
    public bool HasStatus => _statusKey is not null;

    public string GamePathDisplay => _demoGameSelected
        ? _localization.Format("gameLocationsExampleValueFormat", "PreviewGame.exe")
        : _localization.Get("gameExecutableUnset");

    public string GameActionLabel => _localization.Get(_demoGameSelected ? "gameLocationsResetExample" : "gameLocationsChooseExample");

    public string RepositoryPathDisplay => _demoRepositorySelected
        ? _localization.Format("gameLocationsExampleValueFormat", "Repositories")
        : _localization.Get("repositoryDirectoryUnset");

    public string RepositoryActionLabel => _localization.Get(_demoRepositorySelected ? "gameLocationsResetExample" : "gameLocationsChooseExample");

    public string ShaderPathDisplay => !_demoGameSelected
        ? _localization.Get("shaderCacheDefaultPath")
        : _demoShaderCustom
            ? _localization.Format("gameLocationsExampleValueFormat", "ShaderCache")
            : _localization.Format("shaderCacheAutomaticFormat", ".shadercache");

    public string ShaderActionLabel => _localization.Get(_demoShaderCustom ? "gameLocationsResetExample" : "gameLocationsChooseExample");

    public string ShaderSizeDisplay => _demoGameSelected
        ? $"{_demoCacheSizeMb} MB"
        : _localization.Get("shaderCacheSizeUnknown");

    public void ToggleGamePath()
    {
        _demoGameSelected = !_demoGameSelected;
        _demoShaderCustom = false;
        _demoCacheSizeMb = _demoGameSelected ? 64 : 0;
        _statusKey = null;
        NotifyChanged();
    }

    public void ToggleRepositoryPath()
    {
        _demoRepositorySelected = !_demoRepositorySelected;
        _statusKey = null;
        NotifyChanged();
    }

    public void ToggleShaderPath()
    {
        if (!_demoGameSelected)
            return;
        _demoShaderCustom = !_demoShaderCustom;
        _statusKey = null;
        NotifyChanged();
    }

    public void ClearShaderCache()
    {
        if (!_demoGameSelected)
            return;
        _demoCacheSizeMb = 0;
        _statusKey = "shaderPreviewCleared";
        NotifyChanged();
    }

    public void TriggerSavesBrowsePreview()
    {
        _savesNoticeVisible = true;
        NotifyChanged();
    }

    private void NotifyChanged()
    {
        OnAllPropertiesChanged();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
