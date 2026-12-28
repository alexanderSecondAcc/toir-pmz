using System.Security.Cryptography;
using System.Text;

namespace Toir.Contracts;

/// <summary>AES-256-GCM. Формат: nonce (12) | tag (16) | шифротекст.</summary>
public static class AesCrypto
{
    public static byte[] KeyFrom(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    public static byte[] Encrypt(byte[] data, byte[] key)
    {
        var result = new byte[28 + data.Length];
        var span = result.AsSpan();
        RandomNumberGenerator.Fill(span[..12]);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(span[..12], data, span[28..], span[12..28]);
        return result;
    }

    public static byte[] Decrypt(byte[] data, byte[] key)
    {
        var span = data.AsSpan();
        var result = new byte[data.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(span[..12], span[28..], span[12..28], result);
        return result;
    }
}
