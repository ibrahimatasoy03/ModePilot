using System.Windows;
using MonitorAutoChanger.App.Services;
using MonitorAutoChanger.App.ViewModels;

namespace MonitorAutoChanger.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private TrayIconService? _trayService;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private bool _isExplicitExit;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var loc = new LocalizationService();

        _singleInstanceMutex = new Mutex(true, @"Local\ModePilot_SingleInstance_Mutex", out bool isNew);
        _ownsMutex = isNew;
        if (!isNew)
        {
            System.Windows.MessageBox.Show(
                loc["AlreadyRunningMsg"],
                "ModePilot",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _singleInstanceMutex.Dispose();
            Shutdown();
            return;
        }

        _trayService = new TrayIconService(loc);
        _viewModel = new MainViewModel(_trayService, loc);
        _mainWindow = new MainWindow(_viewModel);

        _mainWindow.Closing += (_, args) =>
        {
            if (!_isExplicitExit)
            {
                args.Cancel = true;
                _mainWindow.Hide();
            }
        };

        _trayService.OpenRequested += ShowMainWindow;
        _trayService.ExitRequested += ExitApplication;

        _viewModel.StartTracking();

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase))
                              || _viewModel.ShouldStartMinimized;

        if (!startMinimized)
        {
            _mainWindow.Show();
        }
        else
        {
            _trayService.ShowBalloon("ModePilot", loc["TrayBalloonRunning"]);
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        _viewModel?.Dispose();
        _trayService?.Dispose();
        _mainWindow?.Close();
        if (_ownsMutex && _singleInstanceMutex is not null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _ownsMutex = false;
        }
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
