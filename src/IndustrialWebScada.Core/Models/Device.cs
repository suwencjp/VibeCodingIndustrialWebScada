namespace IndustrialWebScada.Core.Models;

public class Device
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Protocol { get; set; } = "ModbusTcp";
    public object DriverConfig { get; set; } = null!;
    public List<TagPoint> Tags { get; set; } = new();
}