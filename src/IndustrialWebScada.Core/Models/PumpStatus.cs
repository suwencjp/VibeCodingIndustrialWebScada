namespace IndustrialWebScada.Core.Models;

/// <summary>
/// 泵运行状态枚举
/// </summary>
public enum PumpState
{
    /// <summary>停止</summary>
    Stopped = 0,
    /// <summary>运行中</summary>
    Running = 1,
    /// <summary>故障</summary>
    Fault = 2
}

/// <summary>
/// 泵状态计算工具类，封装状态判断逻辑，避免在 Razor 页面中写大量 if 判断
/// </summary>
public static class PumpStatusHelper
{
    /// <summary>
    /// 根据泵的故障信号和运行信号判断泵状态
    /// 判断优先级：故障 > 运行 > 停止
    /// </summary>
    /// <param name="pumpFault">泵故障信号 PUMPx_FAULT</param>
    /// <param name="vfdFault">变频故障信号 PUMPx_VFD_FAULT</param>
    /// <param name="vfdRunning">变频运行信号 PUMPx_VFD_RUNNING</param>
    /// <returns>泵运行状态</returns>
    public static PumpState CalculateState(object? pumpFault, object? vfdFault, object? vfdRunning)
    {
        var isFault = ToBool(pumpFault) || ToBool(vfdFault);
        if (isFault)
            return PumpState.Fault;

        var isRunning = ToBool(vfdRunning);
        if (isRunning)
            return PumpState.Running;

        return PumpState.Stopped;
    }

    /// <summary>
    /// 获取泵状态对应的 CSS 颜色类名
    /// 绿色=停止，红色=运行，黄色=故障
    /// </summary>
    public static string GetStatusColor(PumpState state) => state switch
    {
        PumpState.Stopped => "#22c55e",   // 绿色
        PumpState.Running => "#ef4444",   // 红色
        PumpState.Fault => "#eab308",     // 黄色
        _ => "#6b7280"
    };

    /// <summary>
    /// 获取泵状态对应的中文描述
    /// </summary>
    public static string GetStatusText(PumpState state) => state switch
    {
        PumpState.Stopped => "停止",
        PumpState.Running => "运行",
        PumpState.Fault => "故障",
        _ => "未知"
    };

    /// <summary>
    /// 获取控制模式的中文描述
    /// </summary>
    public static string GetControlModeText(object? mode)
    {
        var modeValue = ToInt(mode);
        return modeValue switch
        {
            0 => "手动模式",
            1 => "水位控制模式",
            _ => $"模式{modeValue}"
        };
    }

    /// <summary>
    /// 将 object? 安全转换为 bool
    /// </summary>
    private static bool ToBool(object? value)
    {
        if (value is bool b) return b;
        if (value is int i) return i != 0;
        if (value is short s) return s != 0;
        if (value is double d) return d != 0;
        if (value is float f) return f != 0;
        if (value is string str)
            return str is "1" or "true" or "True";
        return false;
    }

    /// <summary>
    /// 将 object? 安全转换为 int
    /// </summary>
    private static int ToInt(object? value)
    {
        if (value is int i) return i;
        if (value is short s) return s;
        if (value is double d) return (int)d;
        if (value is float f) return (int)f;
        if (value is string str && int.TryParse(str, out var parsed))
            return parsed;
        return 0;
    }

    /// <summary>
    /// 将 object? 安全转换为 double
    /// </summary>
    public static double ToDouble(object? value)
    {
        if (value is double d) return d;
        if (value is float f) return f;
        if (value is int i) return i;
        if (value is short s) return s;
        if (value is string str && double.TryParse(str, out var parsed))
            return parsed;
        return 0;
    }
}