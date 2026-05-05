using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Core.Events;

public class TagChangedEventArgs : EventArgs
{
    public IReadOnlyList<TagValue> ChangedTags { get; }

    public TagChangedEventArgs(IReadOnlyList<TagValue> changedTags)
    {
        ChangedTags = changedTags;
    }
}