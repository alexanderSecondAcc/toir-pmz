using Toir.NotificationService;
using Toir.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.AddToirDefaults<NotifyDb>();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<LiveConnections>();
builder.Services.AddHostedService<EventConsumer>();

var app = builder.Build();
app.UseToirDefaults();
app.Run();
