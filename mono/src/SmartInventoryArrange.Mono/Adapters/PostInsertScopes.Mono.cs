namespace SmartInventoryArrange;

// UI, defaults, migration and classification all consume these definitions.
// Keep fine-grained leaf identities even when several leaves share one scope.
internal static class PostInsertScopes
{
    internal sealed record Definition(string Key,bool Container,Func<string> Name,bool DefaultOn=true);
    internal sealed record Leaf(string Key,string Scope,Func<GameGridInventory,GameItem?,bool> Matches);
    internal sealed record Match(Definition Definition,string Leaf);
    private static string L(string cn,string en,string ru)=>FixedRules.L(cn,en,ru);
    internal static readonly Definition[] Definitions={
        new("inventory",false,()=>L("物品栏","Inventory","Инвентарь")),
        new("counter",false,()=>LocHelper.GetLocalizedOrDefault("Hint","negotiation_counter","")),
        new("showcase",false,()=>LocHelper.GetLocalizedOrDefault("Hint","display_case",""),false),
        new("trash",false,()=>LocHelper.GetLocalizedItem("item_trashcan_name")),
        new("ground",false,()=>LocHelper.GetLocalizedUI("ui_afterhour_ground_title")),
        new("other-place",false,()=>L("其他地点","Other areas","Прочие области")),
        new("storage",true,()=>TypeHelper.GetTypeDisplayName("STORAGE")),
        new("machine-bay",true,()=>LocHelper.GetLocalizedOrDefault("Item","item_machine_bay_name",
            L("机器区","Machine bays","Отсеки для машин"))),
        new("backpack",true,()=>LocHelper.GetLocalizedItem("item_expedition_box_label_backpack")),
        new("crate",true,()=>TypeHelper.GetTypeDisplayName("SUPPLY_CRATE")),
        new("toolbox",true,()=>LocHelper.GetLocalizedItem("item_toolbox_name")),
        new("dossier",true,()=>LocHelper.GetLocalizedItem("item_dossier_name")),
        new("fridge",true,()=>LocHelper.GetLocalizedItem("item_fridge_name")),
        new("machine",true,()=>TypeHelper.GetTypeDisplayName("MACHINE")),
        new("other-container",true,()=>L("其他容器","Other containers","Прочие контейнеры"))
    };
    private static Leaf Items(string key,string scope,params string[] ids)=>new(key,scope,(grid,owner)=>owner!=null&&ids.Contains(owner.identifier,StringComparer.Ordinal));
    internal static readonly Leaf[] Leaves={
        new("main-inventory","inventory",(g,o)=>ReferenceEquals(g,EmporiumEntry.Instance?.invElement)),
        new("negotiation-counter","counter",(g,o)=>EmporiumEntry.Instance is {} e&&(ReferenceEquals(g,e.frontInvinvElement)||ReferenceEquals(g,e.backInvinvElement)||ReferenceEquals(g,e.backInvinvElementCounter))),
        new("native-showcase","showcase",(g,o)=>ReferenceEquals(g,EmporiumEntry.Instance?.showcaseElement)),
        new("shop-trash","trash",(g,o)=>ReferenceEquals(g,EmporiumEntry.Instance?.trashcanInvElement)||o?.identifier=="trashcan"),
        new("afterhour-ground","ground",(g,o)=>ReferenceEquals(g,EmporiumEntry.Instance?.afterhourInventory)),
        Items("native-storage","storage","makeshift_storage_bay","storage_bay","storage_bay_large","storage_bay_gun","storage_bay_chem","hypertech_bay","smuggler_bay","smuggler_bay_mod","smuggler_bay_mini"),
        Items("native-machine-bay","machine-bay","machine_bay","machine_bay_ext"),
        Items("backpacks","backpack","backpack_small","backpack_medium","backpack_medium_military","backpack_large","backpack_large_military","kids_backpack","kids_backpack_large"),
        Items("fanny-pack","backpack","fanny_pack"),
        Items("satchel","backpack","satchel"),
        Items("supply-crates","crate","sec_box","evidence_box","med_box","eng_box","service_box"),
        Items("toolbox","toolbox","toolbox"),
        Items("dossier","dossier","dossier"),
        Items("fridge","fridge","fridge"),
        Items("recharger","machine","recharger"),
        Items("agewell","machine","wine_rack"),
        Items("animal-cage","machine","animal_cage"),
        Items("aquaculture","machine","ras"),
        Items("feed-dispenser","machine","livestock_feed_dispenser"),
        Items("cleaner-robot","machine","vacuum_robot"),
        Items("water-tablet-bottle","other-container","water_tablet_container"),
        Items("water-test-kit","other-container","water_test_container"),
        Items("nutrient-bottle","other-container","nutrient_tablet_container"),
        Items("seed-packet","other-container","nutrifruit_seed_packet"),
        Items("beer-case","other-container","beerCase"),
        Items("handbook","other-container","tutorial_book"),
        Items("wine-bottle","other-container","wine_bottle"),
        new("machine-grids","machine",(g,o)=>o?.itemTypes?.Any(t=>t is "MACHINE" or "MACHINERY")==true),
        new("other-item-storage","other-container",(g,o)=>o!=null),
        new("other-place","other-place",(g,o)=>true)
    };
    private static readonly Dictionary<string,ConfigEntry<bool>> Entries=new(StringComparer.Ordinal);
    private static ConfigEntry<bool>? _wait;
    internal static bool Enabled(string key)=>Entries.TryGetValue(key,out var entry)?entry.Value:Definitions.First(d=>d.Key==key).DefaultOn;
    internal static bool Any=>Definitions.Any(d=>Enabled(d.Key));
    internal static bool AnyContainers=>Definitions.Any(d=>d.Container&&Enabled(d.Key));
    internal static bool WaitForClose=>_wait?.Value??false;
    internal static string WaitCaption=>L("打开的容器，等关闭后再整理","Wait until open containers are closed before arranging","Сортировать открытые контейнеры после их закрытия");
    internal static void Initialize(ModConfig config,bool legacyContainers,bool legacyInventory)
    {
        Entries.Clear();
        var version=config.Define("ArrangeAfterInsertScopesVersion","","Arrangement",()=>"ArrangeAfterInsertScopesVersion",null,null,false);
        bool migrated=version.Value is "1" or "2";
        foreach(var d in Definitions)
        {
            bool initial=migrated?d.DefaultOn:d.DefaultOn&&(d.Key=="inventory"?legacyInventory:legacyContainers);
            // Register storage first so its loaded value seeds only a missing machine-bay key.
            if(d.Key=="machine-bay")initial=Entries["storage"].Value;
            Entries[d.Key]=config.Define("ArrangeAfterInsertScope_"+d.Key,initial,"Arrangement",d.Name,null,false);
        }
        _wait=config.Define("ArrangeAfterInsertWaitForClose",false,"Arrangement",()=>WaitCaption,null,false);
        if(version.Value=="2")return;
        // All old settings have already been registered; native Save retains their
        // values. Range keys and marker are saved together, without changing them.
        try{version.Set("2");config.Save();}
        catch(Exception ex){MonoLog.Warning("Post-insert scope migration save failed: "+ex.Message);}
    }
    internal static Match Classify(GameGridInventory grid)
    {
        var owner=grid.GetParentItem();var leaf=Leaves.First(l=>l.Matches(grid,owner));
        return new(Definitions.First(d=>d.Key==leaf.Scope),leaf.Key);
    }
    internal static bool Allows(GameGridInventory grid)=>Enabled(Classify(grid).Definition.Key)&&!BatchInventoryPolicy.IsMachineModuleArea(grid);
    internal static bool ShouldWait(GameGridInventory grid)
    {
        if(!WaitForClose||!Classify(grid).Definition.Container)return false;
        if(grid.GetParentItem()?.contentWindow?.IsVisible()==true)return true;
        return OpenInventories.VisibleInventoryWindow(grid)?.IsVisible()==true;
    }
    internal static void Set(string key,bool value)=>Entries[key].Set(value);
    internal static void SetWait(bool value)=>_wait!.Set(value);
    internal static void SetLegacyContainers(bool value)
    {foreach(var d in Definitions.Where(d=>d.Key is not ("inventory" or "showcase")))Set(d.Key,value);}
    internal static void Reset()
    {foreach(var d in Definitions)Set(d.Key,d.DefaultOn);SetWait(false);}
}
