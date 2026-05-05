namespace IndustrialWebScada.Core.Models;

public class TagPoint
{
    public string TagId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DataType { get; set; } = "Int16";
    public string Address { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public int ScanRateMs { get; set; } = 1000;
    public bool EnableHistory { get; set; }
    public double? Deadband { get; set; }
    public List<AlarmRule> AlarmRules { get; set; } = new();
}