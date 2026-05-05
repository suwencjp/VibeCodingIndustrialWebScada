using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Drivers.Modbus;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Drivers;

public class DefaultDriverFactory : IDriverFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private int _counter;

    public DefaultDriverFactory(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public IProtocolDriver Create(string protocolName)
    {
        var id = $"driver_{protocolName}_{Interlocked.Increment(ref _counter)}";
        return protocolName switch
        {
            "ModbusTcp" => new ModbusTcpDriver(id, _loggerFactory.CreateLogger<ModbusTcpDriver>()),
            _ => throw new NotSupportedException($"不支持的协议: {protocolName}")
        };
    }

    public bool SupportsProtocol(string protocolName) => protocolName switch
    {
        "ModbusTcp" => true,
        _ => false
    };
}