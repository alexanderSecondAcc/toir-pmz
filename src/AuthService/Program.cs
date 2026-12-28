using Microsoft.EntityFrameworkCore;
using Toir.AuthService;
using Toir.Contracts;
using Toir.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddToirDefaults<AuthDb>();
builder.Services.AddScoped<TokenService>();

var app = builder.Build();
app.UseToirDefaults();

// Только для внутренней сети: gateway этот путь наружу не публикует
app.MapGet("/internal/recipients", (AuthDb db, int? userId, int? workshopId, int? brigadeId) =>
        db.Users.Where(u => u.IsActive && (userId != null
                ? u.Id == userId
                : u.Role == Roles.RmsHead || u.Role == Roles.Engineer
                  || (u.Role == Roles.Master && u.WorkshopId == workshopId)
                  || (u.Role == Roles.Foreman && u.BrigadeId == brigadeId)))
            .Select(u => u.Email).ToListAsync())
    .AllowAnonymous().ExcludeFromDescription();

app.Run();
