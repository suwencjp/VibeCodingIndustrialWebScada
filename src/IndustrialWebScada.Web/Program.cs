using IndustrialWebScada.Application;
using IndustrialWebScada.BackgroundServices;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Drivers;
using IndustrialWebScada.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/scada-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    .CreateLogger();
builder.Host.UseSerilog();

// 加载 Scada 配置
var scadaConfig = builder.Configuration.GetSection(ScadaConfig.SectionName).Get<ScadaConfig>()
    ?? throw new InvalidOperationException("缺少 Scada 配置节");
builder.Services.AddSingleton(scadaConfig);

// EF Core
var dbPath = Path.Combine(builder.Environment.ContentRootPath,
    scadaConfig.History.ConnectionString.Replace("Data Source=", ""));
builder.Services.AddDbContext<ScadaDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

// 应用服务
builder.Services.AddSingleton<JsonConfigLoader>();
builder.Services.AddSingleton<TagValueStore>();
builder.Services.AddSingleton<AlarmEngine>();
builder.Services.AddScoped<IHistoryRepository, HistoryRepository>();
builder.Services.AddScoped<IAlarmRepository, AlarmRepository>();
builder.Services.AddSingleton<IDriverFactory, DefaultDriverFactory>();

// Blazor + SignalR
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSignalR();

// 后台服务
builder.Services.AddHostedService<DataCollectionService>();
builder.Services.AddHostedService<AlarmMonitorService>();
builder.Services.AddHostedService<HistoryArchiveService>();
builder.Services.AddHostedService<MqttPublishService>();

var app = builder.Build();

// 确保数据库已创建
using (var scope = app.Services.CreateScope())
{
    var historyRepo = scope.ServiceProvider.GetRequiredService<IHistoryRepository>();
    var alarmRepo = scope.ServiceProvider.GetRequiredService<IAlarmRepository>();
    await historyRepo.EnsureCreatedAsync();
    await alarmRepo.EnsureCreatedAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<IndustrialWebScada.Web.Components.App>()
    .AddInteractiveServerRenderMode();

app.MapHub<ScadaHub>("/scadahub");

// 诊断 API - 验证后端数据
app.MapGet("/api/tags", (TagValueStore store) =>
{
    var all = store.GetAll();
    return Results.Json(all.ToDictionary(
        kv => kv.Key,
        kv => new { kv.Value.Value, Quality = kv.Value.Quality.ToString(), kv.Value.Timestamp }
    ));
});

app.MapGet("/api/status", (TagValueStore store, ScadaConfig config) =>
{
    return Results.Json(new
    {
        storeCount = store.GetAll().Count,
        deviceCount = config.Devices.Count,
        tags = config.Devices.SelectMany(d => d.Tags.Select(t => t.TagId)).ToList(),
        time = DateTime.Now.ToString("O")
    });
});

app.Run();