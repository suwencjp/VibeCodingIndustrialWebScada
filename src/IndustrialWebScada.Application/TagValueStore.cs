using IndustrialWebScada.Core.Models;
using System.Collections.Concurrent;

namespace IndustrialWebScada.Application;

public class TagValueStore
{
    private readonly ConcurrentDictionary<string, TagValue> _values = new();
    private readonly object _lock = new();
    private readonly Dictionary<string, List<TagPoint>> _deviceTags = new();

    public event EventHandler<IReadOnlyList<TagValue>>? ValuesUpdated;

    public void Initialize(IEnumerable<Device> devices)
    {
        lock (_lock)
        {
            _deviceTags.Clear();
            foreach (var device in devices)
            {
                _deviceTags[device.DeviceId] = device.Tags.ToList();
                foreach (var tag in device.Tags)
                {
                    _values.TryAdd(tag.TagId, new TagValue
                    {
                        TagId = tag.TagId,
                        Value = 0,
                        Quality = QualityCode.Bad,
                        Timestamp = DateTime.UtcNow
                    });
                }
            }
        }
    }

    public void Update(IReadOnlyList<TagValue> newValues)
    {
        var changed = new List<TagValue>();
        foreach (var tv in newValues)
        {
            _values.AddOrUpdate(tv.TagId, tv, (_, _) => tv);
            changed.Add(tv);
        }
        ValuesUpdated?.Invoke(this, changed);
    }

    public TagValue? Get(string tagId)
        => _values.TryGetValue(tagId, out var v) ? v.Clone() : null;

    public IReadOnlyDictionary<string, TagValue> GetAll()
        => new Dictionary<string, TagValue>(_values);

    public IReadOnlyList<TagPoint> GetDeviceTags(string deviceId)
        => _deviceTags.TryGetValue(deviceId, out var tags) ? tags : Array.Empty<TagPoint>();
}