using System.Security.Cryptography;
using System.Text.Json;
using Toir.Contracts;

namespace Toir.Client;

/// <summary>Локальные данные в файлах, зашифрованных AES-GCM. Ключ даёт платформа (DPAPI, Android Keystore).</summary>
public class LocalStore(string directory, byte[] key)
{
    private readonly Lock _lock = new();

    public void Save<T>(string name, T value)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(directory);
            // запись через временный файл: обрыв питания не испортит данные
            var temp = FileOf(name) + ".tmp";
            File.WriteAllBytes(temp, AesCrypto.Encrypt(JsonSerializer.SerializeToUtf8Bytes(value), key));
            File.Move(temp, FileOf(name), true);
        }
    }

    public T? Load<T>(string name)
    {
        lock (_lock)
        {
            if (!File.Exists(FileOf(name))) return default;
            try { return JsonSerializer.Deserialize<T>(AesCrypto.Decrypt(File.ReadAllBytes(FileOf(name)), key)); }
            catch (Exception e) when (e is CryptographicException or JsonException or ArgumentException) { return default; }
        }
    }

    public void Delete(string name)
    {
        lock (_lock) File.Delete(FileOf(name));
    }

    private string FileOf(string name) => Path.Combine(directory, name + ".bin");
}
