namespace IndustrialWebScada.Core.Models;

public class AlarmRule
{
    public string RuleId { get; set; } = Guid.NewGuid().ToString();
    public string TagId { get; set; } = string.Empty;
    public AlarmType Type { get; set; }
    public double Threshold { get; set; }
    public AlarmSeverity Severity { get; set; } = AlarmSeverity.Warning;
    public double DeadbandPercent { get; set; } = 2;
    public int DelaySeconds { get; set; }
    public string Message { get; set; } = string.Empty;
}