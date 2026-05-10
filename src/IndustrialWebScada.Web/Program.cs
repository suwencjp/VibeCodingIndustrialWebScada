using IndustrialWebScada.Application;
using IndustrialWebScada.BackgroundServices;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Drivers;
using IndustrialWebScada.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Serilog;
using System.Text.Json;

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

// 加载 Scada 配置（MqttPublishers、History 等仍从 appsettings）
var scadaConfig = builder.Configuration.GetSection(ScadaConfig.SectionName).Get<ScadaConfig>()
    ?? throw new InvalidOperationException("缺少 Scada 配置节");

// 从 config/devices.json + config/device-templates/ 加载设备
// dotnet run 开发模式下 ContentRootPath 指向 src/IndustrialWebScada.Web，需向上找 config
var contentRoot = builder.Environment.ContentRootPath;
var configDir = Path.Combine(contentRoot, "config");
if (!File.Exists(Path.Combine(configDir, "devices.json")))
    configDir = Path.Combine(contentRoot, "..", "..", "config");
var deviceListPath = Path.Combine(configDir, "devices.json");

if (File.Exists(deviceListPath))
{
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    var deviceListJson = File.ReadAllText(deviceListPath);
    var deviceList = JsonSerializer.Deserialize<DeviceListConfig>(deviceListJson, jsonOptions);

    if (deviceList?.Devices?.Count > 0)
    {
        var templateDir = Path.Combine(configDir, "device-templates");
        var templateCache = new Dictionary<string, DeviceTemplateConfig>();

        foreach (var entry in deviceList.Devices)
        {
            // 加载并缓存点表模板
            if (!templateCache.TryGetValue(entry.Template, out var template))
            {
                var templatePath = Path.Combine(templateDir, $"{entry.Template}.json");
                if (!File.Exists(templatePath))
                {
                    Log.Warning("点表模板不存在: {TemplatePath}，跳过设备 {DeviceId}", templatePath, entry.DeviceId);
                    continue;
                }
                var templateJson = File.ReadAllText(templatePath);
                template = JsonSerializer.Deserialize<DeviceTemplateConfig>(templateJson, jsonOptions)
                    ?? throw new InvalidOperationException($"模板解析失败: {templatePath}");
                templateCache[entry.Template] = template;
            }

            // 用模板展开点表，{DeviceId} 替换为实际设备ID
            var tags = template.Tags.Select(t => new TagConfig
            {
                TagId = t.TagId.Replace("{DeviceId}", entry.DeviceId),
                Name = t.Name,
                DataType = t.DataType,
                Address = t.Address,
                RegisterCount = t.RegisterCount,
                RegisterType = t.RegisterType,
                Unit = t.Unit,
                ScanRateMs = t.ScanRateMs,
                EnableHistory = t.EnableHistory,
                Deadband = t.Deadband,
                AlarmRules = t.AlarmRules,
                EnableScan = t.EnableScan
            }).ToList();

            scadaConfig.Devices.Add(new DeviceConfig
            {
                DeviceId = entry.DeviceId,
                Name = entry.Name,
                Protocol = template.Protocol,
                ModbusTcp = entry.ModbusTcp,
                Tags = tags
            });
        }

        Log.Information("从外部配置加载 {Count} 个设备，使用 {TemplateCount} 个点表模板",
            deviceList.Devices.Count, templateCache.Count);
    }
}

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
builder.Services.AddSingleton<IDeviceManager, DeviceManager>();
builder.Services.AddScoped<IHistoryRepository, HistoryRepository>();
builder.Services.AddScoped<IAlarmRepository, AlarmRepository>();
builder.Services.AddSingleton<IDriverFactory, DefaultDriverFactory>();
builder.Services.AddSingleton<PumpStationService>();
builder.Services.AddSingleton<IPumpStationCommandService, StubPumpStationCommandService>();
builder.Services.AddSingleton<TagValueNotifier>();

// Blazor + SignalR
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSignalR();

// 后台服务
builder.Services.AddHostedService<DataCollectionService>();
builder.Services.AddHostedService<AlarmMonitorService>();
builder.Services.AddHostedService<HistoryArchiveService>();
builder.Services.AddHostedService<MqttPublishService>();
builder.Services.AddHostedService<DataPushService>();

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

app.MapGet("/api/device-status", (IDeviceManager dm) =>
{
    var devices = dm.GetAllDeviceStatus();
    return Results.Json(devices.Select(d => new
    {
        d.DeviceId,
        d.DeviceName,
        State = d.State.ToString(),
        d.TotalTags,
        d.GoodTags,
        d.ConsecutiveFailures,
        d.LastError
    }));
});

app.Run();