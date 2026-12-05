using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;

internal static class FruitAndExpansionChecks
{
    internal static int Run()
    {
        var mod=new SmartArrangeMonoMod();
        WindowsHandler.current=new();
        mod.Init(new());mod.OnEnable();
        int checks=0;
        void Require(bool ok,string reason){checks++;if(!ok)throw new InvalidOperationException(reason);}
        GameItem Fruit(string id,int key,int? quality)
        {
            var item=new GameItem{identifier=id,Name=id,uniqueId=key,itemTypes=new(){"FOOD"},modifiedShape=GridShape.Rect(1,1,key,0)};
            if(quality.HasValue)item.state.dict["BERRY_CONDITION_INT"]=new(){valueInt=quality.Value};
            return item;
        }
        try
        {
            var ids=new[]{"wine_berry","be_chili_fruit","be_rice_fruit","be_wheat_fruit","be_wormwood_fruit","be_sichuan_pepper_fruit","be_lemon_fruit",
                "be_yellow_grape_fruit","be_sugarcane_fruit","be_cucumber_fruit","be_lychee_fruit","be_jasmine_fruit","be_green_grape_fruit",
                "be_osmanthus_fruit","be_bayberry_fruit","be_void_plum_fruit","be_stardust_berry_fruit","be_midautumn_moon_osmanthus",
                "be_jeanne_moreau_fruit","be_zanzan_fruit"};
            var order=Comparer<InstanceOrderInfo>.Create(InstanceOrder.Compare);
            int?[] qualities={null,-2,0,-1,1,2,2};
            foreach(string id in ids)
            {
                var read=qualities.Select((value,k)=>InstanceOrderNative.Read(Fruit(id,k,value),k.ToString())).ToArray();
                Require(read.Select(v=>v.BrewingFruitQuality).SequenceEqual(qualities),id+" preserves exact signed/missing quality");
                Require(read.OrderBy(v=>v,order).Select(v=>v.StableId).SequenceEqual(new[]{"5","6","4","2","3","1","0"}),id+" descending, equal grade stable, unknown last");
            }
            foreach(string id in ids.Skip(1).Take(16).Select(v=>v+"_huge").Concat(new[]{
                "bloomberry_seed","wine_bottle","wine_yeast","be_brewing_fruit_pulp","be_midautumn_osmanthus_wine","be_100k_anniversary_wine",
                "be_lychee_seed","unknown_fruit","battery","bottled_water","be_future_fruit"}))
            {
                var low=InstanceOrderNative.Read(Fruit(id,1,-2),"a");
                var high=InstanceOrderNative.Read(Fruit(id,2,2),"b");
                Require(low.BrewingFruitQuality==null&&high.BrewingFruitQuality==null&&InstanceOrder.Compare(low,high)<0,id+" existing order retained");
            }
            foreach(bool standard in new[]{false,true})
            {
                SettingsRuntime.SetDefaultOrientation(standard);
                var board=new GameGridInventory(9,1);
                foreach(int k in new[]{5,0,2,4,1,3,6})board.Add(Fruit("wine_berry",k,qualities[k]));
                SmartArrangeMod.Run(board);MelonCoroutines.Drain();
                Require(board.childItems.OrderBy(v=>v.modifiedShape.minX).Select(v=>v.uniqueId).SequenceEqual(new[]{5,6,4,2,3,1,0}),
                    "actual inventory commit yields descending fruit order; orientation="+standard);
                Require(ArrangeUndo.StartLatest(),"fruit arrange retains undo");
                MelonCoroutines.Drain();
                Require(board.childItems.All(v=>v.modifiedShape.minX==v.uniqueId),"undo restores original instances");
            }

            var bowl=new GameGridInventory(5,3);
            var host=new GameItem{identifier="expanded_storage_save_bag_24x10",Name="empty host",uniqueId=90,modifiedShape=GridShape.Rect(0,0)};
            bowl.Add(host);bowl.Add(Fruit("wine_bottle",1,null));
            var capture=InventoryTransaction.Capture(bowl);
            Require(ExpandedStorageHost.Is(host)&&capture.MovableCount==1,"zero-mask host is not the parent page and does not make it unsortable");
            SmartArrangeMod.Run(bowl);MelonCoroutines.Drain();
            Require(ReferenceEquals(host.parentInventory,bowl)&&bowl.childItems.Contains(host)&&bowl.Validations>0,"ordinary contents sorted, hidden host unchanged");

            var parent=new GameGridInventory(5,3);
            var owner=new GameItem{identifier="storage",Name="two pages",itemTypes=new(){"STORAGE"}};
            parent.Add(owner);
            var tabs=new MachineryTabs();var row=new MachineryPanelRow();
            row.Panels.Add("storage",new("storage",tabs));
            var window=new PixelWindow{Visible=false,childElement=row};owner.contentWindow=window;owner.children.Add(window);
            var p1=new GameGridInventory(6,5){Owner=owner};var p2=new GameGridInventory(6,5){Owner=owner};
            p2.Add(new GameItem{identifier="expanded_storage_save_bag",Name="host resident",uniqueId=100,modifiedShape=GridShape.Rect(0,0)});
            tabs.Tabs.Add(p1);tabs.Tabs.Add(p2);
            Require(ClosedInsertScope.Capture(owner)?.Pages.Length==2,"recognizable and legal native pages pass with a host resident");
            p2.Owner=host;
            Require(ClosedInsertScope.Capture(owner)==null,"existing page parent mismatch conservatively opts out");
            p2.Owner=owner;
            row.Panels["storage"].content=p1;
            Require(ClosedInsertScope.Capture(owner)==null,"not a native tabs topology");
            Console.WriteLine($"FRUIT_AND_EXPANSION PASS checks={checks} verifiedIds={ids.Length} descending=True othersUnchanged=True hostPolicyUnchanged=True UnityGameLaunched=False");
            return 0;
        }
        catch(Exception err){Console.WriteLine(err);foreach(var line in MelonLogger.Lines.TakeLast(12))Console.WriteLine(line);return 1;}
        finally{mod.OnDisable();}
    }
}
