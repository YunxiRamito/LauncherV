using LauncherVI.Core;

namespace LauncherVI.Services;

internal enum AppRoute
{
    Home,
    Repositories,
    SavesAndPaths
}

internal enum SettingsSection
{
    General,
    Account,
    Connection,
    Appearance,
    Updates,
    About
}

internal sealed class NavigationService : ObservableObject
{
    private AppRoute _currentRoute = AppRoute.Home;
    private bool _isSettingsOpen;
    private SettingsSection? _activeSettingsSection;

    public event EventHandler? NavigationChanged;

    public AppRoute CurrentRoute => _currentRoute;
    public bool IsSettingsOpen => _isSettingsOpen;
    public SettingsSection? ActiveSettingsSection => _activeSettingsSection;

    public void Navigate(AppRoute route)
    {
        bool changed = _currentRoute != route || _isSettingsOpen || _activeSettingsSection is not null;
        _currentRoute = route;
        _isSettingsOpen = false;
        _activeSettingsSection = null;
        if (!changed)
            return;

        Notify();
    }

    public void OpenSettings(SettingsSection? initialSection = null)
    {
        bool changed = !_isSettingsOpen || _activeSettingsSection != initialSection;
        _isSettingsOpen = true;
        _activeSettingsSection = initialSection;
        if (!changed)
            return;

        Notify();
    }

    public void ToggleSettings()
    {
        if (_isSettingsOpen)
            CloseSettings();
        else
            OpenSettings(null);
    }

    public void NavigateToSettings(SettingsSection section) => OpenSettings(section);

    public void SelectSettingsSection(SettingsSection section)
    {
        bool changed = !_isSettingsOpen || _activeSettingsSection != section;
        _isSettingsOpen = true;
        _activeSettingsSection = section;
        if (!changed)
            return;

        Notify();
    }

    public void CollapseSettingsSection()
    {
        if (!_isSettingsOpen || _activeSettingsSection is null)
            return;

        _activeSettingsSection = null;
        Notify();
    }

    public void CloseSettings()
    {
        if (!_isSettingsOpen && _activeSettingsSection is null)
            return;

        _isSettingsOpen = false;
        _activeSettingsSection = null;
        Notify();
    }

    private void Notify()
    {
        OnAllPropertiesChanged();
        NavigationChanged?.Invoke(this, EventArgs.Empty);
    }
}
