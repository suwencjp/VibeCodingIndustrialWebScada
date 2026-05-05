using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace IndustrialWebScada.Infrastructure;

public class JsonConfigLoader
{
    private readonly ILogger<JsonConfigLoader> _logger;

    public JsonConfigLoader(ILogger<JsonConfigLoader> logger)
    {
        _logger = logger;
    }

    public ScadaConfig Load(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"配置文件不存在: {filePath}");

        var json = File.ReadAllText(filePath);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var config = JsonSerializer.Deserialize<ScadaConfig>(json, options)
            ?? throw new InvalidOperationException("配置文件解析失败");

        _logger.LogInformation("已加载配置: {DeviceCount} 个设备, {MqttCount} 个MQTT发布器",
            config.Devices.Count, config.MqttPublishers.Count);

        return config;
    }

    public List<Device> BuildDevices(ScadaConfig config)
    {
        var devices = new List<Device>();

        foreach (var dc in config.Devices)
        {
            var device = new Device
            {
                DeviceId = dc.DeviceId,
                Name = dc.Name,
                Protocol = dc.Protocol,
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
                    Deadband = tc.Deadband,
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
            };

            if (dc.ModbusTcp != null)
            {
                device.DriverConfig = new ModbusTcpDriverConfig
                {
                    Host = dc.ModbusTcp.Host,
                    Port = dc.ModbusTcp.Port,
                    UnitId = dc.ModbusTcp.UnitId,
                    TimeoutMs = dc.ModbusTcp.TimeoutMs,
                    RetryCount = dc.ModbusTcp.RetryCount
                };
            }

            devices.Add(device);
        }

        return devices;
    }
}