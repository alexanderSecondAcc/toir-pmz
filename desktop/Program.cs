using Avalonia;

namespace Toir.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // второй экземпляр не нужен: приложение и так живёт в трее
        using var mutex = new Mutex(true, "ToirDesktop", out var first);
        if (first) BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
