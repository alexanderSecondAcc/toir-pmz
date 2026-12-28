using System.Security.Cryptography;
using Toir.Client;
using Toir.Contracts;
using Toir.Mobile.Pages;

namespace Toir.Mobile;

public class App : Application
{
    private const string ServerKey = "server", CacheKeyName = "cache_key";

    public static ApiClient Api { get; } = new();
    public static SyncService Sync { get; private set; } = null!;

    public static string Server
    {
        // 10.0.2.2 в эмуляторе указывает на компьютер разработчика
        get => Preferences.Get(ServerKey, "http://10.0.2.2:3000");
        set { Preferences.Set(ServerKey, value); Api.BaseUrl = value; }
    }

    protected override Window CreateWindow(IActivationState? state)
    {
        var window = new Window(new ContentPage { Content = new ActivityIndicator { IsRunning = true } });
        _ = StartAsync(window);
        return window;
    }

    private static async Task StartAsync(Window window)
    {
        Api.BaseUrl = Server;
        Sync = new SyncService(Api, new LocalStore(Path.Combine(FileSystem.AppDataDirectory, "cache"), await CacheKeyAsync()));
        var saved = Sync.TryRestoreSession();
        window.Page = new NavigationPage(new LoginPage(saved));

        // связь появилась: отправляем черновики
        Connectivity.ConnectivityChanged += async (_, e) => { if (e.NetworkAccess == NetworkAccess.Internet) await Sync.FlushAsync(); };
        _ = Api.ListenAsync(e => { if (e.Type != ToirEvent.DataChanged) Device.Notify(e.Title, e.Text); }, CancellationToken.None);
    }

    /// <summary>Ключ кэша лежит в SecureStorage, то есть под защитой Android Keystore.</summary>
    private static async Task<byte[]> CacheKeyAsync()
    {
        if (await SecureStorage.GetAsync(CacheKeyName) is { } saved) return Convert.FromBase64String(saved);
        var key = RandomNumberGenerator.GetBytes(32);
        await SecureStorage.SetAsync(CacheKeyName, Convert.ToBase64String(key));
        return key;
    }
}

/// <summary>Возможности платформы, реализация в Platforms/Android.</summary>
public static partial class Device
{
    public static partial Task<bool> CheckBiometricAsync();
    public static partial void Notify(string title, string text);
    public static partial Task RequestNotificationsAsync();
}

#if !ANDROID
public static partial class Device
{
    public static partial Task<bool> CheckBiometricAsync() => Task.FromResult(false);
    public static partial void Notify(string title, string text) { }
    public static partial Task RequestNotificationsAsync() => Task.CompletedTask;
}
#endif
