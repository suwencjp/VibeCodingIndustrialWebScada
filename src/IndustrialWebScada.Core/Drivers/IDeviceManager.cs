using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Core.Drivers;

/// <summary>
/// 设备管理器接口 — 管理设备生命周期和通讯状态
/// </summary>
public interface IDeviceManager
{
    /// <summary>获取所有设备状态快照</summary>
    IReadOnlyList<DeviceStatusInfo> GetAllDeviceStatus();

    /// <summary>获取单个设备状态</summary>
    DeviceStatusInfo? GetDeviceStatus(string deviceId);

    /// <summary>在线设备数量</summary>
    int OnlineCount { get; }

    /// <summary>离线设备数量</summary>
    int OfflineCount { get; }

    /// <summary>降级设备数量</summary>
    int DegradedCount { get; }

    /// <summary>
    /// 报告设备轮询结果（由采集服务调用）
    /// </summary>
    void ReportPollResult(string deviceId, int totalTags, int goodTags, string? error = null);

    /// <summary>设备状态变更事件（用于推送 UI 刷新）</summary>
    event EventHandler? StatusChanged;
}