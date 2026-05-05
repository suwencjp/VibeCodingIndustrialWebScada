namespace IndustrialWebScada.Core.Models;

public class TagValue
{
    public string TagId { get; set; } = string.Empty;
    public object? Value { get; set; }
    public QualityCode Quality { get; set; } = QualityCode.Good;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    public TagValue Clone() => new()
    {
        TagId = TagId,
        Value = Value,
        Quality = Quality,
        Timestamp = Timestamp
    };
}