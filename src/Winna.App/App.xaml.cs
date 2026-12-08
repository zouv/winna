using Microsoft.UI.Xaml;

namespace Winna.App;

public partial class App : Application
{
    private MainWindow? mainWindow;
    private SingleInstanceCoordinator? singleInstance;
    private MediaSessionService? mediaSession;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => AppLog.Error("WinUI", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                AppLog.Error("AppDomain", exception);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("Task", args.Exception);
            args.SetObserved();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var sources = Environment.GetCommandLineArgs()
            .Skip(1)
            .Where(argument => !argument.StartsWith("--", StringComparison.Ordinal))
            .ToArray();
        singleInstance = SingleInstanceCoordinator.TryAcquire();
        if (singleInstance is null)
        {
            SingleInstanceCoordinator.TrySend(sources);
            Environment.Exit(0);
            return;
        }

        mainWindow = new MainWindow(sources);
        try
        {
            mediaSession = new MediaSessionService(mainWindow.ViewModel, mainWindow.DispatcherQueue);
        }
        catch (Exception exception)
        {
            AppLog.Error("MediaSession.Create", exception);
        }

        singleInstance.Activated += remoteSources =>
        {
            mainWindow?.DispatcherQueue.TryEnqueue(async () =>
            {
                if (mainWindow is not null)
                {
                    await mainWindow.OpenExternalSourcesAsync(remoteSources);
                }
            });
        };
        mainWindow.Closed += (_, _) =>
        {
            mediaSession?.Dispose();
            mediaSession = null;
            singleInstance?.Dispose();
        };
        mainWindow.Activate();
    }
}
