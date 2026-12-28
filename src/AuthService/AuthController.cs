using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.AuthService;

[ApiController, Route("api/auth")]
public class AuthController(AuthDb db, TokenService tokens) : ControllerBase
{
    private const string Cookie = "toir_refresh";
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("dummy");

    // Свой заголовок нельзя отправить с чужого сайта без CORS, это и есть защита cookie от CSRF
    private bool IsWeb => Request.Headers["X-Client"] == "web";

    /// <summary>Регистрация. Учётную запись активирует администратор.</summary>
    [HttpPost("register"), AllowAnonymous]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        db.Users.Add(new User
        {
            Email = input.Email.ToLowerInvariant(), FullName = input.FullName, Role = Roles.Worker,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.Password), IsActive = false
        });
        await db.SaveChangesAsync();
        return Accepted();
    }

    [HttpPost("login"), AllowAnonymous]
    public async Task<ActionResult<TokenDto>> Login(LoginInput input)
    {
        var email = input.Email.ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
        // хеш считается и для несуществующего пользователя, чтобы время ответа не выдавало email
        var ok = BCrypt.Net.BCrypt.Verify(input.Password, user?.PasswordHash ?? DummyHash);
        if (user is null || !ok) throw new RuleException("Неверный email или пароль", 401);
        if (!user.IsActive) throw new RuleException("Учётная запись не активирована администратором", 403);
        return await IssueAsync(user);
    }

    [HttpPost("refresh"), AllowAnonymous]
    public async Task<ActionResult<TokenDto>> Refresh(RefreshInput input)
    {
        var user = await tokens.UseRefreshAsync(input.RefreshToken ?? (IsWeb ? Request.Cookies[Cookie] : null));
        return user is null ? throw new RuleException("Сессия истекла, войдите заново", 401) : await IssueAsync(user);
    }

    [HttpPost("logout"), AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshInput input)
    {
        await tokens.UseRefreshAsync(input.RefreshToken ?? (IsWeb ? Request.Cookies[Cookie] : null));
        if (IsWeb) Response.Cookies.Delete(Cookie, CookieOptions());
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me() =>
        await db.Users.FindAsync(User.Id()) is { } u ? u.ToDto() : NotFound();

    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordInput input)
    {
        var user = await db.Users.SingleAsync(u => u.Id == User.Id());
        if (!BCrypt.Net.BCrypt.Verify(input.OldPassword, user.PasswordHash)) throw new RuleException("Старый пароль неверен", 400);
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.NewPassword);
        await db.SaveChangesAsync();
        await tokens.RevokeAllAsync(user.Id);
        return NoContent();
    }

    private async Task<TokenDto> IssueAsync(User user)
    {
        var refresh = await tokens.CreateRefreshAsync(user.Id);
        if (IsWeb)
        {
            var options = CookieOptions();
            options.MaxAge = TokenService.RefreshLifetime;
            Response.Cookies.Append(Cookie, refresh, options);
        }
        return new TokenDto(tokens.CreateAccess(user), IsWeb ? null : refresh, user.ToDto());
    }

    private CookieOptions CookieOptions() => new()
    {
        HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, Path = "/api/auth"
    };
}
