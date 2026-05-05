using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Core.Events;

public class AlarmEventArgs : EventArgs
{
    public AlarmRecord Record { get; }
    public bool IsCleared { get; }

    public AlarmEventArgs(AlarmRecord record, bool isCleared)
    {
        Record = record;
        IsCleared = isCleared;
    }
}