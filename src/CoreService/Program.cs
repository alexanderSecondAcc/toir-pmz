using Toir.CoreService;
using Toir.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddToirDefaults<CoreDb>();
builder.Services.AddMemoryCache();
builder.Services.AddHostedService<MaintenanceReminder>();

var app = builder.Build();
app.UseToirDefaults();
app.Run();
