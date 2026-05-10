using IndustrialWebScada.Core.Drivers;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Application;

/// <summary>
/// 泵站控制命令服务桩实现
/// 所有控制操作目前仅记录日志，不直接写 PLC
/// 后续接入 Modbus 写入时只需替换此类的实现
/// </summary>
public class StubPumpStationCommandService : IPumpStationCommandService
{
    private readonly IDriverFactory _driverFactory;
    private readonly ILogger<StubPumpStationCommandService> _logger;

    public StubPumpStationCommandService(
        IDriverFactory driverFactory,
        ILogger<StubPumpStationCommandService> logger)
    {
        _driverFactory = driverFactory;
        _logger = logger;
    }

    public Task<CommandResult> StartPumpAsync(string deviceId, int pumpIndex)
    {
        _logger.LogWarning("[桩] 启动泵命令已记录但未执行: 设备={DeviceId}, 泵={PumpIndex}", deviceId, pumpIndex);
        return Task.FromResult(CommandResult.Ok($"泵{pumpIndex}启动命令已记录（桩实现，未实际写入）"));
    }

    public Task<CommandResult> StopPumpAsync(string deviceId, int pumpIndex)
    {
        _logger.LogWarning("[桩] 停止泵命令已记录但未执行: 设备={DeviceId}, 泵={PumpIndex}", deviceId, pumpIndex);
        return Task.FromResult(CommandResult.Ok($"泵{pumpIndex}停止命令已记录（桩实现，未实际写入）"));
    }

    public Task<CommandResult> ResetAccTimeAsync(string deviceId, int pumpIndex)
    {
        _logger.LogWarning("[桩] 累计清零命令已记录但未执行: 设备={DeviceId}, 泵={PumpIndex}", deviceId, pumpIndex);
        return Task.FromResult(CommandResult.Ok($"泵{pumpIndex}累计时间清零命令已记录（桩实现，未实际写入）"));
    }

    public Task<CommandResult> SetControlModeAsync(string deviceId, int mode)
    {
        _logger.LogWarning("[桩] 控制模式切换已记录但未执行: 设备={DeviceId}, 模式={Mode}", deviceId, mode);
        var modeName = mode switch { 0 => "手动", 1 => "水位控制", _ => $"模式{mode}" };
        return Task.FromResult(CommandResult.Ok($"控制模式切换为{modeName}已记录（桩实现，未实际写入）"));
    }

    public Task<CommandResult> SetFrequencyAsync(string deviceId, int pumpIndex, double frequency)
    {
        _logger.LogWarning("[桩] 频率设定已记录但未执行: 设备={DeviceId}, 泵={PumpIndex}, 频率={Freq}",
            deviceId, pumpIndex, frequency);
        return Task.FromResult(CommandResult.Ok($"泵{pumpIndex}频率设定{frequency}Hz已记录（桩实现，未实际写入）"));
    }
}