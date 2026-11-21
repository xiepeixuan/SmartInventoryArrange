using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace SmartInventoryArrange.Core;

/// <summary>Detached final layouts only. One instance belongs to one game session.</summary>
public sealed class FinalLayoutCache
{
    public const int Capacity=32;
    public const string AlgorithmVersion="block-segment-rc/59fa9a0/fifo32-v1";
    private readonly object _gate=new();
    private readonly Dictionary<string,Entry> _values=new(StringComparer.Ordinal);
    private readonly Queue<string> _insertionOrder=new();
    private long _epoch;

    internal sealed record Entry(Placement[] Placements,BlockSegmentChecks.Counts Counts,string Path,string Reason,
        bool Accepted,int Layer,int Candidates,GunUnlockBound.Proof GunBound,string SafetyNetVisualIssue,
        string RankOnlyKey,string? SeedKind,int AttemptedLayer);

    public void Clear()
    {
        lock(_gate){_values.Clear();_insertionOrder.Clear();_epoch++;}
    }
    internal bool TryGet(string key,out long epoch,out Entry value)
    {
        lock(_gate){epoch=_epoch;return _values.TryGetValue(key,out value!);}
    }
    internal static Placement[] Detach(IReadOnlyList<Placement> placements)
    {
        var masks=new Dictionary<ShapeMask,ShapeMask>();
        var copy=new Placement[placements.Count];
        for(int i=0;i<copy.Length;i++)
        {
            var q=placements[i];
            if(!masks.TryGetValue(q.Mask,out var mask))masks.Add(q.Mask,mask=new ShapeMask(q.Mask.Cells));
            copy[i]=q with {Mask=mask};
        }
        return copy;
    }
    internal void Publish(string key,long epoch,BlockSegmentArrangeController.Outcome value)
    {
        if(!value.Applicable)return;
        // No live solve, input pose, game object, or reference result survives.
        var counts=value.Counts with {GroupFill=new ReadOnlyDictionary<string,double>(
            value.Counts.GroupFill.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal))};
        var e=new Entry(Detach(value.Placements),counts,value.Path,value.Reason,value.Accepted,
            value.Layer,value.CandidateCount,value.GunBound,value.SafetyNetVisualIssue,value.RankOnlyKey,
            value.Legacy63SeedKind,value.AttemptedLayer);
        lock(_gate)
        {
            if(_epoch!=epoch||_values.ContainsKey(key))return;
            if(_values.Count==Capacity)_values.Remove(_insertionOrder.Dequeue());
            _values.Add(key,e);_insertionOrder.Enqueue(key);
        }
    }

    /// <summary>Exact equality under length-prefixed canonical serialization, not a hash-only comparison.</summary>
    internal static string Key(LayoutProblem p,bool defaultOrientation,string version=AlgorithmVersion)
    {
        var b=new StringBuilder(256+p.Items.Count*112+p.Usable.Length);
        void N(int n)=>b.Append(n.ToString(CultureInfo.InvariantCulture)).Append(';');
        void S(string s){N(s.Length);b.Append(s);}
        S(version);N(defaultOrientation?1:0);N(p.Width);N(p.Height);
        for(int y=0;y<p.Height;y++)for(int x=0;x<p.Width;x++)b.Append(p.Usable[x,y]?'1':'0');
        N(p.Fixed.Count);
        foreach(var z in p.Fixed.OrderBy(z=>z.StableId,StringComparer.Ordinal))
        {
            S(z.StableId);N(z.X);N(z.Y);N(z.GameOrientation);S(z.Mask.Signature);S(z.Category);N(z.Rotated?1:0);
        }
        N(p.Items.Count);
        foreach(var item in p.Items.OrderBy(z=>z.ItemId,StringComparer.Ordinal).ThenBy(z=>z.StableId,StringComparer.Ordinal))
        {
            S(item.ItemId);S(item.StableId);S(item.PrimaryCategory);N(item.VisualPriority);
            N(item.Categories.Count);
            foreach(string c in item.Categories.OrderBy(c=>c,StringComparer.Ordinal))S(c);
            N(item.Orientations.Count);
            foreach(var o in item.Orientations.OrderBy(o=>o.GameOrientation).ThenBy(o=>o.Mask.Signature,StringComparer.Ordinal))
            {N(o.GameOrientation);S(o.Mask.Signature);N(o.Rotated?1:0);}
        }
        N(p.CategoryOrder.Count);
        foreach(var cat in p.CategoryOrder.OrderBy(z=>z.Key,StringComparer.Ordinal)){S(cat.Key);N(cat.Value);}
        return b.ToString();
    }
}
