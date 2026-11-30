using System.Diagnostics;
using System.IO;
using LauncherVI.Services;
using LauncherVI.Views;
using Microsoft.UI.Xaml;

namespace LauncherVI;

public partial class App : Application
{
    private ShellWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs args)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Ramirinko", "LauncherVI");
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, "last-crash.log"),
                $"[{DateTimeOffset.Now:O}] {args.Message}\n{args.Exception}\n");
        }
        catch
        {
            Trace.TraceError("LauncherVI unhandled exception: {0}", args.Message);
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        bool isProtocol = LauncherProtocol.TryGetActivation(args.Arguments, Environment.GetCommandLineArgs(), out var activation);
        if (isProtocol && activation == LauncherProtocolActivation.Open && LauncherProtocol.TryReturnToRunningWindow())
        {
            Exit();
            return;
        }

        AppServices.Initialize();

        var window = new ShellWindow();
        _window = window;
        string icon = Path.Combine(AppContext.BaseDirectory, "assets", "launcher-vi.ico");
        if (File.Exists(icon))
            window.AppWindow.SetIcon(icon);
        if (isProtocol)
            window.HandleProtocolActivation(activation);
        window.Activate();
    }
}
