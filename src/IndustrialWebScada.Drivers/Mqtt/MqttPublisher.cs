using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Client;
using System.Text.Json;

namespace IndustrialWebScada.Drivers.Mqtt;

public class MqttPublisher : IAsyncDisposable
{
    private readonly MqttPublisherConfig _config;
    private readonly ILogger<MqttPublisher> _logger;
    private IMqttClient? _client;

    public string BrokerId => _config.BrokerId;
    public bool IsConnected => _client?.IsConnected ?? false;

    public MqttPublisher(MqttPublisherConfig config, ILogger<MqttPublisher> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task ConnectAsync(CancellationToken ct)
    {
        var factory = new MqttFactory();
        _client = factory.CreateMqttClient();

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(_config.Host, _config.Port)
            .WithClientId(_config.ClientId)
            .WithCleanSession();

        if (!string.IsNullOrEmpty(_config.Username))
            options.WithCredentials(_config.Username, _config.Password);

        var connectOptions = options.Build();

        _client.DisconnectedAsync += async e =>
        {
            _logger.LogWarning("MQTT 断开连接: {Broker}, 原因: {Reason}", _config.BrokerId, e.Reason);
            await Task.Delay(5000, ct);
            try { await _client.ConnectAsync(connectOptions, ct); }
            catch { _logger.LogError("MQTT 重连失败: {Broker}", _config.BrokerId); }
        };

        await _client.ConnectAsync(connectOptions, ct);
        _logger.LogInformation("MQTT 已连接: {Broker} ({Host}:{Port})", _config.BrokerId, _config.Host, _config.Port);
    }

    public async Task PublishAsync(IReadOnlyDictionary<string, TagValue> snapshot, CancellationToken ct)
    {
        if (_client is null || !_client.IsConnected) return;

        foreach (var (tagId, tagValue) in snapshot)
        {
            try
            {
                var topic = $"{_config.TopicPrefix}/{tagValue.TagId.Replace('.', '/')}";
                var payload = JsonSerializer.Serialize(new
                {
                    tagValue.TagId,
                    Value = tagValue.Value?.ToString(),
                    Quality = tagValue.Quality.ToString(),
                    Timestamp = tagValue.Timestamp.ToString("O")
                });

                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(topic)
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtMostOnce)
                    .WithRetainFlag()
                    .Build();

                await _client.PublishAsync(message, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("MQTT 发布失败 {TagId}: {Message}", tagId, ex.Message);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisconnectAsync();
            _client.Dispose();
        }
    }
}