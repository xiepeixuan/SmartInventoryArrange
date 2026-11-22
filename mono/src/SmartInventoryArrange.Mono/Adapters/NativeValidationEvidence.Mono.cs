using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
namespace SmartInventoryArrange;

// One immutable input observation serves both complete category and direction
// predicates. All native direction builders and MayRemove reads still happen.
internal sealed class CapturedInputContext
{
    private readonly string[] _categories;
    private readonly bool _mayRemove;
    private readonly (int Orientation,string Mask)[]? _orientations;
    private readonly IReadOnlyList<Orientation>? _scanned;
    internal CapturedInputContext(IEnumerable<string> categories,bool mayRemove,IEnumerable<(int,string)> orientations)
    {_categories=categories.ToArray();_mayRemove=mayRemove;_orientations=orientations.ToArray();}
    private CapturedInputContext(string[] categories,bool mayRemove,IReadOnlyList<Orientation> scanned)
    {_categories=categories;_mayRemove=mayRemove;_scanned=scanned;}
    internal static CapturedInputContext FromOwned(string[] categories,bool mayRemove,IReadOnlyList<Orientation> scanned)
        =>new(categories,mayRemove,scanned);
    private int PoseCount=>_orientations?.Length??_scanned!.Count;
    private (int Orientation,string Mask) Pose(int index)
    {
        if(_orientations!=null)return _orientations[index];
        var value=_scanned![index];return (value.GameOrientation,value.Mask.Signature);
    }
    internal bool SameValues(CapturedInputContext other)
    {
        if(_mayRemove!=other._mayRemove||!_categories.SequenceEqual(other._categories,StringComparer.Ordinal)||PoseCount!=other.PoseCount)return false;
        if(_scanned!=null&&ReferenceEquals(_scanned,other._scanned))return true;
        for(int i=0;i<PoseCount;i++)if(Pose(i)!=other.Pose(i))return false;
        return true;
    }
    internal string LegacyJson()=>GameJson.Serialize(new{categories=_categories,mayRemove=_mayRemove,
        orientations=Enumerable.Range(0,PoseCount).Select(i=>Pose(i)).Select(x=>new{GameOrientation=x.Orientation,mask=x.Mask})});
}

// A compiled, transaction-local comparison plan. It shares one FRESH boundary
// observation across geometric/member/parent/movement predicates, never across
// native callbacks. It neither caches permission to commit nor trusts a hash.
internal sealed class NativeValidationEvidence
{
    private readonly InventoryObservation _expected;
    private readonly Dictionary<IntPtr,(SnapshotItem Item,int Index)> _byPointer;
    private readonly int[] _seen;
    private int _generation;
    internal NativeValidationEvidence(InventoryObservation expected)
    {
        _expected=expected;_byPointer=new();int index=0;
        foreach(var item in expected.Items)_byPointer.Add(item.Pointer,(item,index++));
        _seen=new int[index];
    }
    internal SnapshotItem? Find(IntPtr pointer)=>_byPointer.TryGetValue(pointer,out var value)?value.Item:null;
    internal void AssertSame(InventoryObservation actual,string stage,bool allowMovedPoses=false)
    {
        if(_generation==int.MaxValue){Array.Clear(_seen,0,_seen.Length);_generation=0;}
        int generation=++_generation;
        bool same=_expected.Pointer!=0&&actual.Pointer==_expected.Pointer&&actual.Geometry==_expected.Geometry&&actual.Items.Count==_seen.Length;
        if(same)foreach(var now in actual.Items)
        {
            if(now.Pointer==0||!_byPointer.TryGetValue(now.Pointer,out var entry)||_seen[entry.Index]==generation){same=false;break;}
            _seen[entry.Index]=generation;var old=entry.Item;
            if(old.StableId!=now.StableId||old.Movable!=now.Movable||old.ParentPointer!=now.ParentPointer||
                (old.Movable&&!SnapshotConsistency.SameNativeObject(old.ParentPointer,_expected.Pointer))||old.State!=now.State||
                (!(allowMovedPoses&&old.Movable)&&old.Pose!=now.Pose)||old.Pose==null)
            {same=false;break;}
        }
        if(same)return;
        // Keep the original complete field diagnostics on the uncommon failure
        // path, including the exact existing movable-pose normalization policy.
        var normalized=actual;
        if(allowMovedPoses)normalized=actual with{Items=Array.AsReadOnly(actual.Items.Select(s=>_byPointer.TryGetValue(s.Pointer,out var entry)&&entry.Item.Movable?s with{Pose=entry.Item.Pose}:s).ToArray())};
        SnapshotConsistency.AssertSame(_expected,normalized,stage);
        throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; invalid observation.");
    }
}
