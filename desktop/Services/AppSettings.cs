using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace Toir.Desktop.Services;

public class AppSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "ToirDesktop";

    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ToirPmz");

    private static string FilePath => Path.Combine(DataDirectory, "settings.json");

    public string ServerUrl { get; set; } = "http://localhost:3000";
    public int SyncMinutes { get; set; } = 5;

    public static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings(); }
        catch (Exception e) when (e is IOException or JsonException) { return new AppSettings(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDirectory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }

    /// <summary>Автозапуск через реестр текущего пользователя, права администратора не нужны.</summary>
    public static bool AutoStart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue(RunName, false);
        }
    }

    /// <summary>Случайный ключ кэша, защищённый DPAPI: прочитать может только этот пользователь Windows.</summary>
    public static byte[] CacheKey()
    {
        var file = Path.Combine(DataDirectory, "key.bin");
        try { return ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser); }
        catch (Exception e) when (e is IOException or CryptographicException)
        {
            var key = RandomNumberGenerator.GetBytes(32);
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllBytes(file, ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser));
            return key;
        }
    }
}
