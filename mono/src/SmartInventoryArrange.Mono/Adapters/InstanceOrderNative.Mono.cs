using SmartInventoryArrange.Migration.Runtime;
using JsonSerializer = SmartInventoryArrange.Serialization.GameJson;
using JsonDocument = SmartInventoryArrange.Serialization.ModelJsonDocument;
using System.Security.Cryptography;
namespace SmartInventoryArrange;
// Main-thread capture/guard only; native objects never enter the search worker.
internal static class InstanceOrderNative
{
    private static TagState? Tag(GameItem item,string key)
    {var d=item.state?.dict;return d==null||!d.ContainsKey(key)?null:d[key];}

    // Exact entries from Brewing Expansion 3.6.8.1 BrewingFruits; excludes vanilla berries and processed products.
    private static bool IsBrewingFruit(string id)=>id is "be_chili_fruit" or
        "be_rice_fruit" or
        "be_wheat_fruit" or
        "be_wormwood_fruit" or
        "be_sichuan_pepper_fruit" or
        "be_lemon_fruit" or
        "be_yellow_grape_fruit" or
        "be_sugarcane_fruit" or
        "be_cucumber_fruit" or
        "be_lychee_fruit" or
        "be_jasmine_fruit" or
        "be_green_grape_fruit" or
        "be_osmanthus_fruit" or
        "be_bayberry_fruit" or
        "be_void_plum_fruit" or
        "be_stardust_berry_fruit" or
        "be_jeanne_moreau_fruit";
    private static int? Int(GameItem item,string key)=>Tag(item,key)?.valueInt;
    private static string Text(GameItem item,string key)=>Tag(item,key)?.valueString??"";
    private static bool Has(GameItem item,string key)=>Tag(item,key)?.valueEnabled==true;
    private static double? Double(GameItem item,string key){var t=Tag(item,key);if(t==null)return null;return double.IsFinite(t.valueDouble)?t.valueDouble:null;}
    private static long? Volume(GameItem item)
    {
        // Both liquid containers AND chemical solids have compositions. Marker
        // absence is not empty. Never call GetTag/GetTagReadonly to fill gaps.
        if(!Has(item,"LIQUID_CONTAINER_TAG")&&!Has(item,"CHEM_ITEM_TAG"))return null;
        var liquids=Liquid.Liquids;if(liquids==null)return null;
        var parts=new int?[liquids.Count];
        for(int k=0;k<parts.Length;k++){var liquid=liquids[k];if(liquid!=null&&!string.IsNullOrEmpty(liquid.currentPart))parts[k]=Int(item,liquid.currentPart);}
        return InstanceOrder.SumVolume(parts);
    }
    private static int? SupplyBoxCount(GameItem item,string contentId)
    {
        NativeIdentity.AssertMainThread();
        var window=item.contentWindow;if(window==null)return null;
        // Inspect only this known package's storage graph. Do not open its UI,
        // invoke factories, follow child items or enumerate unrelated inventories.
        var pending=new Stack<GraphNodeStorage>(window.children);
        var seen=new HashSet<IntPtr>();var members=new HashSet<IntPtr>();
        bool found=false;long count=0;
        while(pending.Count>0)
        {
            var node=pending.Pop();if(node==null||!seen.Add(NativeIdentity.Of(node)))continue;
            if(node is GameItem)return null;
            if(node is GameInventory inventory)
            {
                if(found)return null;found=true;
                foreach(var child in inventory.children)
                {
                    if(child is not GameItem part||part.identifier!=contentId||part.unitCount<=0||!members.Add(NativeIdentity.Of(part)))return null;
                    if(contentId=="water_test_strip"&&Has(part,"IS_SPENT"))continue;
                    count+=part.unitCount;if(count>int.MaxValue)return null;
                }
                continue;
            }
            foreach(var child in node.children)if(child!=null)pending.Push(child);
        }
        return found?(int)count:null;
    }
    private sealed record Condition(string Category,string Id,int Custom);
    private static (Condition[] Conditions,CapturedFeature[] Guards) Features(GameItem item)
    {
        var observed=new List<Condition>();var guard=new List<CapturedFeature>();var features=item.itemFeatures;
        if(features!=null)for(int k=0;k<features.Count;k++)
        {
            var f=features[k];if(f==null)continue;
            string category=f.category??"";
            if((int)f.featureType!=0&&(int)f.featureType!=2)continue;
            bool semantic=SemanticConditions.Relevant(category);
            bool appraisable=f.isExposable&&category!="CATEGORY_FREE";
            if(!semantic&&!appraisable)continue;
            bool discovered=f.IsFeatureDiscovered(),exposed=f.IsExposed();
            // Appraisal flags and real/fake state remain read-only integrity inputs.
            // Ranking uses real state regardless of discovery/exposure, per user policy.
            var real=f.realCondition;var fake=f.fakeCondition;
            guard.Add(new(category,f.identifier,f.isDisabled,(int)f.featureType,f.useCondition,f.isExposable,discovered,exposed,
                real==null?null:new(real.identifier,real.category,real.customValue,real.compareValue,real.display),
                fake==null?null:new(fake.identifier,fake.category,fake.customValue,fake.compareValue,fake.display)));
            if(f.isDisabled)continue;
            if(semantic&&f.useCondition&&real!=null)
                observed.Add(new(category,real.identifier??"",real.customValue));
            else if(appraisable)observed.Add(new(category,"",0));
        }
        return (observed.OrderBy(x=>x.Category,StringComparer.Ordinal).ThenBy(x=>x.Id,StringComparer.Ordinal).ThenBy(x=>x.Custom).ToArray(),guard.ToArray());
    }
    internal static InstanceOrderInfo Read(GameItem item,string stableId)=>ReadRaw(item,stableId).Materialize();
    internal static CapturedOrder ReadRaw(GameItem item,string stableId)
    {
        string? supplyContent=InstanceOrder.SupplyBoxContentId(item.identifier);
        int? supplyCount=supplyContent==null?null:SupplyBoxCount(item,supplyContent);
        var captured=Features(item);var conditions=captured.Conditions;
        long? volume=Volume(item);bool liquid=Has(item,"LIQUID_CONTAINER_TAG");
        bool wine=StringComparer.Ordinal.Equals(item.identifier,WineBottleOrder.TargetItemId);
        int? wineState=wine?Int(item,"WINE_CONTAINER_STATE"):null;
        bool? empty=wine?wineState switch{0=>true,1 or 2=>false,_=>null}:liquid&&volume.HasValue?volume.Value==0:null;
        string[] types=item.itemTypes==null?Array.Empty<string>():Enumerable.Range(0,item.itemTypes.Count).Select(k=>item.itemTypes[k]).ToArray();
        bool conditionOnly=types.Any(t=>t is "WEAPON" or "FIREARM" or "MELEE_WEAPON" or "MODULE" or "MACHINE" or "MACHINERY" or "STORAGE" or "BACKPACK")||Has(item,"MODULE_TAG")||Has(item,"STANDARD_MACHINE_TAG")||Has(item,"machinery")||Has(item,"BACKPACK_TAG")||Has(item,"CONTAINER_TAG");
        bool waterFeature=conditions.Any(c=>c.Category=="CATEGORY_WATER_PURITY");
        bool chem=Has(item,"CHEMICAL_PRODUCT_TAG")||conditions.Any(c=>c.Category=="CATEGORY_CHEMICAL_PURITY");
        string profile=wine?"wine":conditionOnly?"condition":chem?"chemical":liquid&&(waterFeature||Int(item,"CHEMICAL_INTENT_TAG")==1)?"water":liquid?"chemical":
            (Has(item,"power_source_item")||types.Contains("ENERGY_CELL")||Int(item,"power_source_item_energy").HasValue)?"energy":(Has(item,"USE_COUNT_ITEM_TAG")||Int(item,"CURRENT_USE_COUNT_INT").HasValue)?"uses":(Tag(item,"MAX_DURABILITY_TAG")!=null||Int(item,"DURABILITY_TAG").HasValue)?"durability":
            (conditions.Any(c=>c.Category=="CATEGORY_FRESHNESS"&&c.Id is not "module_normale" and not "module_stuck")||types.Contains("FOOD"))?"food":(item.identifier=="metal_ingot"||Tag(item,"INGOT_PURITY_TAG")!=null)?"ingot":"name";
        var value=new InstanceOrderInfo(stableId,item.identifier,item.GetDisplayName(true)??"") {Profile=profile,IsUnidentified=false,IsEmpty=empty};
        // Sorting ignores appraisal; no game discovery/exposure state is written.
        int? Rank(string category)
        {
            var cs=conditions.Where(c=>c.Category==category).ToArray();
            if(cs.Length==0)return null;
            var ranks=cs.Select(c=>SemanticConditions.Rank(c.Category,c.Id)).ToArray();
            return ranks.All(r=>r.HasValue)?ranks.Max():null;
        }
        var injector=conditions.FirstOrDefault(c=>c.Category=="CATEGORY_GENUINE_INJECTOR");
        int? expired=Rank("CATEGORY_EXPIRED");if(injector?.Id=="expiredInjector")expired=1;
        int? unavailable=injector?.Id=="unusableInjector"?1:null;
        if(profile=="condition"&&Int(item,"DURABILITY_TAG") is int durability)unavailable=durability<=0?1:0;
        if(conditions.Any(c=>c.Id=="module_stuck"))unavailable=1;
        else if(conditions.Any(c=>c.Id=="module_normale"))unavailable=0;
        int? counterfeit=Rank("CATEGORY_GENUINE_CIGARETTE")??Rank("CATEGORY_GENUINE_STAMP")??Rank("CATEGORY_GENUINE_INJECTOR")??Rank("CATEGORY_REPLICA");
        int? quality=null;string diagnostics="appraisal-ignored:real-state";
        if(supplyContent!=null)diagnostics+=";supply-box-remaining-desc"+(supplyCount.HasValue?"":";contents-unavailable");
        if(profile=="water")
        {
            // Reuse original pure numeric grade selection, NOT absolute contaminant
            // amount. GetPurityArrayIndex has no GameItem/tag/state argument.
            long? water=Int(item,"CURRENT_PART_WATER");
            if(water.HasValue&&volume>0){long purity=Math.Clamp(water.Value*10000L/volume.Value,0,10000);quality=WaterFeatureHelper.GetPurityArrayIndex((int)purity);}
            else if(volume!=0)diagnostics+=";missing-water-composition";
        }
        else if(profile=="chemical")quality=Rank("CATEGORY_CHEMICAL_PURITY");
        else if(profile=="ingot")quality=Rank("CATEGORY_INGOT_PURITY")??SemanticConditions.Rank("CATEGORY_INGOT_PURITY",Text(item,"INGOT_PURITY_TAG"));
        string ingredient=Text(item,"ACTIVATE_INGREDIENT_TAG");int? intent=Int(item,"CHEMICAL_INTENT_TAG");
        if(profile=="food"&&Rank("CATEGORY_FRESHNESS")==null)diagnostics+=";unmapped-freshness: native condition absent; no tag direction guessed";
        string purpose=profile is "chemical" or "water"?(ingredient.Length>0?ingredient:intent.HasValue?intent.Value.ToString("D10",System.Globalization.CultureInfo.InvariantCulture):""):"";
        return new CapturedOrder(value with{Purpose=purpose,WineState=wineState,AgeDays=wine?Int(item,"AGE_INT"):null,
            FermentationRemaining=wine?Int(item,"FERMENTATION_TIME_REMAINING_INT"):null,VolumeUl=volume,
            // Reuse the immutable remaining-quantity scalar; never read or write a
            // CURRENT_USE_COUNT_INT tag on these three inventory-backed packages.
            RemainingUses=supplyContent!=null?supplyCount:profile=="uses"?Int(item,"CURRENT_USE_COUNT_INT"):null,
            RemainingEnergy=profile=="energy"?Int(item,"power_source_item_energy"):null,
            Durability=profile=="durability"?Int(item,"DURABILITY_TAG"):null,
            Purity=profile=="chemical"?Double(item,"CHEMICAL_PRODUCT_PURITY_TAG"):null,
            QualityRank=quality,BrewingFruitQuality=IsBrewingFruit(item.identifier)?Int(item,"BERRY_CONDITION_INT"):null,FreshnessRank=Rank("CATEGORY_FRESHNESS"),EquipmentRank=Rank("CATEGORY_EQUIPMENT_CONDITION"),
            Expired=expired,Unavailable=unavailable,Opened=Rank("CATEGORY_OPEN_BOX"),Rusted=Rank("CATEGORY_RUSTED"),Dented=Rank("CATEGORY_DENTED"),Counterfeit=counterfeit,Diagnostics=diagnostics},captured.Guards);
    }
    internal static SmartInventoryArrange.Core.ItemStateSnapshot CaptureState(GameItem item)=>CaptureRaw(item).Snapshot;
    internal static CapturedNativeState CaptureRaw(GameItem item)
    {
        var tags=new List<SmartInventoryArrange.Core.StateTag>();var dict=item.state?.dict;
        if(dict!=null)foreach(var key in dict.Keys)
        {
            var t=dict[key];
            tags.Add(t==null?new(key,true,null,false,0,0,0,0,false,null):new(key,false,t.identifier,t.valueEnabled,t.valueInt,t.valueLong,
                BitConverter.SingleToInt32Bits(t.valueFloat),BitConverter.DoubleToInt64Bits(t.valueDouble),t.valueBool,t.valueString));
        }
        return new($"{item.identifier}|{item.uniqueId}|{item.unitCount}|{item.state}",ReadRaw(item,""),tags.OrderBy(t=>t.Key,StringComparer.Ordinal));
    }
    internal static string FingerprintSuffixFromRaw(GameItem item,NativeStateReuse reuse)
    {
        var state=reuse.Reuse(NativeIdentity.Of(item),CaptureRaw(item)).Snapshot;
        return "{\"order\":"+state.OrderJson+",\"stateIntegrity\":\""+state.Integrity+"\"}";
    }
    internal static string FingerprintSuffix(GameItem item,SmartInventoryArrange.Core.SnapshotStateReuse? reuse=null)
    {
        var fresh=CaptureState(item);
        var state=reuse==null?fresh:reuse.Reuse(NativeIdentity.Of(item),fresh);
        return "{\"order\":"+state.OrderJson+",\"stateIntegrity\":\""+state.Integrity+"\"}";
    }
}
