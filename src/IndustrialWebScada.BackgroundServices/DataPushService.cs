using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

/// <summary>
/// 实时数据推送服务 — 订阅 TagValueStore 的数据变化事件，
/// 通过 ScadaHub 向所有外部 SignalR 客户端广播。
/// 
/// 推送协议：
///   - "TagValueChanged"：每次设备轮询完成后，推送该批次变化的标签值
///   - 按设备分组推送，外部客户端通过 SubscribeDevice 订阅特定设备
/// </summary>
public sealed class DataPushService : BackgroundService
{
    private readonly TagValueStore _store;
    private readonly IHubContext<ScadaHub> _hubContext;
    private readonly ILogger<DataPushService> _logger;

    // 防抖：避免过于频繁的推送，每批次变化合并到一个时间窗口内
    private readonly object _batchLock = new();
    private List<TagValue> _pendingBatch = new();
    private DateTime _lastPushTime = DateTime.MinValue;
    private const int PushIntervalMs = 100; // 最小推送间隔（降低延迟）

    public DataPushService(
        TagValueStore store,
        IHubContext<ScadaHub> hubContext,
        ILogger<DataPushService> logger)
    {
        _store = store;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("数据推送服务启动");

        _store.ValuesUpdated += OnValuesUpdated;

        // 后台定时刷新：确保积压的数据在间隔到期时被推送
        _ = FlushLoopAsync(ct);

        return Task.CompletedTask;
    }

    private void OnValuesUpdated(object? sender, IReadOnlyList<TagValue> changed)
    {
        lock (_batchLock)
        {
            _pendingBatch.AddRange(changed);

            // 如果距离上次推送超过间隔，立即推送
            if ((DateTime.UtcNow - _lastPushTime).TotalMilliseconds >= PushIntervalMs)
            {
                _ = FlushPendingAsync();
            }
            // 否则等 FlushLoop 来推送
        }
    }

    private async Task FlushLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(PushIntervalMs, ct);

            List<TagValue>? batch = null;
            lock (_batchLock)
            {
                if (_pendingBatch.Count > 0)
                    batch = ExtractBatch();
            }

            if (batch != null)
                await PushBatchAsync(batch);
        }
    }

    private async Task FlushPendingAsync()
    {
        List<TagValue>? batch;
        lock (_batchLock)
        {
            if (_pendingBatch.Count == 0) return;
            batch = ExtractBatch();
        }
        await PushBatchAsync(batch!);
    }

    private List<TagValue> ExtractBatch()
    {
        var batch = _pendingBatch;
        _pendingBatch = new List<TagValue>();
        _lastPushTime = DateTime.UtcNow;
        return batch;
    }

    private async Task PushBatchAsync(List<TagValue> batch)
    {
        try
        {
            // 按设备分组推送，这样外部客户端可以通过 Group 过滤
            var byDevice = batch
                .GroupBy(tv => tv.TagId.Contains('.') ? tv.TagId[..tv.TagId.IndexOf('.')] : "")
                .Where(g => !string.IsNullOrEmpty(g.Key));

            foreach (var group in byDevice)
            {
                var payload = group.Select(tv => new
                {
                    tv.TagId,
                    Value = tv.Value?.ToString(),
                    ValueType = tv.Value?.GetType().Name ?? "null",
                    Quality = tv.Quality.ToString(),
                    Timestamp = tv.Timestamp.ToString("O")
                }).ToList();

                // 推送到设备组（已订阅该设备的客户端）
                await _hubContext.Clients
                    .Group($"device_{group.Key}")
                    .SendAsync("TagValueChanged", group.Key, payload);

                // 同时广播到所有连接
                await _hubContext.Clients.All
                    .SendAsync("DeviceDataUpdate", group.Key, payload);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "数据推送异常");
        }
    }

    public override Task StopAsync(CancellationToken ct)
    {
        _store.ValuesUpdated -= OnValuesUpdated;
        _logger.LogInformation("数据推送服务停止");
        return base.StopAsync(ct);
    }
}