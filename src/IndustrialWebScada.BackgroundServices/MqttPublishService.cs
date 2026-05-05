using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Drivers.Mqtt;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

public class MqttPublishService : BackgroundService
{
    private readonly TagValueStore _store;
    private readonly ScadaConfig _config;
    private readonly ILogger<MqttPublishService> _logger;
    private readonly List<MqttPublisher> _publishers = new();

    public MqttPublishService(
        TagValueStore store,
        ScadaConfig config,
        ILogger<MqttPublishService> logger)
    {
        _store = store;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("MQTT 发布服务启动");

        foreach (var mqttConfig in _config.MqttPublishers.Where(m => m.Enabled))
        {
            try
            {
                var publisher = new MqttPublisher(mqttConfig,
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<MqttPublisher>.Instance);
                await publisher.ConnectAsync(ct);
                _publishers.Add(publisher);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MQTT Broker {BrokerId} 连接失败", mqttConfig.BrokerId);
            }
        }

        if (_publishers.Count == 0)
        {
            _logger.LogWarning("无可用 MQTT Broker，发布服务退出");
            return;
        }

        var intervalMs = _config.MqttPublishers
            .Where(m => m.Enabled)
            .Select(m => m.PublishIntervalMs)
            .DefaultIfEmpty(2000)
            .Min();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var snapshot = _store.GetAll();
                foreach (var publisher in _publishers)
                {
                    if (publisher.IsConnected)
                        await publisher.PublishAsync(snapshot, ct);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MQTT 发布异常");
            }

            await Task.Delay(intervalMs, ct);
        }
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        foreach (var pub in _publishers)
            await pub.DisposeAsync();
        await base.StopAsync(ct);
    }
}