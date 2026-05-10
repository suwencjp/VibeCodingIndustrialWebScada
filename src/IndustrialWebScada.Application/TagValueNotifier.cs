using IndustrialWebScada.Core.Models;
using System.Collections.Concurrent;

namespace IndustrialWebScada.Application;

/// <summary>
/// 实时数据推送通知器 — 桥接 TagValueStore 的数据变化事件到 Blazor 组件。
/// 内置 100ms 批量防抖：多次 Update 合并为一次回调触发，减少 StateHasChanged 调用频率。
/// </summary>
public sealed class TagValueNotifier : IDisposable
{
    private readonly TagValueStore _store;
    private readonly ConcurrentDictionary<string, Action> _callbacks = new();

    private readonly object _batchLock = new();
    private readonly HashSet<string> _changedTagIds = new();
    private DateTime _lastFlush = DateTime.MinValue;
    private const int DebounceMs = 100;
    private Timer? _flushTimer;

    public TagValueNotifier(TagValueStore store)
    {
        _store = store;
        _store.ValuesUpdated += OnValuesUpdated;
    }

    /// <summary>
    /// 注册数据变化回调，key 为组件唯一标识。
    /// 回调无参数 — 组件直接从 TagValueStore/PumpStationService 读最新快照。
    /// </summary>
    public void Subscribe(string key, Action callback)
    {
        _callbacks[key] = callback;
    }

    /// <summary>
    /// 取消注册
    /// </summary>
    public void Unsubscribe(string key)
    {
        _callbacks.TryRemove(key, out _);
    }

    /// <summary>
    /// 获取当前快照（用于组件初始化时获取全量数据）
    /// </summary>
    public IReadOnlyDictionary<string, TagValue> GetAll() => _store.GetAll();

    /// <summary>
    /// 获取指定标签值
    /// </summary>
    public TagValue? Get(string tagId) => _store.Get(tagId);

    private void OnValuesUpdated(object? sender, IReadOnlyList<TagValue> changed)
    {
        lock (_batchLock)
        {
            foreach (var tv in changed)
                _changedTagIds.Add(tv.TagId);

            // 距上次推送 >= DebounceMs 则立即触发，否则等定时器
            if ((DateTime.UtcNow - _lastFlush).TotalMilliseconds >= DebounceMs)
            {
                ScheduleFlush(0);
            }
            else if (_flushTimer == null)
            {
                ScheduleFlush(DebounceMs);
            }
        }
    }

    private void ScheduleFlush(int delayMs)
    {
        _flushTimer?.Dispose();
        _flushTimer = new Timer(_ => FlushPending(), null, delayMs, Timeout.Infinite);
    }

    private void FlushPending()
    {
        bool hasChanges;
        lock (_batchLock)
        {
            hasChanges = _changedTagIds.Count > 0;
            _changedTagIds.Clear();
            _lastFlush = DateTime.UtcNow;
            _flushTimer = null;
        }

        if (!hasChanges) return;

        foreach (var callback in _callbacks.Values)
        {
            try
            {
                callback();
            }
            catch
            {
                // 忽略单个组件的回调异常，不影响其他组件
            }
        }
    }

    public void Dispose()
    {
        _store.ValuesUpdated -= OnValuesUpdated;
        _flushTimer?.Dispose();
        _callbacks.Clear();
    }
}