namespace SmartInventoryArrange.Core;

// One inventory transaction owns this cache. It retains only the captured
// instance tokens, never native objects or a process-wide history of snapshots.
internal sealed class SnapshotStateReuse
{
    private readonly Dictionary<IntPtr,ItemStateSnapshot> _previous;
    internal SnapshotStateReuse(IDictionary<IntPtr,ItemStateSnapshot> captured)
        =>_previous=new Dictionary<IntPtr,ItemStateSnapshot>(captured);
    internal int Count=>_previous.Count;

    // The caller MUST first perform the complete fresh native read. Reuse only
    // derived data, after exact equality of every immutable observed field.
    // This is not the validation baseline: failed reads/rebases cannot publish it.
    internal ItemStateSnapshot Reuse(IntPtr instance,ItemStateSnapshot fresh)
    {
        if(!_previous.TryGetValue(instance,out var previous))return fresh;
        if(SameValues(previous,fresh))return previous;
        _previous[instance]=fresh;
        return fresh;
    }
    private static bool SameValues(ItemStateSnapshot a,ItemStateSnapshot b)
    {
        if(!string.Equals(a.Prefix,b.Prefix,StringComparison.Ordinal)||
           !string.Equals(a.OrderJson,b.OrderJson,StringComparison.Ordinal)||a.Tags.Count!=b.Tags.Count)return false;
        for(int i=0;i<a.Tags.Count;i++)if(a.Tags[i]!=b.Tags[i])return false;
        return true;
    }
}
