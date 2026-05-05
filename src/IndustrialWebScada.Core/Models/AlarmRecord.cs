namespace IndustrialWebScada.Core.Models;

public class AlarmRecord
{
    public int Id { get; set; }
    public string TagId { get; set; } = string.Empty;
    public string RuleId { get; set; } = string.Empty;
    public AlarmType Type { get; set; }
    public AlarmSeverity Severity { get; set; }
    public string Message { get; set; } = string.Empty;
    public double TriggerValue { get; set; }
    public double Threshold { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool IsAcknowledged { get; set; }
    public DateTime? AckTime { get; set; }
    public string? AckUser { get; set; }
    public bool IsCleared { get; set; }
    public DateTime? ClearTime { get; set; }
}