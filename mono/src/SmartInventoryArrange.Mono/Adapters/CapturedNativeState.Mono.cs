using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
using SmartInventoryArrange.Migration.Compatibility;
namespace SmartInventoryArrange;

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
    private readonly Lazy<InstanceOrderInfo> _materialized;
    internal CapturedOrder(InstanceOrderInfo value,IEnumerable<CapturedFeature> features)
    {
        _value=value;_features=features.ToArray();
        _materialized=new(()=>_value with{FeatureIntegrity=FingerprintHashCompat.UpperHex(FingerprintHashCompat.Sha256(GameJson.SerializeToUtf8Bytes(_features.Select(f=>f.Row()).OrderBy(x=>x,StringComparer.Ordinal))))});
    }
    internal InstanceOrderInfo Materialize()=>_materialized.Value;
    internal bool IsMaterialized=>_materialized.IsValueCreated;
    // Record equality is exact for integral/string fields. Preserve signed zero
    // for every floating value as well, matching the legacy serializer's bytes.
    private static long? Bits(double? value)=>value.HasValue?BitConverter.DoubleToInt64Bits(value.Value):null;
    internal bool SameValues(CapturedOrder other)=>_value==other._value&&Bits(_value.Purity)==Bits(other._value.Purity)&&
        Bits(_value.ChemicalContamination)==Bits(other._value.ChemicalContamination)&&Bits(_value.PhysicalContamination)==Bits(other._value.PhysicalContamination)&&_features.SequenceEqual(other._features);
}
internal sealed class CapturedNativeState
{
    internal string Prefix {get;}
    private readonly CapturedOrder _order;
    private readonly StateTag[] _tags;
    private readonly Lazy<ItemStateSnapshot> _snapshot;
    internal CapturedNativeState(string prefix,CapturedOrder order,IEnumerable<StateTag> tags)
    {
        Prefix=prefix;_order=order;_tags=tags.ToArray();
        _snapshot=new(()=>new ItemStateSnapshot(Prefix,GameJson.Serialize(_order.Materialize()),_tags));
    }
    internal ItemStateSnapshot Snapshot=>_snapshot.Value;
    // Already covered by the full native state fingerprint; no extra game read.
    internal string? ModuleType=>_tags.FirstOrDefault(t=>t.Key=="MODULE_TYPE"&&!t.Missing&&t.Enabled)?.Text;
    internal bool IsMaterialized=>_snapshot.IsValueCreated||_order.IsMaterialized;
    internal bool SameContent(CapturedNativeState other)=>_order.SameValues(other._order)&&_tags.SequenceEqual(other._tags);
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
