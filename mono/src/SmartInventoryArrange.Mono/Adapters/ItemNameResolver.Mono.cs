using System.Globalization;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SmartInventoryArrange;

// Names are presentation data only. No factory, movement, state write or rule revision.
internal static class ItemNameResolver
{
    private sealed class Expression
    {
        public string Kind="",Table="",Key="";
        public object? Value=null;
        public string? Fallback=null;
        public Expression[] Parts=Array.Empty<Expression>();
    }
    private sealed class Catalog
    {
        public Dictionary<string,Expression> Sources=new(StringComparer.Ordinal);
        public string[] RegisteredIds=Array.Empty<string>();
        // Audited spellings are recognition-only, never display fallbacks. They
        // distinguish stale vanilla instance strings from real mod overrides.
        public Dictionary<string,HashSet<string>> NativeSpellings=new(StringComparer.Ordinal);
    }
    private static readonly Catalog Sources=ReadSources();
    private static readonly Dictionary<string,string> Names=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,HashSet<string>> Aliases=new(StringComparer.Ordinal);
    private sealed class Observation
    {
        internal readonly WeakReference<GameItem> Item;
        internal string? Locale;
        internal string Value;
        internal Observation(GameItem item,string? locale,string value){Item=new(item);Locale=locale;Value=value;}
    }
    private static readonly Dictionary<string,Observation> Live=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,Func<bool>> Tables=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,int> MissFrame=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,(int Frame,string Name)> Dynamic=new(StringComparer.Ordinal);
    private static readonly HashSet<string> Errors=new(StringComparer.Ordinal);
    private static string? _locale;
    internal static int RegistryReads {get;private set;}
    private static Catalog ReadSources()
    {
        using var stream=typeof(ItemNameResolver).Assembly.GetManifestResourceStream("SmartInventoryArrange.ItemNameSources.json");
        if(stream==null)throw new InvalidOperationException("Missing verified item name sources.");
        using var reader=new System.IO.StreamReader(stream);
        return JsonConvert.DeserializeObject<Catalog>(reader.ReadToEnd())??throw new InvalidOperationException("Invalid item name sources.");
    }
    internal static void Reset()
    {
        _locale=null;Names.Clear();Aliases.Clear();Tables.Clear();Live.Clear();MissFrame.Clear();Dynamic.Clear();Errors.Clear();
    }
    private static bool LanguageReady()
    {
        var locale=GameLanguage.LocaleCode;
        if(locale==null)return false;
        if(!string.Equals(_locale,locale,StringComparison.Ordinal))
        {
            _locale=locale;Names.Clear();Aliases.Clear();Tables.Clear();MissFrame.Clear();Dynamic.Clear();Errors.Clear();
        }
        return true;
    }
    internal static void Invalidate(string id){Names.Remove(id);MissFrame.Remove(id);Dynamic.Remove(id);Errors.Remove(id);}
    internal static void Observe(GameItem item,string actualName)
    {
        // Re-observing the same unchanged instance is not evidence of retranslation.
        if(!Live.TryGetValue(item.identifier,out var prior)||!prior.Item.TryGetTarget(out var previous)||
           !ReferenceEquals(item,previous)||prior.Value!=actualName)
            Live[item.identifier]=new(item,GameLanguage.LocaleCode,actualName);
        Dynamic.Remove(item.identifier);
        if(LanguageReady()&&Live[item.identifier].Locale==_locale)AddAlias(item.identifier,actualName);
    }
    private static void AddAlias(string id,string actualName)
    {
        if(!string.IsNullOrWhiteSpace(actualName)&&actualName!=id&&actualName!="UNKNOWN_ITEM"&&
           (!Sources.NativeSpellings.TryGetValue(id,out var originals)||!originals.Contains(actualName)))
        {
            if(!Aliases.TryGetValue(id,out var names))Aliases[id]=names=new(StringComparer.Ordinal);
            names.Add(actualName);
        }
    }
    private static (string? Value,bool Current) ReadLive(string id)
    {
        if(!Live.TryGetValue(id,out var observation)||!observation.Item.TryGetTarget(out var item))return (null,false);
        string? value=DynamicName(id,()=>item.GetDisplayName(false));
        if(string.IsNullOrWhiteSpace(value)||value==id||value=="UNKNOWN_ITEM")return (null,false);
        if(value!=observation.Value){observation.Value=value;observation.Locale=_locale;AddAlias(id,value);}
        return (value,observation.Locale==_locale);
    }
    internal static void RefreshCatalog()
    {
        NativeIdentity.AssertMainThread();
        foreach(string id in Sources.RegisteredIds)Add(id);
        // This public API enumerates registered keys only. It never invokes a factory.
        try
        {
            RegistryReads++;
            foreach(string id in DirectoryMaster.GetIdentifierList<GameItem>(null))Add(id);
        }
        catch(Exception ex){LogOnce("registry",ex);}
    }
    private static void Add(string id)
    {
        // A registry key alone cannot prove shape/ownership. Keep known save-host
        // candidates out of the UI until real observation applies the existing zero-shape guard.
        if(id=="expanded_storage_save_bag"||id.StartsWith("expanded_storage_save_bag_",StringComparison.Ordinal))return;
        if(!string.IsNullOrWhiteSpace(id)&&!FixedRules.Items.ContainsKey(id))
            FixedRules.Items[id]=new FixedRules.Item{Id=id,MetadataKnown=false};
    }
    internal static string SearchName(FixedRules.Item item)
    {
        string name=Name(item);
        return Aliases.TryGetValue(item.Id,out var aliases)?name+" "+string.Join(" ",aliases):name;
    }
    private static string Pending(string id)=>FixedRules.L("名称待获取","Name pending","Название ещё не получено")+" ["+id+"]";
    internal static string Name(FixedRules.Item item)
    {
        if(!LanguageReady())return Pending(item.Id);
        if(ItemNameCompatibility.Providers.TryGetValue(item.Id,out var provider))
        {
            string? provided=DynamicName(item.Id,provider);
            if(provided!=null)return provided;
        }
        var actual=ReadLive(item.Id);
        if(actual.Value!=null&&Sources.Sources.ContainsKey(item.Id)&&
           (!Sources.NativeSpellings.TryGetValue(item.Id,out var originals)||!originals.Contains(actual.Value)))
            return actual.Current?actual.Value:Pending(item.Id);
        if(Names.TryGetValue(item.Id,out var name))return name;
        if(Sources.Sources.TryGetValue(item.Id,out var source))
        {
            if(!MissFrame.TryGetValue(item.Id,out int frame)||frame!=Time.frameCount)
            {
                MissFrame[item.Id]=Time.frameCount;
                try
                {
                    var value=Evaluate(source,0);
                    if(value is string text&&!string.IsNullOrWhiteSpace(text))return Names[item.Id]=text;
                }
                catch(Exception ex){LogOnce(item.Id,ex);}
            }
            // A verified source that is loading must not fall back to an old-language instance.
            return Pending(item.Id);
        }
        return actual.Current&&actual.Value!=null?actual.Value:Pending(item.Id);
    }
    private static string? DynamicName(string id,Func<string> read)
    {
        if(Dynamic.TryGetValue(id,out var cached)&&cached.Frame==Time.frameCount)return cached.Name.Length==0?null:cached.Name;
        string? name=null;
        try{name=read();}
        catch(Exception ex){LogOnce(id,ex);}
        Dynamic[id]=(Time.frameCount,name??"");
        return string.IsNullOrWhiteSpace(name)?null:name;
    }
    private static bool TableReady(string table)
    {
        if(!LocalizationSettings.HasSettings)return false;
        if(!Tables.TryGetValue(table,out var ready))
        {
            var operation=LocalizationSettings.StringDatabase.GetTableAsync(table,null);
            ready=()=>operation.IsValid()&&operation.IsDone&&operation.Status==AsyncOperationStatus.Succeeded;
            Tables[table]=ready;
        }
        return ready();
    }
    private static object? Evaluate(Expression source,int depth)
    {
        if(depth>12)throw new InvalidOperationException("Name expression too deep.");
        if(source.Kind=="literal")return source.Value;
        var parts=new object[source.Parts.Length];
        for(int n=0;n<parts.Length;n++)
        {
            var part=Evaluate(source.Parts[n],depth+1);
            if(part==null)return null;
            parts[n]=part;
        }
        if(source.Kind=="localized")
        {
            if(!TableReady(source.Table))return null;
            // The table/key (and any native fallback) come from audited factory IL, never an ID convention.
            string value=source.Fallback!=null?LocHelper.GetLocalizedOrDefault(source.Table,source.Key,source.Fallback,parts):
                source.Table switch
                {
                    "Item"=>LocHelper.GetLocalizedItem(source.Key,parts),
                    "Mechanic"=>LocHelper.GetLocalizedMechanic(source.Key,parts),
                    "UI"=>LocHelper.GetLocalizedUI(source.Key,parts),
                    "MainMenu"=>LocHelper.GetLocalizedMainMenu(source.Key,parts),
                    "PerkTable"=>LocHelper.GetLocalizedPerkTable(source.Key,parts),
                    _=>""
                };
            return string.IsNullOrWhiteSpace(value)?null:value;
        }
        if(source.Kind=="concat")return string.Concat(parts.Select(p=>Convert.ToString(p,CultureInfo.CurrentCulture)));
        if(source.Kind=="format"&&parts.Length>0&&parts[0] is string format)
            return string.Format(CultureInfo.CurrentCulture,format,parts.Skip(1).ToArray());
        return null;
    }
    private static void LogOnce(string id,Exception ex)
    {
        if(Errors.Add(id))MonoLog.Warning("SIA_ITEM_NAME: "+id+" "+ex.GetType().Name+"; name unresolved, arrangement unaffected.");
    }
}

// Optional interop for mods with custom localization/dynamic type names, including
// mods that replace a vanilla ID. Return the same non-nickname name shown by that mod.
public static class ItemNameCompatibility
{
    internal static readonly Dictionary<string,Func<string>> Providers=new(StringComparer.Ordinal);
    public static void Register(string itemId,Func<string> currentName)
    {
        NativeIdentity.AssertMainThread();
        if(string.IsNullOrWhiteSpace(itemId))throw new ArgumentException("Item ID required.",nameof(itemId));
        if(currentName==null)throw new ArgumentNullException(nameof(currentName));
        Providers[itemId]=currentName;ItemNameResolver.Invalidate(itemId);
        if(!FixedRules.Items.ContainsKey(itemId))FixedRules.Items[itemId]=new FixedRules.Item{Id=itemId,MetadataKnown=false};
    }
    public static void Unregister(string itemId)
    {
        NativeIdentity.AssertMainThread();Providers.Remove(itemId);ItemNameResolver.Invalidate(itemId);
    }
}
