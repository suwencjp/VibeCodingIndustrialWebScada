using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

/// <summary>
/// 数据采集服务 — 并行轮询所有设备，支持批量读取和设备状态追踪
/// </summary>
public sealed class DataCollectionService : BackgroundService
{
    private readonly IDriverFactory _driverFactory;
    private readonly ScadaConfig _config;
    private readonly TagValueStore _store;
    private readonly AlarmEngine _alarmEngine;
    private readonly IDeviceManager _deviceManager;
    private readonly ILogger<DataCollectionService> _logger;
    private readonly Dictionary<string, IProtocolDriver> _driverMap = new();
    private readonly Dictionary<string, Device> _deviceMap = new();

    // 轮询间隔组（1000ms / 2000ms / 5000ms）
    private readonly List<PollGroup> _pollGroups = new();

    public DataCollectionService(
        IDriverFactory driverFactory,
        ScadaConfig config,
        TagValueStore store,
        AlarmEngine alarmEngine,
        IDeviceManager deviceManager,
        ILogger<DataCollectionService> logger)
    {
        _driverFactory = driverFactory;
        _config = config;
        _store = store;
        _alarmEngine = alarmEngine;
        _deviceManager = deviceManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("数据采集服务启动");

        // 1. 构建设备和标签
        var devices = BuildDevices();
        foreach (var d in devices)
            _deviceMap[d.DeviceId] = d;

        // 2. 初始化 Store 和报警引擎
        _store.Initialize(devices);
        _alarmEngine.Initialize(devices);

        // 3. 为每个设备创建驱动并注册到 DeviceManager
        foreach (var device in devices)
        {
            try
            {
                var driver = _driverFactory.Create(device.Protocol);
                _driverMap[device.DeviceId] = driver;
                await driver.InitializeAsync(device.DriverConfig, ct);

                // 注册到设备管理器（初始状态为 Offline）
                ((DeviceManager)_deviceManager).RegisterDevice(device.DeviceId, device.Name, device.Tags.Count);
                _logger.LogInformation("设备 {DeviceId} ({Name}) 驱动已初始化, {TagCount} 个标签",
                    device.DeviceId, device.Name, device.Tags.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "设备 {DeviceId} 驱动初始化失败", device.DeviceId);
                // 初始化失败也注册，状态为 Offline
                ((DeviceManager)_deviceManager).RegisterDevice(device.DeviceId, device.Name, device.Tags.Count);
            }
        }

        // 4. 按 ScanRate 分组，每个组内的设备并行轮询
        BuildPollGroups(devices);

        var tasks = _pollGroups.Select(g => RunPollGroupAsync(g, ct)).ToList();
        await Task.WhenAll(tasks);
    }

    private List<Device> BuildDevices()
    {
        return _config.Devices.Select(dc => new Device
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
                Address = tc.Address,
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
    }

    /// <summary>
    /// 按轮询间隔分组，每组内的设备并行采集
    /// </summary>
    private void BuildPollGroups(List<Device> devices)
    {
        // 按间隔分组：同一间隔的所有设备标签汇集
        var intervalGroups = new Dictionary<int, Dictionary<string, List<TagPoint>>>();

        foreach (var device in devices)
        {
            foreach (var tag in device.Tags)
            {
                var interval = tag.ScanRateMs;
                if (!intervalGroups.TryGetValue(interval, out var devDict))
                {
                    devDict = new Dictionary<string, List<TagPoint>>();
                    intervalGroups[interval] = devDict;
                }
                if (!devDict.TryGetValue(device.DeviceId, out var tagList))
                {
                    tagList = new List<TagPoint>();
                    devDict[device.DeviceId] = tagList;
                }
                tagList.Add(tag);
            }
        }

        foreach (var (interval, devDict) in intervalGroups)
        {
            _pollGroups.Add(new PollGroup(interval, devDict));
        }

        _logger.LogInformation("轮询分组: {Count} 个间隔组", _pollGroups.Count);
    }

    /// <summary>
    /// 运行单个轮询间隔组 — 组内设备并行轮询
    /// </summary>
    private async Task RunPollGroupAsync(PollGroup group, CancellationToken ct)
    {
        _logger.LogInformation("轮询组启动: 间隔={Interval}ms, 设备={Count}台", group.IntervalMs, group.DeviceTags.Count);

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                // 组内所有设备并行轮询
                var tasks = group.DeviceTags.Select(kv =>
                    PollDeviceAsync(kv.Key, kv.Value, ct)).ToList();

                await Task.WhenAll(tasks);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "轮询组异常 interval={Interval}ms", group.IntervalMs);
            }

            sw.Stop();
            var remaining = group.IntervalMs - (int)sw.ElapsedMilliseconds;
            if (remaining > 0)
                await Task.Delay(remaining, ct);
        }
    }

    /// <summary>
    /// 轮询单个设备 — 一次连接读取所有标签
    /// </summary>
    private async Task PollDeviceAsync(string deviceId, List<TagPoint> tags, CancellationToken ct)
    {
        if (!_driverMap.TryGetValue(deviceId, out var driver))
        {
            _logger.LogWarning("未找到设备 {DeviceId} 的驱动", deviceId);
            _deviceManager.ReportPollResult(deviceId, tags.Count, 0, "驱动未初始化");
            return;
        }

        try
        {
            var values = await driver.PollAsync(tags, ct);

            // 统计 Good 标签数量
            int goodCount = values.Count(v => v.Quality == QualityCode.Good);

            // 先更新设备状态，再写入 TagValueStore（触发 UI 刷新时 DeviceManager 已就绪）
            _deviceManager.ReportPollResult(deviceId, tags.Count, goodCount);
            _store.Update(values);

            // 评估该设备的报警
            _ = _alarmEngine.Evaluate(_store.GetAll());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "设备 {DeviceId} 轮询失败", deviceId);
            _deviceManager.ReportPollResult(deviceId, tags.Count, 0, ex.Message);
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

    /// <summary>轮询间隔分组</summary>
    private sealed class PollGroup
    {
        public int IntervalMs { get; }
        /// <summary>deviceId -> tags</summary>
        public Dictionary<string, List<TagPoint>> DeviceTags { get; }

        public PollGroup(int intervalMs, Dictionary<string, List<TagPoint>> deviceTags)
        {
            IntervalMs = intervalMs;
            DeviceTags = deviceTags;
        }
    }
}