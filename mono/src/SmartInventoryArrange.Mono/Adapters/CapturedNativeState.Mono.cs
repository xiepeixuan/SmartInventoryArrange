using System.Runtime.ExceptionServices;
using System.Threading;
using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
using SmartInventoryArrange.Migration.Compatibility;
namespace SmartInventoryArrange;

// Factory values stay lazy, including failures. Most final-guard copies are
// compared and dropped without materializing; there is no Lazy/delegate object
// per native read. Thread-safe publication matches ExecutionAndPublication.
internal struct DetachedOnce<T> where T:class
{
    private T? _value;
    private ExceptionDispatchInfo? _failure;
    private bool _building;
    internal bool IsValueCreated=>Volatile.Read(ref _value)!=null;
    internal T Get<TSource>(TSource source,Func<TSource,T> build) where TSource:class
    {
        var value=Volatile.Read(ref _value);
        if(value!=null)return value;
        lock(source)
        {
            if(_value!=null)return _value;
            _failure?.Throw();
            if(_building)throw new InvalidOperationException("ValueFactory attempted to access the Value property of this instance.");
            _building=true;
            try
            {
                value=build(source);
                Volatile.Write(ref _value,value);
                return value;
            }
            catch(Exception ex){_failure=ExceptionDispatchInfo.Capture(ex);throw;}
            finally{_building=false;}
        }
    }
}

// Copied scalar/string values only. No GameItem, TagState, ItemFeature, native
// condition, native collection, getter or callback is retained by these DTOs.
internal sealed record CapturedCondition(string? Identifier,string? Category,int CustomValue,int CompareValue,string? Display)
{
    internal object Payload()=>new{identifier=Identifier,category=Category,customValue=CustomValue,compareValue=CompareValue,display=Display};
}
internal sealed record CapturedFeature(string Category,string? Id,bool Disabled,int Kind,bool UseCondition,bool IsExposable,bool Discovered,bool Exposed,CapturedCondition? Real,CapturedCondition? Fake)
{
    internal string Row()=>GameJson.Serialize(new{category=Category,id=Id,disabled=Disabled,kind=Kind,useCondition=UseCondition,isExposable=IsExposable,discovered=Discovered,exposed=Exposed,real=Real?.Payload(),fake=Fake?.Payload()});
}
internal sealed class CapturedOrder
{
    private readonly InstanceOrderInfo _value;
    private readonly CapturedFeature[] _features;
    private DetachedOnce<InstanceOrderInfo> _materialized;
    internal CapturedOrder(InstanceOrderInfo value,CapturedFeature[] features)
    {_value=value;_features=features;}
    internal InstanceOrderInfo Materialize()=>_materialized.Get(this,static self=>self.Build());
    private InstanceOrderInfo Build()=>_value with{FeatureIntegrity=FingerprintHashCompat.UpperHex(FingerprintHashCompat.Sha256(GameJson.SerializeToUtf8Bytes(_features.Select(f=>f.Row()).OrderBy(x=>x,StringComparer.Ordinal))))};
    internal bool IsMaterialized=>_materialized.IsValueCreated;
    // Record equality is exact for integral/string fields. Preserve signed zero
    // for every floating value as well, matching the legacy serializer's bytes.
    private static long? Bits(double? value)=>value.HasValue?BitConverter.DoubleToInt64Bits(value.Value):null;
    private bool SameOrderValues(CapturedOrder other)=>_value==other._value&&Bits(_value.Purity)==Bits(other._value.Purity)&&
        Bits(_value.ChemicalContamination)==Bits(other._value.ChemicalContamination)&&Bits(_value.PhysicalContamination)==Bits(other._value.PhysicalContamination);
    internal bool SameValues(CapturedOrder other)=>SameOrderValues(other)&&_features.SequenceEqual(other._features);
    // The caller has already proved the full native feature list delta. This
    // also requires every other value in the existing guard to remain exact.
    internal bool SameWithoutAddedMarkup(CapturedOrder more,string identifier)
    {
        if(!SameOrderValues(more)||more._features.Length!=_features.Length+1)return false;
        int next=0;
        bool skipped=false;
        foreach(var feature in more._features)
        {
            if(!skipped&&feature.Id==identifier&&feature.Category=="contrabandMarkUp"&&feature.Kind==2)
            {skipped=true;continue;}
            if(next==_features.Length||_features[next++]!=feature)return false;
        }
        return skipped&&next==_features.Length;
    }
}
internal sealed class CapturedNativeState
{
    internal string Prefix {get;}
    private readonly CapturedOrder _order;
    private readonly StateTag[] _tags;
    internal ReadOnlySpan<StateTag> Tags=>_tags;
    private DetachedOnce<ItemStateSnapshot> _snapshot;
    // The enumerable overload retains copy ownership for other callers.
    internal CapturedNativeState(string prefix,CapturedOrder order,IEnumerable<StateTag> tags):this(prefix,order,tags.ToArray()){}
    internal CapturedNativeState(string prefix,CapturedOrder order,StateTag[] tags)
    {Prefix=prefix;_order=order;_tags=tags;}
    internal ItemStateSnapshot Snapshot=>_snapshot.Get(this,static self=>new ItemStateSnapshot(self.Prefix,GameJson.Serialize(self._order.Materialize()),self._tags));
    // Already covered by the full native state fingerprint; no extra game read.
    internal string? ModuleType=>_tags.FirstOrDefault(t=>t.Key=="MODULE_TYPE"&&!t.Missing&&t.Enabled)?.Text;
    internal bool IsMaterialized=>_snapshot.IsValueCreated||_order.IsMaterialized;
    internal bool SameContent(CapturedNativeState other)=>_order.SameValues(other._order)&&_tags.SequenceEqual(other._tags);
    internal bool SameWithoutAddedMarkup(CapturedNativeState more,string identifier)
        =>_tags.AsSpan().SequenceEqual(more._tags)&&_order.SameWithoutAddedMarkup(more._order,identifier);
    internal bool SameValues(CapturedNativeState other)
    {
        if(ReferenceEquals(this,other))return true;
        if(Prefix==other.Prefix&&_order.SameValues(other._order)&&_tags.SequenceEqual(other._tags))return true;
        // Changes in irrelevant source order must not cause new rejections.
        // A raw mismatch falls back to the exact pre-existing fingerprint.
        return Snapshot.Fingerprint==other.Snapshot.Fingerprint;
    }
}
internal sealed class NativeStateReuse
{
    private readonly Dictionary<IntPtr,CapturedNativeState> _previous;
    internal NativeStateReuse(IDictionary<IntPtr,CapturedNativeState> captured)=>_previous=new(captured);
    internal int Count=>_previous.Count;
    internal CapturedNativeState Reuse(IntPtr instance,CapturedNativeState fresh)
    {
        if(!_previous.TryGetValue(instance,out var old))return fresh;
        if(old.SameValues(fresh))return old;
        _previous[instance]=fresh;return fresh;
    }
}
