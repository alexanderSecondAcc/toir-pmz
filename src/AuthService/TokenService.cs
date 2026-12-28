using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Toir.Shared;

namespace Toir.AuthService;

/// <summary>JWT на 1 час и одноразовый refresh-токен на 7 дней.</summary>
public class TokenService(IConfiguration config, AuthDb db)
{
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(7);

    public string CreateAccess(User u)
    {
        var claims = new List<Claim> { new("sub", u.Id.ToString()), new("name", u.FullName), new("role", u.Role) };
        if (u.WorkshopId is { } w) claims.Add(new Claim("workshop", w.ToString()));
        if (u.BrigadeId is { } b) claims.Add(new Claim("brigade", b.ToString()));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ServiceDefaults.JwtIssuer,
            Audience = ServiceDefaults.JwtIssuer,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(ServiceDefaults.JwtKey(config), SecurityAlgorithms.HmacSha256)
        });
    }

    public async Task<string> CreateRefreshAsync(int userId)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = Hash(token), ExpiresAt = DateTime.UtcNow + RefreshLifetime });
        await db.SaveChangesAsync();
        return token;
    }

    /// <summary>Гасит токен и возвращает его владельца. null: токен неизвестен, истёк или уже использован.</summary>
    public async Task<User?> UseRefreshAsync(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var hash = Hash(token);
        var now = DateTime.UtcNow;
        // атомарно, чтобы один токен нельзя было обменять дважды
        var used = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null && t.ExpiresAt > now && t.User.IsActive)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
        return used == 0 ? null : await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => t.User).SingleAsync();
    }

    public Task RevokeAllAsync(int userId) => db.RefreshTokens
        .Where(t => t.UserId == userId && t.RevokedAt == null)
        .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
