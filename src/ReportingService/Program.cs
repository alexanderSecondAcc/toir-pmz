using System.Globalization;
using QuestPDF.Infrastructure;
using Toir.ReportingService;
using Toir.Shared;

QuestPDF.Settings.License = LicenseType.Community;
CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("ru-RU");

var builder = WebApplication.CreateBuilder(args);
builder.AddToirDefaults<ReportingDb>();
builder.Services.AddSingleton<ReportQueue>();
builder.Services.AddSingleton<IReportBuilder, DowntimeReport>();
builder.Services.AddSingleton<IReportBuilder, RequestsReport>();
builder.Services.AddSingleton<IReportBuilder, MaterialsReport>();
builder.Services.AddHostedService<ReportWorker>();

var app = builder.Build();
app.UseToirDefaults();
app.Run();
