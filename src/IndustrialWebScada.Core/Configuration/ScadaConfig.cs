using System.Text.Json.Serialization;

namespace IndustrialWebScada.Core.Configuration;

public class ScadaConfig
{
    public const string SectionName = "Scada";
    public List<DeviceConfig> Devices { get; set; } = new();
    public List<MqttPublisherConfig> MqttPublishers { get; set; } = new();
    public HistoryConfig History { get; set; } = new();
}

/// <summary>设备列表条目（devices.json 中的设备）</summary>
public class DeviceEntry
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public ModbusTcpDriverConfig? ModbusTcp { get; set; }
    public bool EnableScan { get; set; } = true;
}

/// <summary>设备列表文件（config/devices.json）</summary>
public class DeviceListConfig
{
    public List<DeviceEntry> Devices { get; set; } = new();
}

/// <summary>通讯点表模板（config/device-templates/*.json）</summary>
public class DeviceTemplateConfig
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Protocol { get; set; } = "ModbusTcp";
    public List<TagConfig> Tags { get; set; } = new();
}

public class DeviceConfig
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Protocol { get; set; } = "ModbusTcp";
    public ModbusTcpDriverConfig? ModbusTcp { get; set; }
    public List<TagConfig> Tags { get; set; } = new();
}

public class ModbusTcpDriverConfig
{
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 502;
    public byte UnitId { get; set; } = 1;
    public int TimeoutMs { get; set; } = 3000;
    public int RetryCount { get; set; } = 3;
}

public class TagConfig
{
    public string TagId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DataType { get; set; } = "Int16";
    public string Address { get; set; } = "000000";
    public int RegisterCount { get; set; } = 1;
    public string? RegisterType { get; set; }
    public string Unit { get; set; } = string.Empty;
    public int ScanRateMs { get; set; } = 1000;
    public bool EnableHistory { get; set; }
    public double? Deadband { get; set; }
    public List<AlarmRuleConfig> AlarmRules { get; set; } = new();
    public bool EnableScan { get; set; } = true;
}

public class AlarmRuleConfig
{
    public string RuleId { get; set; } = string.Empty;
    public string Type { get; set; } = "High";
    public double Threshold { get; set; }
    public string Severity { get; set; } = "Warning";
    public double DeadbandPercent { get; set; } = 2;
    public int DelaySeconds { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class MqttPublisherConfig
{
    public string BrokerId { get; set; } = string.Empty;
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 1883;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string ClientId { get; set; } = "ScadaPublisher";
    public string TopicPrefix { get; set; } = "scada";
    public int PublishIntervalMs { get; set; } = 2000;
    public bool Enabled { get; set; } = true;
}

public class HistoryConfig
{
    public string StorageType { get; set; } = "SQLite";
    public string ConnectionString { get; set; } = "Data Source=scada-history.db";
    public int ArchiveIntervalSeconds { get; set; } = 10;
    public int RetentionDays { get; set; } = 365;
}