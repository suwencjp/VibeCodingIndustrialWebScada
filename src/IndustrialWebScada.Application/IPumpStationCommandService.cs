namespace IndustrialWebScada.Application;

/// <summary>
/// 泵站控制命令服务接口
/// 所有控制写入操作必须通过此接口，不允许直接写 PLC
/// </summary>
public interface IPumpStationCommandService
{
    /// <summary>
    /// 启动指定泵
    /// </summary>
    /// <param name="deviceId">泵站设备ID</param>
    /// <param name="pumpIndex">泵编号（1-4）</param>
    Task<CommandResult> StartPumpAsync(string deviceId, int pumpIndex);

    /// <summary>
    /// 停止指定泵
    /// </summary>
    /// <param name="deviceId">泵站设备ID</param>
    /// <param name="pumpIndex">泵编号（1-4）</param>
    Task<CommandResult> StopPumpAsync(string deviceId, int pumpIndex);

    /// <summary>
    /// 清零指定泵的累计运行时间
    /// </summary>
    /// <param name="deviceId">泵站设备ID</param>
    /// <param name="pumpIndex">泵编号（1-4）</param>
    Task<CommandResult> ResetAccTimeAsync(string deviceId, int pumpIndex);

    /// <summary>
    /// 切换控制模式
    /// </summary>
    /// <param name="deviceId">泵站设备ID</param>
    /// <param name="mode">控制模式（0=手动，1=水位控制）</param>
    Task<CommandResult> SetControlModeAsync(string deviceId, int mode);

    /// <summary>
    /// 设置泵频率给定值
    /// </summary>
    /// <param name="deviceId">泵站设备ID</param>
    /// <param name="pumpIndex">泵编号（1-4）</param>
    /// <param name="frequency">频率值</param>
    Task<CommandResult> SetFrequencyAsync(string deviceId, int pumpIndex, double frequency);
}

/// <summary>
/// 命令执行结果
/// </summary>
public record CommandResult(bool Success, string Message)
{
    public static CommandResult Ok(string message = "操作成功") => new(true, message);
    public static CommandResult Fail(string message) => new(false, message);
}