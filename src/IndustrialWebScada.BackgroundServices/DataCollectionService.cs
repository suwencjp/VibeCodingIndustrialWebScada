using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

public class DataCollectionService : BackgroundService
{
    private readonly IDriverFactory _driverFactory;
    private readonly ScadaConfig _config;
    private readonly TagValueStore _store;
    private readonly AlarmEngine _alarmEngine;
    private readonly ILogger<DataCollectionService> _logger;
    private readonly Dictionary<string, IProtocolDriver> _driverMap = new();

    public DataCollectionService(
        IDriverFactory driverFactory,
        ScadaConfig config,
        TagValueStore store,
        AlarmEngine alarmEngine,
        ILogger<DataCollectionService> logger)
    {
        _driverFactory = driverFactory;
        _config = config;
        _store = store;
        _alarmEngine = alarmEngine;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("数据采集服务启动");

        var devices = _config.Devices.Select(dc => new Device
        {
            DeviceId = dc.DeviceId,
            Name = dc.Name,
            Protocol = dc.Protocol,
            DriverConfig = dc.ModbusTcp!,
            Tags = dc.Tags.Select(tc => new TagPoint
            {
                TagId = tc.TagId,
                DeviceId = dc.DeviceId,
                Name = tc.Name,
                DataType = tc.DataType,
                Address = tc.Address.ToString(),
                Unit = tc.Unit,
                ScanRateMs = tc.ScanRateMs,
                EnableHistory = tc.EnableHistory,
                AlarmRules = tc.AlarmRules.Select(ar => new AlarmRule
                {
                    RuleId = ar.RuleId,
                    TagId = tc.TagId,
                    Type = Enum.Parse<AlarmType>(ar.Type),
                    Threshold = ar.Threshold,
                    Severity = Enum.Parse<AlarmSeverity>(ar.Severity),
                    DeadbandPercent = ar.DeadbandPercent,
                    DelaySeconds = ar.DelaySeconds,
                    Message = ar.Message
                }).ToList()
            }).ToList()
        }).ToList();

        _store.Initialize(devices);
        _alarmEngine.Initialize(devices);

        // 按设备ID创建驱动并建立映射
        foreach (var device in devices)
        {
            try
            {
                var driver = _driverFactory.Create(device.Protocol);
                _driverMap[device.DeviceId] = driver;
                await driver.InitializeAsync(device.DriverConfig, ct);
                _logger.LogInformation("设备 {DeviceId} 驱动已初始化", device.DeviceId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "设备 {DeviceId} 驱动初始化失败", device.DeviceId);
            }
        }

        // 按 ScanRate 分组轮询
        var rateGroups = devices
            .SelectMany(d => d.Tags.Select(t => new PollItem(t.ScanRateMs, t, d.DeviceId)))
            .GroupBy(x => x.ScanRateMs);

        var tasks = rateGroups.Select(group => PollGroupAsync(group.Key, group.ToList(), ct));
        await Task.WhenAll(tasks);
    }

    private async Task PollGroupAsync(int intervalMs, List<PollItem> items, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                var driverTags = items.GroupBy(x => x.DeviceId);
                foreach (var group in driverTags)
                {
                    if (!_driverMap.TryGetValue(group.Key, out var driver))
                    {
                        _logger.LogWarning("未找到设备 {DeviceId} 的驱动", group.Key);
                        continue;
                    }

                    var tags = group.Select(x => x.Tag).Cast<TagPoint>().ToList();
                    var values = await driver.PollAsync(tags, ct);
                    _store.Update(values);

                    // 首次轮询记录日志
                    if (sw.ElapsedMilliseconds < 5000)
                    {
                        foreach (var v in values)
                            _logger.LogDebug("  {TagId} = {Value} ({Quality})", v.TagId, v.Value, v.Quality);
                    }

                    _ = _alarmEngine.Evaluate(_store.GetAll());
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "轮询异常");
            }

            sw.Stop();
            var delay = Math.Max(0, intervalMs - (int)sw.ElapsedMilliseconds);
            if (delay > 0)
                await Task.Delay(delay, ct);
        }
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        _logger.LogInformation("数据采集服务停止");
        foreach (var driver in _driverMap.Values)
        {
            try { await driver.StopAsync(ct); } catch { }
        }
        await base.StopAsync(ct);
    }

    private record PollItem(int ScanRateMs, TagPoint Tag, string DeviceId);
}