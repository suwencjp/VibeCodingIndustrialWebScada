namespace IndustrialWebScada.Core.Models;

public enum AlarmType
{
    HighHigh = 0,
    High = 1,
    Low = 2,
    LowLow = 3,
    StateChange = 4,
    Deviation = 5
}

public enum AlarmSeverity
{
    Emergency = 0,
    Critical = 1,
    Warning = 2,
    Info = 3
}