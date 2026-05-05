namespace IndustrialWebScada.Core.Models;

public class HistoryRecord
{
    public long Id { get; set; }
    public string TagId { get; set; } = string.Empty;
    public double Value { get; set; }
    public QualityCode Quality { get; set; }
    public DateTime Timestamp { get; set; }
}