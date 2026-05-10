namespace IndustrialWebScada.Core.Models;

/// <summary>
/// 设备通讯状态
/// </summary>
public enum DeviceCommState
{
    /// <summary>离线 — 初始化或连续失败</summary>
    Offline = 0,
    /// <summary>在线 — 最近一次轮询成功</summary>
    Online = 1,
    /// <summary>降级 — 部分标签读取失败</summary>
    Degraded = 2
}

/// <summary>
/// 单个设备的通讯状态信息
/// </summary>
public class DeviceStatusInfo
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public DeviceCommState State { get; set; } = DeviceCommState.Offline;
    public DateTime LastSuccessTime { get; set; }
    public DateTime LastFailureTime { get; set; }
    public int ConsecutiveFailures { get; set; }
    public string? LastError { get; set; }
    public int TotalTags { get; set; }
    public int GoodTags { get; set; }

    /// <summary>是否在线（最近通讯成功）</summary>
    public bool IsOnline => State == DeviceCommState.Online;
}