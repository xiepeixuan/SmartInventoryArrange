using System.Globalization;
using System.Text;
using SmartInventoryArrange.Migration.Compatibility;

namespace SmartInventoryArrange.Core;

internal enum InsertFailureScope { Open, SpecifiedTab, ContainerIcon, StorageFacility }

internal readonly record struct InsertFailureKey(string Route,string Content);

// Main-thread owned in the adapter. Keys contain only digests, no Unity
// reference, saved inventory, layout, transfer or undo action.
internal sealed class InsertFailureFifo
{
    internal const int Capacity=32;
    private readonly Queue<InsertFailureKey> _queue=new(Capacity);
    private readonly HashSet<InsertFailureKey> _entries=new();
    internal int Count=>_entries.Count;
    internal bool HasRoute(string route)=>_queue.Any(key=>key.Route==route);
    internal bool Contains(InsertFailureKey key)=>_entries.Contains(key);
    internal void RememberNoLayout(InsertFailureKey key)
    {
        if(!_entries.Add(key))return;
        _queue.Enqueue(key);
        if(_queue.Count>Capacity)_entries.Remove(_queue.Dequeue());
    }
    internal void Clear(){_entries.Clear();_queue.Clear();}
}

internal sealed class InsertFailureFingerprint
{
    internal const string AlgorithmVersion="3.17.67/make-room-1";
    private readonly StringBuilder _s=new();
    internal void Add(string text){Add(text.Length);_s.Append(text);}
    internal void Add(long value)=>_s.Append(value.ToString(CultureInfo.InvariantCulture)).Append(':');
    internal void Add(bool value)=>Add(value?1:0);
    internal void AddStrings(IEnumerable<string> values)
    {
        foreach(var value in values){_s.Append('+');Add(value);}
        _s.Append('-');
    }
    internal string Finish()=>FingerprintHashCompat.UpperHex(FingerprintHashCompat.Sha256(Encoding.UTF8.GetBytes(_s.ToString())));
    internal static string Route(InsertFailureScope scope,bool keep,bool orientation,int rules,Cell? anchor,
        IEnumerable<string> targets,IReadOnlyList<string> incoming,string version=AlgorithmVersion)
    {
        var key=new InsertFailureFingerprint();
        key.Add(version);key.Add((int)scope);key.Add(keep);key.Add(orientation);key.Add(rules);
        key.Add(anchor.HasValue);
        if(anchor.HasValue){key.Add(anchor.Value.X);key.Add(anchor.Value.Y);}
        key.AddStrings(targets);
        key.AddStrings(incoming.OrderBy(x=>x,StringComparer.Ordinal)); // multiplicity matters
        // The local planner also uses original drag order in a tie. Treat a
        // reorder as a miss rather than making the solver canonicalize it.
        key.AddStrings(incoming);
        return key.Finish();
    }
}
