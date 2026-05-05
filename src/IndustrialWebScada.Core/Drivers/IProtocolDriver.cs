using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Events;
using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Core.Drivers;

public interface IProtocolDriver
{
    string DriverId { get; }
    string ProtocolName { get; }
    DriverStatus Status { get; }

    event EventHandler<TagChangedEventArgs>? TagChanged;
    event EventHandler<DriverStatusChangedEventArgs>? StatusChanged;

    Task InitializeAsync(object driverConfig, CancellationToken ct);
    Task<IReadOnlyList<TagValue>> PollAsync(IReadOnlyList<TagPoint> points, CancellationToken ct);
    Task WriteAsync(string tagId, object value, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}

public enum DriverStatus
{
    Disconnected = 0,
    Connecting = 1,
    Connected = 2,
    Error = 3
}

public interface IDriverFactory
{
    IProtocolDriver Create(string protocolName);
    bool SupportsProtocol(string protocolName);
}