using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Toir.Client;
using Toir.Desktop.Services;
using Toir.Desktop.ViewModels;
using Toir.Desktop.Views;

namespace Toir.Desktop;

public class App : Application
{
    private MainWindow? _window;

    public static bool Exiting { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var settings = AppSettings.Load();
            var api = new ApiClient { BaseUrl = settings.ServerUrl };
            var sync = new SyncService(api, new LocalStore(AppSettings.DataDirectory, AppSettings.CacheKey()));
            _window = new MainWindow { DataContext = new MainViewModel(api, sync, settings) };
            // при автозапуске вместе с Windows сразу сворачиваемся в трей
            if (desktop.Args?.Contains("--tray") != true) _window.Show();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void OnOpen(object? sender, EventArgs e)
    {
        _window!.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void OnSync(object? sender, EventArgs e) => _ = ((MainViewModel)_window!.DataContext!).SyncAsync();

    private void OnExit(object? sender, EventArgs e)
    {
        Exiting = true;
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).Shutdown();
    }
}
