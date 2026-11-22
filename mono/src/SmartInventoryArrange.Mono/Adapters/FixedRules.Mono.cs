using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace SmartInventoryArrange;

// Configuration and main-thread metadata only. No item factories, layout search or
// native movement takes place here. Unspecified items follow selected categories.
internal static class FixedRules
{
    internal sealed class Item
    {
        public string Id="",Name="";
        public string[] Types=Array.Empty<string>();
        public bool Window;
        internal bool MetadataKnown=true;
        internal bool SystemProtected=>SystemId(Id)||SystemHost;
        internal bool SystemHost;
        internal bool Legacy=>Window||Id=="powerblock"||Types.Contains("ENERGY_CELL");
    }
    internal static readonly string[] PresetItems={"backpack_large","backpack_medium","backpack_small","fanny_pack","satchel"};
    internal static bool SystemId(string id)=>id is "back_inv_save_bag" or "hidden_save_bag" or "save_bag" or "showcase_save_bag" or "sold_save_bag";
    internal static readonly string[] DefaultTypes={"STORAGE","MACHINE","ENERGY_CELL"};
    internal static readonly Dictionary<string,Item> Items=new(StringComparer.Ordinal);
    internal static readonly HashSet<string> Categories=new(StringComparer.Ordinal);
    internal static readonly Dictionary<string,bool> Overrides=new(StringComparer.Ordinal);
    private static readonly HashSet<string> Seeded=new(StringComparer.Ordinal),Touched=new(StringComparer.Ordinal);
    private static ConfigEntry<string>? _entry;
    private static ModConfig? _config;
    private static bool _readOnly;
    private static readonly Dictionary<string,string> _typeNames=new();
    private static string? _language;
    private static void LanguageCache(){string? stamp=GameLanguage.LocaleCode;if(stamp==_language)return;_language=stamp;_typeNames.Clear();}
    internal static int Revision {get;private set;}
    internal static bool ByCategory(Item item)=>item.Types.Any(Categories.Contains);
    internal static bool Effective(Item item)=>item.SystemProtected||(Overrides.TryGetValue(item.Id,out bool value)?value:ByCategory(item));
    private static Dictionary<string,bool> Defaults()=>PresetItems.ToDictionary(id=>id,_=>true,StringComparer.Ordinal);
    internal static bool Customized=>!Categories.SetEquals(DefaultTypes)||!Same(Overrides,Defaults());
    private static bool Same(Dictionary<string,bool> a,Dictionary<string,bool> b)=>a.Count==b.Count&&a.All(p=>b.TryGetValue(p.Key,out bool v)&&p.Value==v);
    internal static void Initialize(ModConfig config)
    {
        ItemNameResolver.Reset();_typeNames.Clear();Items.Clear();Categories.Clear();Overrides.Clear();Seeded.Clear();Touched.Clear();Revision++;_config=config;_readOnly=false;
        using(var stream=typeof(FixedRules).Assembly.GetManifestResourceStream("SmartInventoryArrange.FixedRuleCatalog.json"))
        if(stream!=null)using(var reader=new System.IO.StreamReader(stream))
            foreach(var item in JsonConvert.DeserializeObject<Item[]>(reader.ReadToEnd())??Array.Empty<Item>())Items[item.Id]=item;
        Categories.UnionWith(DefaultTypes);
        _entry=config.Define("PreserveFixedRules","","Arrangement",()=>GameLanguage.Text("保留原位的物品","Items kept in place"),null,null,false);
        if(string.IsNullOrWhiteSpace(_entry.Value)){SeedDefaults();ItemNameResolver.RefreshCatalog();return;}
        try{Load(_entry.Value);}
        catch(Exception ex)
        {
            // Never overwrite an unreadable profile with defaults on an ordinary
            // unrelated Save. Edits fail closed until the player explicitly resets.
            _readOnly=true;Categories.Clear();Categories.UnionWith(DefaultTypes);Overrides.Clear();Seeded.Clear();Touched.Clear();SeedDefaults();MonoLog.Warning("Fixed rules retained unreadable configuration: "+ex.Message);
        }
        ItemNameResolver.RefreshCatalog();
    }
    private static void SeedDefaults()
    {
        foreach(var p in Defaults())Overrides[p.Key]=p.Value;
        Seeded.UnionWith(Items.Keys);
    }
    internal static void Load(string json)
    {
        var data=JObject.Parse(json);
        if((int?)data["version"] is int version&&version>3)throw new InvalidOperationException("Newer fixed rule schema");
        var cats=data["categories"] as JArray;
        if(cats!=null){Categories.Clear();foreach(var type in cats.Values<string>())if(!string.IsNullOrWhiteSpace(type))Categories.Add(type!);}
        Overrides.Clear();Seeded.Clear();Touched.Clear();
        if(data["overrides"] is JObject values)
        foreach(var p in values.Properties())
        {
            if(p.Value!.Type==JTokenType.Boolean)Overrides[p.Name]=(bool)p.Value;
            else
            {
                string state=(string?)p.Value??"";
                if(state is "AlwaysFixed" or "固定" or "始终固定")Overrides[p.Name]=true;
                else if(state is "AllowMove" or "允许移动" or "可移动")Overrides[p.Name]=false;
                else if(state is not ("FollowType" or "跟随类型"))throw new InvalidOperationException("Unknown item override state");
            }
            Seeded.Add(p.Name);
            if(((int?)data["version"]??1)<2)Touched.Add(p.Name);
        }
        if(data["touched"] is JArray touched)Touched.UnionWith(touched.Values<string>().Where(s=>s!=null)!);
        // Explicit follow-type values must not be re-seeded during migration.
        if(data["seeded"] is JArray seeded)Seeded.UnionWith(seeded.Values<string>().Where(s=>s!=null)!);
        if(((int?)data["version"]??1)<3)
        {
            // Schema 2 tracked explicit player edits separately. Replace only
            // generated defaults; schema 1 entries are all treated as player edits.
            foreach(string id in Overrides.Keys.Where(id=>!Touched.Contains(id)).ToArray())Overrides.Remove(id);
            foreach(string id in PresetItems)if(!Touched.Contains(id))Overrides[id]=true;
        }
        foreach(var item in Items.Values)Seed(item);
    }
    private static void Seed(Item item)
    {
        if(!Seeded.Add(item.Id))return;
        if(PresetItems.Contains(item.Id)&&!Touched.Contains(item.Id)&&!Overrides.ContainsKey(item.Id))Overrides[item.Id]=true;
    }
    internal static void Observe(GameItem item)
    {
        if(_entry==null)return;
        var metadata=new Item {Id=item.identifier,Name=item.GetDisplayName(false),Types=item.itemTypes?.ToArray()??Array.Empty<string>(),Window=item.contentWindow!=null,
            SystemHost=ExpandedStorageHost.Is(item)};
        Items[metadata.Id]=metadata;ItemNameResolver.Observe(item,metadata.Name);Seed(metadata);
    }
    // Match Preserve without observing catalogue names/windows or mutating seed
    // state. Only a preset not yet seeded or explicitly touched can be implicit.
    internal static bool PreserveGeometry(GameItem item)
    {
        string id=item.identifier;
        if(SystemId(id))return true;
        if(_entry==null)return PresetItems.Contains(id)||(item.itemTypes?.Any(DefaultTypes.Contains)??false);
        if(Overrides.TryGetValue(id,out bool explicitlyFixed))return explicitlyFixed;
        return PresetItems.Contains(id)&&!Seeded.Contains(id)&&!Touched.Contains(id)||
            (item.itemTypes?.Any(Categories.Contains)??false);
    }
    internal static bool Preserve(GameItem item,bool hasWindow)
    {
        if(SystemId(item.identifier))return true;
        if(_entry==null)return PresetItems.Contains(item.identifier)||(item.itemTypes?.Any(DefaultTypes.Contains)??false);
        if(!Items.TryGetValue(item.identifier,out var metadata)||!metadata.MetadataKnown||metadata.Window!=hasWindow||!metadata.Types.SequenceEqual(item.itemTypes??new List<string>()))Observe(item);
        // Instance locks are checked by the unchanged capture/validation path;
        // a locked copy in the catalogue must not freeze every copy of its ID.
        return Overrides.TryGetValue(item.identifier,out bool fixedItem)?fixedItem:(item.itemTypes?.Any(Categories.Contains)??false);
    }
    internal static void RefreshCatalog()
    {
        ItemNameResolver.RefreshCatalog();
        foreach(var target in OpenInventories.Snapshot(requireSortable:false))
            foreach(var item in target.Inventory.childItems)if(item!=null)Observe(item);
    }
    internal static void ToggleCategory(string type)
    {
        if(_readOnly)throw new InvalidOperationException("Reset unreadable fixed rules before editing");
        if(!Categories.Remove(type))Categories.Add(type);
        Persist();
    }
    internal static void SetItem(Item item,bool value)
    {
        if(item.SystemProtected)return;
        if(!item.MetadataKnown)throw new InvalidOperationException("Observe native item metadata before editing its rule.");
        if(_readOnly)throw new InvalidOperationException("Reset unreadable fixed rules before editing");
        Seeded.Add(item.Id);Touched.Add(item.Id);
        // An explicit choice remains explicit, even when it matches the category.
        Overrides[item.Id]=value;
        Persist();
    }
    internal static void RemoveItem(Item item)
    {
        if(item.SystemProtected)return;
        if(_readOnly)throw new InvalidOperationException("Reset unreadable fixed rules before editing");
        // Do not re-seed a removed default on observation or the next load.
        Seeded.Add(item.Id);Touched.Add(item.Id);Overrides.Remove(item.Id);Persist();
    }
    internal static void Reset()
    {
        _readOnly=false;Categories.Clear();Categories.UnionWith(DefaultTypes);Overrides.Clear();Seeded.Clear();Touched.Clear();SeedDefaults();Persist();
    }
    private static string Encode()=>JsonConvert.SerializeObject(new {version=3,categories=Categories.OrderBy(s=>s,StringComparer.Ordinal).ToArray(),overrides=Overrides,touched=Touched.OrderBy(s=>s,StringComparer.Ordinal).ToArray(),seeded=Seeded.OrderBy(s=>s,StringComparer.Ordinal).ToArray()});
    internal static void SaveInitial()
    {
        if(_readOnly||_entry==null)return;
        if(!string.IsNullOrWhiteSpace(_entry.Value)&&(int?)JObject.Parse(_entry.Value)["version"]==3)return;
        try{_entry.Set(Encode());_config!.Save();}catch(Exception ex){MonoLog.Warning("Fixed rules initial save: "+ex.Message);}
    }
    private static void Persist()
    {
        // A rule edit invalidates in-flight capture/search before another native
        // commit. Existing snapshot guards and undo validation remain unchanged.
        Revision++;OpenInventoryBatch.Clear();SmartInsertController.Cancel("fixed-rules-changed");FixedPlacementController.Cancel();PostInsertArrange.Clear();SmartArrangeMod.Invalidate();
        _entry!.Set(Encode());
        _config!.Save();
    }
    internal static string TypeName(string type){LanguageCache();if(!_typeNames.TryGetValue(type,out var name))_typeNames[type]=name=TypeHelper.GetTypeDisplayName(type);return name;}
    internal static IEnumerable<string> AvailableTypes=>TypeHelper.ALL_TYPES_LIST.Concat(Items.Values.SelectMany(i=>i.Types)).Concat(Categories).Distinct(StringComparer.Ordinal);
    internal static string Name(Item item)=>ItemNameResolver.Name(item);
    internal static string L(string cn,string en,string ru)=>GameLanguage.Russian?ru:GameLanguage.Chinese?cn:en;
}
