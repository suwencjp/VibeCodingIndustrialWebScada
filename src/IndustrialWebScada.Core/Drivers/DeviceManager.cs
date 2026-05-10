using IndustrialWebScada.Core.Models;
using System.Collections.Concurrent;

namespace IndustrialWebScada.Core.Drivers;

/// <summary>
/// 设备管理器 — 线程安全地追踪所有设备通讯状态
/// </summary>
public sealed class DeviceManager : IDeviceManager
{
    private readonly ConcurrentDictionary<string, DeviceStatusInfo> _devices = new();

    public int OnlineCount => _devices.Values.Count(d => d.State == DeviceCommState.Online);
    public int OfflineCount => _devices.Values.Count(d => d.State == DeviceCommState.Offline);
    public int DegradedCount => _devices.Values.Count(d => d.State == DeviceCommState.Degraded);

    public event EventHandler? StatusChanged;

    /// <summary>
    /// 注册设备（初始化时调用）
    /// </summary>
    public void RegisterDevice(string deviceId, string deviceName, int totalTags)
    {
        _devices.TryAdd(deviceId, new DeviceStatusInfo
        {
            DeviceId = deviceId,
            DeviceName = deviceName,
            State = DeviceCommState.Offline,
            TotalTags = totalTags,
            LastSuccessTime = DateTime.MinValue,
            LastFailureTime = DateTime.MinValue
        });
    }

    public IReadOnlyList<DeviceStatusInfo> GetAllDeviceStatus()
        => _devices.Values.ToList().AsReadOnly();

    public DeviceStatusInfo? GetDeviceStatus(string deviceId)
        => _devices.TryGetValue(deviceId, out var info) ? info : null;

    public void ReportPollResult(string deviceId, int totalTags, int goodTags, string? error = null)
    {
        if (!_devices.TryGetValue(deviceId, out var info))
            return;

        var previousState = info.State;
        info.TotalTags = totalTags;
        info.GoodTags = goodTags;

        if (goodTags == totalTags && error is null)
        {
            // 全部成功
            info.State = DeviceCommState.Online;
            info.LastSuccessTime = DateTime.UtcNow;
            info.ConsecutiveFailures = 0;
            info.LastError = null;
        }
        else if (goodTags > 0)
        {
            // 部分成功
            info.State = DeviceCommState.Degraded;
            info.LastSuccessTime = DateTime.UtcNow;
            info.ConsecutiveFailures = 0;
            info.LastError = error;
        }
        else
        {
            // 全部失败
            info.ConsecutiveFailures++;
            info.LastFailureTime = DateTime.UtcNow;
            info.LastError = error;

            // 连续失败 3 次以上判定离线
            info.State = info.ConsecutiveFailures >= 3
                ? DeviceCommState.Offline
                : DeviceCommState.Degraded;
        }

        // 状态变更时触发事件
        if (info.State != previousState)
            StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}