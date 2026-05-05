using IndustrialWebScada.Core.Drivers;

namespace IndustrialWebScada.Core.Events;

public class DriverStatusChangedEventArgs : EventArgs
{
    public string DriverId { get; }
    public DriverStatus Status { get; }
    public string? Message { get; }

    public DriverStatusChangedEventArgs(string driverId, DriverStatus status, string? message = null)
    {
        DriverId = driverId;
        Status = status;
        Message = message;
    }
}