using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

namespace Toir.Shared;

/// <summary>Общая настройка сервисов: JWT, ошибки, аудит, OpenAPI, БД.</summary>
public static class ServiceDefaults
{
    public const string JwtIssuer = "toir";

    public static SymmetricSecurityKey JwtKey(IConfiguration config) =>
        new(Encoding.UTF8.GetBytes(config["Jwt:Key"] ?? throw new InvalidOperationException("Не задан Jwt:Key")));

    public static IServiceCollection AddToirAuth(this IServiceCollection services, IConfiguration config)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = JwtIssuer,
                ValidAudience = JwtIssuer,
                IssuerSigningKey = JwtKey(config),
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "name",
                RoleClaimType = "role"
            };
        });
        return services;
    }

    public static WebApplicationBuilder AddToirDefaults<TDb>(this WebApplicationBuilder builder) where TDb : DbContext
    {
        var services = builder.Services;
        services.AddToirAuth(builder.Configuration);
        // без явного [AllowAnonymous] любой эндпоинт требует входа
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddControllers();
        services.AddProblemDetails();
        services.AddExceptionHandler<ErrorHandler>();
        services.AddDbContext<TDb>(o => o
            .UseNpgsql(builder.Configuration.GetConnectionString("Db"))
            .UseSnakeCaseNamingConvention());
        services.AddSingleton<EventBus>();
        services.AddSingleton<AuditLog>();
        services.AddHostedService(sp => sp.GetRequiredService<AuditLog>());
        services.AddHealthChecks();
        services.AddOpenApi(o => o.AddDocumentTransformer((doc, _, _) =>
        {
            doc.Info.Title = builder.Environment.ApplicationName;
            doc.Servers = [new OpenApiServer { Url = "/" }];
            var scheme = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
            doc.Components ??= new OpenApiComponents();
            doc.Components.SecuritySchemes["Bearer"] = scheme;
            doc.SecurityRequirements.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
            });
            return Task.CompletedTask;
        }));
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            // сервисы доступны только из внутренней сети, заголовок ставит gateway
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownNetworks.Clear();
            o.KnownProxies.Clear();
        });
        return builder;
    }

    public static WebApplication UseToirDefaults(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseAuthentication();
        app.UseMiddleware<AuditMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthorization();
        app.MapControllers();
        app.MapOpenApi().AllowAnonymous();
        app.MapHealthChecks("/health").AllowAnonymous();
        return app;
    }
}
