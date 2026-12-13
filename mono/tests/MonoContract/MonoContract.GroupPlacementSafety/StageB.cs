#if GROUP_CANDIDATE
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using System.Reflection;
using UnityEngine;

public static partial class GroupMatrix
{
    private static int checks;
    private static void Confirm(bool success,string label)
    {
        if(!success)throw new Exception(label+" | "+string.Join(";",MelonLogger.Lines.TakeLast(4)));
        checks++;
    }

    internal static int Extra()
    {
        var h=new Harmony("sia.offline.contract");
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            Application.version="1.0.1.5";Application.systemLanguage=SystemLanguage.ChineseSimplified;
            Application.isFocused=true;
            foreach(var t in new[]{typeof(PageRouteGroupDrop),typeof(PageRouteSingleDrop),typeof(PageRouteNativeSlot),
                typeof(SmartInsertGroupDrop),typeof(SmartInsertSingleDrop),typeof(SmartInsertSplitBegin),
                typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),typeof(SmartInsertDragStart),
                typeof(PostInsertNativeAccept),typeof(PostInsertGroupGesture),typeof(PostInsertSingleGesture)})
                h.CreateClassProcessor(t).Patch();
            string mode=Environment.GetEnvironmentVariable("SIA_MATRIX_CASE")??"";
            if(mode.StartsWith("peer"))return PeerCase(mode);
            foreach(string entry in new[]{"icon","facility"})
            {
                foreach(string fault in new[]{"first","middle","last","after","merge","no-fit","cancel","recovery-failed","modified","none"})
                    Batch(entry,fault,3);
                foreach(int n in new[]{32,256,257})Batch(entry,"large",n);
                Batch(entry,"stress",5);
            }
            Console.WriteLine("EXTRA PASS "+checks);return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{mod.OnDisable();}
    }

    private static (GameGridInventory Source,GameItemElement Owner,GameGridInventory[] Pages) Scene(int n,bool facility,int count=2)
    {
        SmartInsertController.Cancel();PostInsertArrange.Clear();ArrangeUndo.Clear();
        SmartInsertFeedback.Cancel();SmartInsertFeedback.ClearFacilityFailure();
        DropGestureLifetime.Clear();MelonLogger.Lines.Clear();Time.frameCount++;
        MelonCoroutines.Jobs.Clear();Time.unscaledDeltaTime=1f/60f;
        SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetBatchPageRoom(false);
        SettingsRuntime.SetReferenceTabNames(false);SettingsRuntime.SetAutoInsert(false);
        SettingsRuntime.SetIncludeHiddenPages(false);SettingsRuntime.SetArrangeAfterInsert(false);
        SettingsRuntime.SetInsertStatus(false);
        WindowsHandler.current=new();OverlayHandler.current=new();
        var src=new GameGridInventory(Math.Max(n+2,10),4);
        var owner=Make(facility?"hypertech_bay":"storage",n+1,3,1,1,1,1,"STORAGE");
        src.Add(owner);
        WindowsHandler.current.visibleWindows.Add(new(){Visible=true,childElement=src});
        var tabs=new MachineryTabs{selected=0};
        var pages=Enumerable.Range(0,count).Select(_=>new GameGridInventory(24,20){Owner=owner}).ToArray();
        tabs.Tabs.AddRange(pages);
        var row=new MachineryPanelRow{searchUsingPriority=facility};
        row.Panels["storage"]=new MachineryPanel("storage",tabs);
        owner.contentWindow=new PixelWindow{Visible=false,childElement=row};owner.children.Add(owner.contentWindow);
        RenderHandler.RaycastItem=owner;RenderHandler.RaycastInventory=null;MachineryTabs.DropTarget=null;
        return (src,owner,pages);
    }
    private static void Drain()
    {
        SmartInsertController.Tick();
        int ticks=0;
        foreach(var work in MelonCoroutines.Jobs.ToArray())
            while(work.MoveNext()){Time.frameCount++;if(++ticks>50000)throw new Exception("timeout");if(ticks%4==0)Thread.Sleep(1);}
        MelonCoroutines.Jobs.Clear();SmartInsertController.DrainRouteFallbacks();
    }
    private static void Batch(string entry,string fault,int n)
    {
        var (source,owner,pages)=Scene(n,entry=="facility",fault=="stress"?20:2);
        var xs=Enumerable.Range(0,n).Select(i=>Make("medical",i,0,1,1,1,fault=="merge"?8:1)).ToArray();
        foreach(var item in xs)source.Add(item);
        if(fault=="stress")
            foreach(var page in pages)
                for(int k=0;k<150;k++)page.Add(Make(k==0?"medical":"stock",k%24,k/24));
        else pages[1].Add(Make("medical",23,19,1,1,fault=="merge"?7:1,fault=="merge"?8:1));
        if(fault=="no-fit")foreach(var page in pages)page.InsertAllowed=false;
        var all=new[]{source}.Concat(pages).ToArray();
        var before=all.SelectMany(p=>p.childItems).ToDictionary(x=>x,x=>(x.parentInventory,x.unitCount,pose:UndoInventory.Geometry(x.modifiedShape)));
        bool Same()=>before.Count==all.Sum(p=>p.childItems.Count)&&all.SelectMany(p=>p.childItems).All(x=>before.TryGetValue(x,out var was)&&
            ReferenceEquals(x.parentInventory,was.parentInventory)&&x.unitCount==was.unitCount&&UndoInventory.Geometry(x.modifiedShape)==was.pose);
        var g=ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
        g.selectedItems.AddRange(xs);
        g.StartGroupDrag();
        int index=0,replayed=0;
        bool injected=false,reverted=false;
        int at=fault switch{"first"=>1,"middle"=>2,"last"=>3,"after"=>2,"merge"=>1,"recovery-failed"=>2,_=>0};
        foreach(var page in pages)
        {
            void Hit(GameItem item)
            {
                if(++index!=at||injected)return;
                injected=true;
                if(fault=="recovery-failed")source.RejectAccept=true;
                throw new InvalidOperationException("offline-fault-"+fault);
            }
            if(fault=="after")page.AfterAccept=Hit;else page.BeforeAccept=Hit;
        }
        GameItem.RouteFixtureSearchProbe=(_,_)=>{if(injected&&replayed++==0)reverted=Same();};
        PageRouteGesture? observed=null;
        g.NativeDropAction=()=>{observed=PageRouteGesture.Active;foreach(var x in xs)GraphUtils.TryAcceptAll(owner,x,-1);};
        var timer=System.Diagnostics.Stopwatch.StartNew();
        g.EndGroupDrag();ItemMultiSelectHandler.current=null;
        if(fault=="cancel")SmartInsertController.Cancel("cancel-test");
        Drain();timer.Stop();GameItem.RouteFixtureSearchProbe=null;
        if(at>0)Confirm(injected,fault+" injected");
        if(fault=="recovery-failed")
        {
            Confirm(replayed==0&&ArrangeUndo.RetainedItems==0,"unsafe recovery suppressed");
            Console.WriteLine("FAULT "+entry+" unverified no-repeat");return;
        }
        if(at>0)Confirm(reverted&&replayed==n,"restored before native replay "+fault+" "+replayed);
        Confirm(all.SelectMany(p=>p.childItems).Sum(x=>x.unitCount)==before.Values.Sum(x=>x.unitCount),"units");
        if(fault=="no-fit")Confirm(Same(),"native refuses");
        if(fault=="modified")
        {
            xs[1].unitCount++;
            var pos=xs.Select(x=>x.parentInventory).ToArray();
            ArrangeUndo.StartLatest();Drain();
            Confirm(xs.All(x=>pages.Contains(x.parentInventory))&&pos.SequenceEqual(xs.Select(x=>x.parentInventory)),"modified undo no write");
        }
        if(fault is "none" or "large" or "stress")
        {
            Confirm(xs.All(x=>pages.Contains(x.parentInventory)),fault+" all");
            Confirm((observed?.PlanningSpent??0)<=50000000,"planning bound");
            if(n==257)Confirm(observed==null,"257 native");
            if(ArrangeUndo.RetainedItems>0)
            {
                Confirm(ArrangeUndo.StartLatest(),"undo");Drain();Confirm(Same()&&ArrangeUndo.RetainedItems==0,"one undo");
            }
        }
        Console.WriteLine($"EXTRA {entry} {fault} n={n} pages={pages.Length} ms={timer.Elapsed.TotalMilliseconds:F2} planningNs={observed?.PlanningSpent} replay={replayed}");
    }

    private static int PeerCase(string mode)
    {
        var foreign=Assembly.LoadFrom(Environment.GetEnvironmentVariable("SIA_FIXTURE_PEER")!).GetType("ThirdParty")!;
        var target=AccessTools.Method(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),new[]{typeof(GameItem)});
        var h=new Harmony("offline.peer");
        h.Patch(target,prefix:new HarmonyMethod(foreign,"First"){priority=400});
        if(mode=="peer-ambiguous")
        {
            var twin=Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(foreign.Assembly.Location)!,"PeerTwin.dll")).GetType("ThirdParty")!;
            new Harmony("offline.other").Patch(target,prefix:new HarmonyMethod(twin,"Second"){priority=400});
        }
        for(int k=0;k<2;k++)
        {
            var (src,owner,pages)=Scene(2,false);
            var x=Make("medical",0,0,1,1,2,5);src.Add(x);
            pages[1].Add(Make("medical",4,0));
            if(mode=="peer-part")pages[0].Add(Make("medical",1,1,1,1,4,5));
            SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
            SettingsRuntime.SetArrangeAfterInsert(true);
            if(mode=="peer-group")
            {
                var y=Make("supply",1,0);src.Add(y);
                var g=ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
                g.selectedItems.AddRange(new[]{x,y});g.StartGroupDrag();
                g.NativeDropAction=()=>{foreach(var item in new[]{x,y})GraphUtils.TryAcceptAll(owner,item,-1);};
                g.EndGroupDrag();ItemMultiSelectHandler.current=null;
                Confirm(SmartInsertController.PendingCount==1&&!GroupPlacementGuard.Lines().Any(),"allowing peer retains group routing");
                Drain();
                Confirm(x.parentInventory==pages[1]&&pages.Contains(y.parentInventory)&&
                    !GroupPlacementGuard.Lines().Any(),"allowing peer preserves same-item destination and no handoff");
            }
            else
            {
                var drag=ItemMouseDragHandler.current=new(){currentItem=x,lastItem=owner,currentRemove=2,IsDraggingItem=true,
                    NativeDropAction=()=>GraphUtils.TryAcceptAll(owner,x,2)};
                drag.StartDrag();
                try{drag.EndDrag();}catch(Exception ex) when(mode=="peer-error"&&ex.Message.Contains("peer failure")){}
                ItemMouseDragHandler.current=null;
                if(mode is "peer-pass" or "peer-late")Confirm(SmartInsertController.PendingCount==1,"pass retained");
                else Confirm(SmartInsertController.PendingCount==0&&PostInsertArrange.PendingCount==0,"no duplicate job");
            }
            Drain();
            string notice=GroupPlacementGuard.Notice(SmartInsertFeedback.Now+k*100);
            Console.WriteLine($"PEER {mode} repeat={k} source={x.unitCount} position={Array.IndexOf(pages,x.parentInventory)} notice={notice} copy={GroupPlacementGuard.Detail}");
            Confirm((notice.Length==0)==(k==1||mode is "peer-group" or "peer-pass"),"first only");
            if(mode=="peer-pass")Confirm(x.parentInventory==pages[1],"same type");
            if(k==0&&mode=="peer-ambiguous")Confirm(notice==GroupPlacementGuard.Copy("EXT-UNKNOWN").Current,"anonymous");
            if(k==0&&mode=="peer-part")Confirm(notice.Contains("部分物品")&&x.unitCount==1,"partial");
            if(k==0&&mode is "peer-late" or "peer-error" or "peer-refused")Confirm(notice.Contains("核对"),"receipt");
        }
        Console.WriteLine("PEER PASS "+mode+" "+string.Join("/",GroupPlacementGuard.Lines()));return 0;
    }
}
public static class Extras {public static int Run()=>GroupMatrix.Extra();}
#endif
