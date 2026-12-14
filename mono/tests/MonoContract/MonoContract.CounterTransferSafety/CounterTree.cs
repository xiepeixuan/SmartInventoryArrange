using HarmonyLib;
using Il2Cpp;
using SmartInventoryArrange;
using MelonLoader;
using UnityEngine;

// Run the actual EndDrag / EndGroupDrag patches. The native arm first tries
// the requested cells; only a rejected drop may need SIA to move residents.
public static class CounterTreeChecks
{
    static int serial=780000;
    static GameItemElement Item(string id,int w=1,int h=1,int x=0,int y=0)
        =>new(){identifier=id,Name=id,uniqueId=++serial,unitCount=1,
            modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};

    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(5)));
    }

    static GameGridInventory Inside(GameItem item)
    {
        var grid=new GameGridInventory(4,4){Owner=item};
        item.contentWindow=new PixelWindow{childElement=grid};
        item.children.Add(item.contentWindow);
        return grid;
    }

    static void Open(GameGridInventory src,GameGridInventory dst)
    {
        SmartInsertController.Cancel();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();MelonLogger.Lines.Clear();
        WindowsHandler.current=new();
        foreach(var grid in new[]{src,dst})WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=grid});
        ItemMultiSelectHandler.current=null;ItemMouseDragHandler.current=null;
        RenderHandler.RaycastInventory=dst;RenderHandler.RaycastItem=null;Input.Frame(Array.Empty<KeyCode>());
        Time.frameCount++;Time.unscaledDeltaTime=.016f;
        DirectoryMaster.Factory=id=>Item(id);
    }

    static void Case(string origin,string destination,string kind,string trade,bool room,bool group,string risk="")
    {
        string key=string.Join("/",origin,destination,kind,trade,room?"room":"direct",group?"group":"single",risk);
        var table=new GameGridInventory(10,4){identifier="backInv"};
        var src=origin=="backInv"?table:new GameGridInventory(10,4){identifier=origin};
        if(origin=="nested"){var parent=Item("backpack");table.Add(parent);src=Inside(parent);}
        var dst=new GameGridInventory(group?8:4,2){identifier=destination};
        Open(src,dst);
        var store=PlayerStore.Fixture;
        store.currentClientInstance=trade is "customer" or "selling"?new():null;
        store.isClientArrived=trade!="idle"||risk=="departed";
        if(trade=="selling")store.currentClientInstance!.Blueprint.onItemRemovedToWeighted=_=>throw new Exception("preflight ran a callback");
        var cargo=new List<GameItemElement>();
        var nested=new List<(GameItem Item,GameGridInventory Parent)>();
        for(int j=0;j<(group?2:1);j++)
        {
            var item=Item(kind=="machine"?"auto_butcher":"eng_box",2,2,2*j);
            src.Add(item);cargo.Add(item);
            var grid=Inside(item);
            if(kind!="empty")
            {
                var child=Item(kind=="machine"?"battery":"precision_tool");
                grid.Add(child);nested.Add((child,grid));
                if(kind=="deep")
                {
                    var inner=Inside(child);var leaf=Item("part");inner.Add(leaf);nested.Add((leaf,inner));
                }
            }
            if(room)for(int y=0;y<2;y++)
            {
                var bar=Item("bar",2,1,1+j*4,y);
                dst.Add(bar);
            }
        }
        if(trade=="selling")cargo[0].FixtureRetail(true);
        var events=StoreStation.Fixture.storeEventManager.FixtureEvents;
        events.Clear();
        if(risk!="")
        {
            var leaf=nested.Last().Item;
            switch(risk)
            {
                case "sale":leaf.FixtureRetail(true);break;
                case "root":cargo[0].FixtureRetail(true);break;
                case "event":events.Add(new());break;
                case "alien":leaf.FixtureOwned=false;break;
                case "missing":leaf.uniqueId=0;break;
                case "duplicate":leaf.uniqueId=cargo.Last().uniqueId;break;
                case "unknown-parent":nested.Last().Parent.Owner=null;break;
                case "restricted":leaf.itemTypes.Add("RESTRICTED_1");break;
                case "contraband":leaf.state.dict["CONTRABAND_ITEM_TAG"]=new(){valueEnabled=true};leaf.RecomputeFixture();break;
                case "markup":leaf.itemFeatures.Add(ItemFeatureList.ContrabandLowMarkUp());break;
                case "client":leaf.itemFeatures.Add(new(){featureType=6});break;
                case "buy":leaf.itemFeatures.Add(new(){featureType=4});break;
                case "discount":leaf.itemFeatures.Add(new(){identifier="discountedBuy20"});break;
                case "rollback":dst.AfterAccept=i=>{if(i==cargo.Last())throw new Exception("rollback inject");};break;
                case "race":case "departed":break;
                default:throw new Exception(risk);
            }
        }
        // The native out-of-counter placement callback scans all descendants,
        // removing client, premium and (in a container) temporary buying fields.
        dst.Owner=Item(destination);
        int scans=0;
        dst.AfterAccept+=i=>
        {
            if(!cargo.Contains(i))return;
            var pending=new Stack<GraphNodeStorage>(i.children);
            while(pending.Count!=0)
            {
                var node=pending.Pop();
                if(node is GameItem child)
                {
                    scans++;
                    child.itemFeatures.RemoveAll(x=>x.featureType is 4 or 6||
                        x.category is "contrabandMarkUp" or "restritedMarkUp");
                }
                foreach(var next in node.children)pending.Push(next);
            }
        };
        string Snapshot(bool afterRemoval=false)=>string.Join(";",new[]{src,dst}.Concat(nested.Select(p=>p.Parent)).Select(g=>
            string.Join(",",g.childItems.OrderBy(i=>i.uniqueId).Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)+":"+i.unitCount+":"+(afterRemoval&&i==nested.Last().Item?0:i.itemFeatures.Count)))));
        string before=Snapshot();
        string undoExpected=Snapshot(risk is "markup" or "client" or "buy");
        int native=0;
        void Original()
        {
            for(int j=0;j<cargo.Count;j++)
            {
                var i=cargo[j];
                native+=dst.TryInventorySlot(i,1,GridShape.Rect(2,2,j*4),i.modifiedState).TryAcceptOnce();
            }
            if(risk=="race")store.currentClientInstance=new();
        }
        if(group)
        {
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true,NativeDropAction=Original};
            ItemMultiSelectHandler.current.selectedItems.AddRange(cargo);
            ItemMultiSelectHandler.current.EndGroupDrag();
        }
        else
        {
            ItemMouseDragHandler.current=new(){currentItem=cargo[0],lastInventory=dst,currentRemove=1,IsDraggingItem=true,NativeDropAction=Original};
            ItemMouseDragHandler.current.EndDrag();
        }
        SmartInsertController.Tick();MelonCoroutines.Drain();
        int landed=cargo.Count(x=>x.parentInventory==dst&&dst.childItems.Contains(x));
        Check(native==(room?0:cargo.Count)&&nested.All(p=>p.Item.parentInventory==p.Parent&&p.Parent.childItems.Single()==p.Item)&&
            cargo.All(i=>i.unitCount==1&&src.childItems.Concat(dst.childItems).Count(k=>k==i)==1),key+" integrity");
        Console.WriteLine($"TREE\t{key}\t{cargo.Count}\t{native}\t{landed}\t{(landed==cargo.Count?destination:"source")}");
        if(Environment.GetEnvironmentVariable("SIA_COUNTER_OBSERVE")=="1")return;
        bool handoff=risk=="rollback";
        Check(landed==(!room||!handoff?cargo.Count:0),key+" landing");
        if(landed==cargo.Count)Check(scans==nested.Count,key+" child callback");
        if(handoff&&room)
        {
            Check(Snapshot()==before&&!ArrangeUndo.StartLatest(),key+" untouched");
            if(risk=="rollback")Check(MelonLogger.Lines.Any(x=>x.Contains("rollback=restored-verified")),key+" rollback");
        }
        if(room&&!handoff)
        {
            Check(ArrangeUndo.StartLatest(),key+" undo missing");MelonCoroutines.Drain();
            // The native child callback is one-way in this fixture. Like 81,
            // undo restores placement, not stripped non-root feature metadata.
            if(risk is "markup" or "client" or "buy")
            {
                Check(nested.Last().Item.itemFeatures.Count==0,key+" child callback persisted");
            }
            Check(Snapshot()==undoExpected&&!ArrangeUndo.StartLatest(),key+" undo");
        }
    }

    public static int Run()
    {
        var harmony=new Harmony("sia.counter-tree.contract");
        try
        {
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var type in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),
                typeof(SmartInsertDragStart),typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch)})
                harmony.CreateClassProcessor(type).Patch();
            SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetShortcutPreserve(false);
            SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetRouteByContents(false);
            foreach(var origin in new[]{"backInv","nested","frontInv","counter","trashcan"})
            foreach(var destination in new[]{"storage_bay","trashcan"})
            foreach(var kind in new[]{"empty","loaded","machine","deep"})
            foreach(var trade in new[]{"idle","customer","selling"})
            foreach(bool room in new[]{true,false})
            foreach(bool group in new[]{false,true})
                if(origin!=destination)Case(origin,destination,kind,trade,room,group);
            if(Environment.GetEnvironmentVariable("SIA_COUNTER_OBSERVE")!="1")
                foreach(var risk in new[]{"sale","root","event","alien","missing","duplicate","unknown-parent","restricted",
                    "contraband","markup","client","buy","discount","departed","race","rollback"})
                    Case("backInv","storage_bay","deep","idle",true,true,risk);
            mod.OnDisable();
            Console.WriteLine("COUNTER_TREE PASS");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{harmony.UnpatchAll(harmony.Id);}
    }
}
