using System.Security.Cryptography;
using System.Text;
using JsonSerializer = SmartInventoryArrange.Serialization.GameJson;
using JsonDocument = SmartInventoryArrange.Serialization.ModelJsonDocument;
namespace SmartInventoryArrange.Core;

// Immutable main-thread readings. Only this exact tag's DOUBLE value may be
// rebased, never a missing tag, other payload field, NaN, or semantic change.
public sealed record StateTag(string Key,bool Missing,string? Identifier,bool Enabled,int Int,long Long,int FloatBits,long DoubleBits,bool Bool,string? Text)
{
    public string Row()=>Missing?JsonSerializer.Serialize(new{key=Key,missing=true}):JsonSerializer.Serialize(new{key=Key,identifier=Identifier,valueEnabled=Enabled,valueInt=Int,valueLong=Long,floatBits=FloatBits,doubleBits=DoubleBits,valueBool=Bool,internalValueString=Text});
}
public sealed record ItemStateSnapshot
{
    public string Prefix {get;init;}
    public string OrderJson {get;init;}
    private readonly IReadOnlyList<StateTag> _tags = Array.Empty<StateTag>();
    public IReadOnlyList<StateTag> Tags
    {
        get=>_tags;
        init=>_tags=Array.AsReadOnly(value.ToArray());
    }
    public ItemStateSnapshot(string Prefix,string OrderJson,IReadOnlyList<StateTag> Tags)
    {this.Prefix=Prefix;this.OrderJson=OrderJson;this.Tags=Tags;}
    public void Deconstruct(out string Prefix,out string OrderJson,out IReadOnlyList<StateTag> Tags)
    {Prefix=this.Prefix;OrderJson=this.OrderJson;Tags=this.Tags;}

    // Identity-keyed, weak cache is deliberately OUTSIDE the record's instance
    // fields: record equality, serialization and `with` copies carry no cache.
    // Each fresh native read and each `with` result owns new derived values.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemStateSnapshot,Derived> Cache = new();
    private sealed class Derived
    {
        private readonly ItemStateSnapshot _source;
        private string? _integrity,_fingerprint,_sessionToken;
        internal Derived(ItemStateSnapshot source)=>_source=source;
        internal string Integrity {get{lock(this)return _integrity??=Hash(_source.Tags);}}
        internal string Fingerprint {get{lock(this)return _fingerprint??=_source.Prefix+"|instance-order={\"order\":"+_source.OrderJson+",\"stateIntegrity\":\""+Integrity+"\"}";}}
        internal string SessionToken {get{lock(this)return _sessionToken??=_source.Prefix+"|order="+_source.OrderJson+"|state="+Hash(_source.Tags.Select(t=>TemperatureDriftGuard.Thermal(t)?t with{DoubleBits=0}:t));}}
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemStateSnapshot,Derived>.CreateValueCallback Factory=CreateDerived;
    private Derived Values()=>Cache.GetValue(this,Factory);
    private static Derived CreateDerived(ItemStateSnapshot source)=>new(source);
    public string Integrity=>Values().Integrity;
    public string Fingerprint=>Values().Fingerprint;
    public string SessionToken=>Values().SessionToken;
    private static string Hash(IEnumerable<StateTag> tags)=>SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.UpperHex(SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.Sha256(JsonSerializer.SerializeToUtf8Bytes(tags.Select(t=>t.Row()).OrderBy(x=>x,StringComparer.Ordinal))));
}
public static class TemperatureDriftGuard
{
    public const string TemperatureTag="CONTAINER_TEMP_TAG";
    public static bool Thermal(StateTag t)=>t.Key==TemperatureTag&&!t.Missing&&t.Identifier==TemperatureTag&&double.IsFinite(BitConverter.Int64BitsToDouble(t.DoubleBits));
    public static IReadOnlyList<string> Differences(ItemStateSnapshot before,ItemStateSnapshot after)
    {
        var output=new List<string>();
        void D(string key,string field,object? a,object? b){if(!Equals(a,b))output.Add($"tag={key} field={field} old={a??"null"} new={b??"null"}");}
        D("<item>","identity/stack/state-string",before.Prefix,after.Prefix);D("<item>","ordering/feature-integrity",before.OrderJson,after.OrderJson);
        var old=before.Tags.ToDictionary(t=>t.Key,StringComparer.Ordinal);var now=after.Tags.ToDictionary(t=>t.Key,StringComparer.Ordinal);
        foreach(string key in old.Keys.Union(now.Keys,StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))
        {
            if(!old.TryGetValue(key,out var a)||!now.TryGetValue(key,out var b)){output.Add($"tag={key} field=membership old={old.ContainsKey(key)} new={now.ContainsKey(key)}");continue;}
            D(key,"missing",a.Missing,b.Missing);D(key,"identifier",a.Identifier,b.Identifier);D(key,"valueEnabled",a.Enabled,b.Enabled);D(key,"valueInt",a.Int,b.Int);D(key,"valueLong",a.Long,b.Long);D(key,"valueFloatBits",a.FloatBits,b.FloatBits);
            D(key,"valueDoubleBits",a.DoubleBits,b.DoubleBits);D(key,"valueBool",a.Bool,b.Bool);D(key,"internalValueString",a.Text,b.Text);
        }
        return output.AsReadOnly();
    }
    public static bool IsTemperatureOnly(ItemStateSnapshot before,ItemStateSnapshot after)
    {
        if(before.Prefix!=after.Prefix||before.OrderJson!=after.OrderJson||before.Tags.Count!=after.Tags.Count)return false;
        var current=after.Tags.ToDictionary(t=>t.Key,StringComparer.Ordinal);bool changed=false;
        foreach(var a in before.Tags)
        {
            if(!current.TryGetValue(a.Key,out var b))return false;
            if(a==b)continue;
            if(!Thermal(a)||!Thermal(b)||a with{DoubleBits=b.DoubleBits}!=b)return false;
            changed=true;
        }
        return changed;
    }
}
