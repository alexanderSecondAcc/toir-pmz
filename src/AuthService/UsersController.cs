using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.AuthService;

public static class UserMapping
{
    public static UserDto ToDto(this User u) => new(u.Id, u.Email, u.FullName, u.Role, u.WorkshopId, u.BrigadeId, u.IsActive);
}

[ApiController, Route("api/users"), Authorize(Roles = Roles.Admin)]
public class UsersController(AuthDb db, TokenService tokens) : ControllerBase
{
    [HttpGet]
    public async Task<List<UserDto>> List() =>
        (await db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync()).ConvertAll(u => u.ToDto());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserDto>> Get(int id) => await db.Users.FindAsync(id) is { } u ? u.ToDto() : NotFound();

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(UserInput input)
    {
        if (input.Password is null) throw new RuleException("Укажите пароль", 400);
        var user = new User();
        Apply(user, input);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = user.Id }, user.ToDto());
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UserDto>> Update(int id, UserInput input)
    {
        if (await db.Users.FindAsync(id) is not { } user) return NotFound();
        if (id == User.Id() && (!input.IsActive || input.Role != Roles.Admin))
            throw new RuleException("Нельзя снять права администратора с самого себя");
        Apply(user, input);
        await db.SaveChangesAsync();
        await tokens.RevokeAllAsync(id);   // новые права вступят в силу после повторного входа
        return user.ToDto();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (id == User.Id()) throw new RuleException("Нельзя удалить самого себя");
        return await db.Users.Where(u => u.Id == id).ExecuteDeleteAsync() == 0 ? NotFound() : NoContent();
    }

    private static void Apply(User user, UserInput input)
    {
        if (input.Role == Roles.Master && input.WorkshopId is null) throw new RuleException("Мастеру нужно указать цех", 400);
        if (input.Role is Roles.Foreman or Roles.Worker && input.IsActive && (input.WorkshopId is null || input.BrigadeId is null))
            throw new RuleException("Члену бригады нужно указать цех и бригаду", 400);
        user.Email = input.Email.ToLowerInvariant();
        user.FullName = input.FullName;
        user.Role = input.Role;
        user.WorkshopId = input.WorkshopId;
        user.BrigadeId = input.BrigadeId;
        user.IsActive = input.IsActive;
        if (input.Password is not null) user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.Password);
    }
}

[ApiController, Route("api/audit"), Authorize(Roles = Roles.References)]
public class AuditController(AuthDb db) : ControllerBase
{
    /// <summary>Журнал операций, новые сверху.</summary>
    [HttpGet]
    public async Task<Paged<AuditDto>> List(string? search, int page = 1, int size = 50)
    {
        var q = db.Audit.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(a => a.UserName!.Contains(search) || a.Path.Contains(search));
        var items = await q.OrderByDescending(a => a.Id)
            .Skip((Math.Max(page, 1) - 1) * Math.Clamp(size, 1, 200)).Take(Math.Clamp(size, 1, 200))
            .Select(a => new AuditDto(a.Id, a.At, a.Service, a.UserName, a.Method, a.Path, a.Status, a.Ip)).ToListAsync();
        return new Paged<AuditDto>(items, await q.CountAsync());
    }
}
