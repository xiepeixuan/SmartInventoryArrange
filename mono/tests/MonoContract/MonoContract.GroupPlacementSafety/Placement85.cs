#if GROUP_CANDIDATE
using HarmonyLib;
using Il2Cpp;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;

public static partial class GroupMatrix
{
    private static bool DenyStash(GameGridInventory __0,ref bool __result)
    {
        if(!__0.childItems.Any(x=>!x.Pinned&&!x.MayRemove()))return true;
        __result=false;return false;
    }

    private static void Mark(GameItem i,string tag,bool enabled=true)
    {
        i.state.dict[tag]=new TagState{identifier=tag,valueEnabled=enabled};
        i.RecomputeFixture();
    }

    private static void Protection()
    {
        var (src,owner,pages)=Scene(2,false);
        var page=pages[1];
        var machine=Make("repackager",1,1,2,2,cat:"TOOL");
        var stolen=Make("medical",3,1,units:2,limit:9);
        var clean=Make("medical",1,0,units:2,limit:9);
        var diagonal=Make("diagonal",3,3);
        var other=Make("remote",3,1);
        page.Add(machine);page.Add(stolen);page.Add(clean);page.Add(diagonal);pages[0].Add(other);
        foreach(var i in new[]{stolen,diagonal,other})Mark(i,"STOLEN_TAG");
        Mark(clean,"CONTRABAND_ITEM_TAG");
        FixedRules.Observe(machine);
        SettingsRuntime.SetShortcutPreserve(false);
        Confirm(InventoryTransaction.Capture(page).FixedCount==0,"84 neither trigger");
        FixedRules.SetItem(FixedRules.Items["repackager"],true);
        Confirm(!RepackProtection.Holds(stolen),"rule alone without mode");
        SettingsRuntime.SetShortcutPreserve(true);
        Confirm(RepackProtection.Holds(machine)&&RepackProtection.Holds(stolen),"ID rule + no power");
        Confirm(!RepackProtection.Holds(clean)&&!RepackProtection.Holds(other)&&!RepackProtection.Holds(diagonal),"same ID clean / contraband / other page / diagonal");
        Confirm(InventoryTransaction.Capture(page).FixedCount==2&&InventoryTransaction.Capture(page,true).FixedCount==2,"smart and preserve captures");
        var tx=InventoryTransaction.Capture(page);
        var before=UndoInventory.Geometry(stolen.modifiedShape);
        var free=tx.OriginalPlacements.Select(p=>p with{X=p.X+5}).ToArray();
        tx.ApplyLocalInsert(free,2);
        Confirm(before==UndoInventory.Geometry(stolen.modifiedShape)&&clean.modifiedShape.minX==6&&machine.modifiedShape.minX==1,"move others not pair");
        var extra=Make("repackager",4,1,cat:"TOOL");page.Add(extra);
        Confirm(RepackProtection.Holds(extra),"ID applies to second machine");
        Mark(machine,"PINNED_TAG");machine.Pinned=true;
        FixedRules.SetItem(FixedRules.Items["repackager"],false);
        Confirm(!RepackProtection.Holds(extra)&&RepackProtection.Holds(stolen),"pin overrides allow-move only for its instance");
        SettingsRuntime.SetShortcutPreserve(false);
        Confirm(RepackProtection.Holds(stolen)&&!FixedPlacementController.EligibleItem(stolen),"pin only and Alt");
        Mark(extra,"PINNED_TAG");extra.Pinned=true;
        Mark(machine,"PINNED_TAG",false);machine.Pinned=false;
        Confirm(RepackProtection.Holds(stolen),"second machine shares contact");
        Mark(extra,"PINNED_TAG",false);extra.Pinned=false;
        Confirm(!RepackProtection.Holds(stolen)&&!RepackProtection.Holds(machine),"unpin");
        Mark(machine,"PINNED_TAG");machine.Pinned=true;
        machine.modifiedShape.DefaultCells=new[]{(0,0),(0,1),(1,1)};
        Confirm(!RepackProtection.Holds(stolen),"empty bounding-box corner");
        machine.modifiedShape=GridShape.Rect(2,2,1,1);
        stolen.FixtureOwned=false;
        Confirm(!RepackProtection.Holds(stolen),"not owned");stolen.FixtureOwned=true;
        var inner=new GameGridInventory{Owner=clean};
        var nested=Make("medical",3,1);inner.Add(nested);Mark(nested,"STOLEN_TAG");
        Confirm(!RepackProtection.Holds(nested),"nested");
        InventoryTransaction.LightInsertPage? light=null;
        foreach(var _ in InventoryTransaction.LightInsertPage.Steps(page,false,t=>light=t)){}
        Confirm(light!.Problem.Fixed.Count==2,"remainder make-room obstacles");
        Confirm(!CrossPageNativeAdmission.MayMoveWhole(stolen,page,pages[0]),"cannot carry stock");
        Mark(stolen,"STOLEN_TAG",false);
        bool stale=false;
        try{light.AssertCurrent();}catch(OperationCanceledException){stale=true;}
        Confirm(stale&&!RepackProtection.Holds(stolen),"heat cleared between plan and commit");
        Mark(stolen,"STOLEN_TAG");
        // The clean stack can merge normally. Fill it so that only the protected
        // neighbour could accept more, forcing a direct landing on a free cell.
        var incoming=Make("medical",0,0,units:2,limit:9);src.Add(incoming);
        Confirm(clean.MayStack(incoming)&&!RepackProtection.Holds(clean),"unprotected peer");
        clean.unitCount=clean.StackLimit;
        Confirm(CrossPageNativeAdmission.ExactSlot(incoming,src,page,null,stolen,2)==null,"cannot merge protected stock");
        SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
        Confirm(SmartInsertController.Capture(pages[0],new[]{((GameItem)stolen,1)})==null,"no split");
        var y=Make("supply",1,0);src.Add(y);
        var g=ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
        g.selectedItems.AddRange(new[]{incoming,y});g.StartGroupDrag();
        g.NativeDropAction=()=>{GraphUtils.TryAcceptAll(owner,incoming,-1);GraphUtils.TryAcceptAll(owner,y,-1);};
        g.EndGroupDrag();ItemMultiSelectHandler.current=null;
        Confirm(SmartInsertController.PendingCount==1,"group routed");
        Drain();
        Confirm(stolen.unitCount==2&&before==UndoInventory.Geometry(stolen.modifiedShape)&&ReferenceEquals(incoming.parentInventory,page),"direct landing without merge");
        Confirm(ArrangeUndo.StartLatest(),"one undo");Drain();
        Confirm(incoming.parentInventory==src&&y.parentInventory==src&&stolen.unitCount==2&&before==UndoInventory.Geometry(stolen.modifiedShape)&&!ArrangeUndo.StartLatest(),"undo retains protected pair");
        var stash=Make("dumping_ground_stash",1,1);Mark(stash,"HIDDEN_STASH_TAG");stash.Removable=false;
        var floor=new GameGridInventory(12,9);floor.Add(stash);floor.Add(Make("other",3,1));
        Confirm(!GroundNotice.Blocked(floor),"not ground");
        EmporiumEntry.Instance=new(){afterhourInventory=floor};
        Confirm(GroundNotice.Blocked(floor),"blocked ground");
        stash.Pinned=true;Mark(stash,"PINNED_TAG");
        Confirm(!GroundNotice.Blocked(floor),"pinned stash");
        stash.Pinned=false;Mark(stash,"PINNED_TAG",false);stash.Removable=true;
        Confirm(!GroundNotice.Blocked(floor),"removable");
        stash.Removable=false;Mark(stash,"HIDDEN_STASH_TAG",false);
        Confirm(!GroundNotice.Blocked(floor),"not stash tag");
        Console.WriteLine("PROTECTION PASS "+checks);
    }

    private static void AdversarialDrop(string variant)
    {
        var foreign=Assembly.LoadFrom(Environment.GetEnvironmentVariable("SIA_FIXTURE_PEER")!).GetType("ObserverFixture")!;
        var slot=AccessTools.Method(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),new[]{typeof(GameItem)});
        new Harmony("example.primary").Patch(slot,prefix:new HarmonyMethod(foreign,"Decide"){priority=variant=="late"?50:400});
        if(variant is "many" or "ambiguous")
        {
            var second=Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(foreign.Assembly.Location)!,"PeerTwin.dll")).GetType("ObserverFixture")!;
            new Harmony("example.other").Patch(slot,prefix:new HarmonyMethod(second,"Pass"){priority=variant=="many"?50:400});
        }
        var trace=new List<string>();
        int calls=0;
        void Attempt(string[] ids,bool skip,bool retained,bool facility=false)
        {
            var (src,owner,pages)=Scene(ids.Length,facility);
            SettingsRuntime.SetArrangeAfterInsert(true);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
            pages[1].Add(Make("first",5,0));
            var items=ids.Select((x,j)=>Make(x,j,0)).ToArray();
            foreach(var item in items)src.Add(item);
            trace.Clear();
            var g=ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
            g.selectedItems.AddRange(items);g.StartGroupDrag();
            foreach(var p in pages)p.AfterAccept=x=>trace.Add(x.identifier);
            foreign.GetField("Skip")!.SetValue(null,skip?"second":"");
            bool claimed=false;
            g.NativeDropAction=()=>{
                claimed=PageRouteGesture.Active!=null;
                foreach(var x in items)GraphUtils.TryAcceptAll(owner,x,-1);
            };
            g.EndGroupDrag();ItemMultiSelectHandler.current=null;
            Confirm(claimed==retained,"claim "+variant+" "+calls);
            Drain();
            Console.WriteLine($"DROP {variant} {calls++} claim={claimed} order={string.Join(",",trace)}");
            Confirm(items.All(i=>pages.Contains(i.parentInventory)&&pages.Sum(p=>p.childItems.Count(c=>ReferenceEquals(i,c)))==1&&i.unitCount==1)&&trace.Count==items.Length,"no loss or replay");
            if(skip||!retained)
            {
                Confirm(ArrangeUndo.RetainedItems==0&&PostInsertArrange.PendingCount==0&&SmartInsertController.PendingCount==0,"no partial ownership");
                Confirm(string.Join(",",trace)==(skip&&retained?"second,last,first":string.Join(",",ids)),"original order of held items");
            }
            else Confirm(ReferenceEquals(items[0].parentInventory,pages[1]),"ordinary pass retained content route");
        }
        string[] all={"first","second","last"};
        // Fresh sessions also exercise the exact position at which we lose ownership.
        if(variant=="single")
        {
            for(int k=0;k<5;k++)Attempt(all,false,true);
            var (s,o,ps)=Scene(1,false);var incoming=Make("second",0,0);s.Add(incoming);
            foreign.GetField("Skip")!.SetValue(null,"second");
            var single=ItemMouseDragHandler.current=new(){currentItem=incoming,lastItem=o,currentRemove=1,IsDraggingItem=true,
                NativeDropAction=()=>GraphUtils.TryAcceptAll(o,incoming,1)};
            single.StartDrag();single.EndDrag();ItemMouseDragHandler.current=null;Drain();
            Confirm(ps.Contains(incoming.parentInventory)&&GroupPlacementGuard.Notice(0).Contains("Peer"),"single learns and notifies");
            Attempt(all,false,false);Attempt(all,false,false);
            Confirm(GroupPlacementGuard.Lines().First().Contains("2 次"),"one count per related group");
            Attempt(all,false,true,true);
            Attempt(new[]{"first","other"},false,true);
            Console.WriteLine("SINGLE PASS "+checks);return;
        }
        if(variant.StartsWith("edge-",StringComparison.Ordinal))
        {
            string point=variant.Substring(5);
            bool miss=point=="empty",changed=point=="changed",fail=point=="error";
            var (s,o,ps)=Scene(3,false);
            var batch=all.Select((id,j)=>Make(id,j,0)).ToArray();
            foreach(var item in batch)s.Add(item);
            var h=ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
            h.selectedItems.AddRange(batch);h.StartGroupDrag();
            foreach(var p in ps)p.AfterAccept=x=>trace.Add(x.identifier);
            foreign.GetField("Skip")!.SetValue(null,point is "first" or "last"?point:"second");
            h.NativeDropAction=()=>{
                foreach(var v in batch)
                {
                    if(changed&&v==batch[1])batch[0].uniqueId++;
                    GraphUtils.TryAcceptAll(o,v,-1);
                }
            };
            try{h.EndGroupDrag();Confirm(!fail,"missing exception");}
            catch(Exception error) when(fail&&error.Message=="observer fixture"){}
            ItemMultiSelectHandler.current=null;Drain();
            string expected=point switch{"first"=>"first,second,last","last"=>"last,first,second","empty"=>"last,first",
                "changed"=>"second,last","error"=>"",_=>"second,last,first"};
            Confirm(string.Join(",",trace)==expected,point+":"+string.Join(",",trace));
            Confirm(batch.All(x=>x.unitCount==1&&ps.Append(s).Sum(p=>p.childItems.Count(y=>y==x))==1),"conservation");
            Confirm(ArrangeUndo.RetainedItems==0&&PostInsertArrange.PendingCount==0&&SmartInsertController.PendingCount==0,"no phantom jobs");
            Confirm(!GroupPlacementGuard.InGroup&&PageRouteGesture.Active==null,"drop retired");
            if(fail)Attempt(all,false,true);
            Console.WriteLine($"EDGE PASS {checks} {point} accepted={string.Join(",",trace)}");return;
        }
        for(int i=0;i<5;i++)Attempt(all,false,true);
        Confirm(!GroupPlacementGuard.Lines().Any(),"no evidence");
        Attempt(all,true,true);
        bool ambiguous=variant=="ambiguous";
        Confirm(GroupPlacementGuard.Lines().First().Contains(ambiguous?"未能确定":"Peer"),"only provable provider");
        Attempt(all,false,ambiguous);
        Attempt(new[]{"first","other"},false,true);
        Attempt(all,false,true,true);
        Confirm(!GroupPlacementGuard.Lines().First().Contains("Twin")&&GroupPlacementGuard.Notice(0)=="","no bystander or popup");
        Console.WriteLine("HANDOFF PASS "+checks+" "+string.Join(" | ",GroupPlacementGuard.Lines()));
    }

    public static int Run85()
    {
        var h=new Harmony("sia.regression.85");var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            Application.version="1.0.1.5";Application.systemLanguage=SystemLanguage.ChineseSimplified;
            Application.isFocused=true;
            foreach(var t in new[]{typeof(PageRouteGroupDrop),typeof(PageRouteSingleDrop),typeof(PageRouteNativeSlot),typeof(SmartInsertGroupDrop),
                typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),
                typeof(PostInsertNativeAccept),typeof(PostInsertGroupGesture)})
                h.CreateClassProcessor(t).Patch();
            h.Patch(AccessTools.Method(typeof(InventorySortHelper),"CanSort"),prefix:new HarmonyMethod(typeof(GroupMatrix),nameof(DenyStash)));
            string mode=Environment.GetEnvironmentVariable("SIA_MATRIX_CASE")??"";
            if(mode=="protection")Protection();else AdversarialDrop(mode);
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
        finally{mod.OnDisable();}
    }
}
public static class Placement85Checks {public static int Run()=>GroupMatrix.Run85();}
#endif
