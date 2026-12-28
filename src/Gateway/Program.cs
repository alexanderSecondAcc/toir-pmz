using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Toir.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddToirAuth(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // порт gateway открыт только на localhost, внешний трафик приходит через nginx
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});

static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "unknown";
static RateLimitPartition<string> PerMinute(string key, int limit) =>
    RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
    {
        PermitLimit = limit, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6
    });

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // 100 запросов в минуту на пользователя
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
        PerMinute(c.User.Id() is { } id ? $"user:{id}" : $"ip:{Ip(c)}", 100));
    // защита входа от подбора пароля
    o.AddPolicy("auth", c => PerMinute($"auth:{Ip(c)}", 20));
});

var app = builder.Build();
app.UseForwardedHeaders();
app.UseStatusCodePages();
app.Use((ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    return next();
});
app.UseSwaggerUI(o =>
{
    o.RoutePrefix = "swagger";
    foreach (var name in new[] { "core", "auth", "reporting", "notification" })
        o.SwaggerEndpoint($"/openapi/{name}.json", $"{name}-service");
});
app.UseAuthentication();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).DisableRateLimiting();
app.MapReverseProxy();
app.Run();
