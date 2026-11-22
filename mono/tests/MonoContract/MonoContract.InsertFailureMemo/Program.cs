using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class InsertFailureMemoChecks
{
    public static int Run()
    {
        var harmony=new Harmony("sia.insert-no-layout.contract");
        int asserts=0,serial=83000,workers=0,misses=0,hits=0;
        void Check(bool condition,string label)
        {
            asserts++;
            if(!condition)throw new InvalidOperationException(label+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(6)));
        }
        try
        {
            string Route(InsertFailureScope scope=InsertFailureScope.SpecifiedTab,bool keep=false,bool orientation=false,int rev=1,
                Cell? anchor=null,string[]? requests=null,string[]? pages=null,string version=InsertFailureFingerprint.AlgorithmVersion)
                =>InsertFailureFingerprint.Route(scope,keep,orientation,rev,anchor,pages??new[]{"p1","p2"},
                    requests??new[]{"box:2","box:2","dot:1"},version);
            string route=Route();
            Check(route==Route(),"equivalent keys stable");
            Check(route!=Route(scope:InsertFailureScope.ContainerIcon)&&route!=Route(scope:InsertFailureScope.Open),"A/B/open keys distinct");
            Check(route!=Route(keep:true)&&route!=Route(orientation:true)&&route!=Route(rev:2),"configuration included");
            Check(route!=Route(version:"old")&&route!=Route(anchor:new Cell(1,1)),"version and explicit anchor included");
            Check(route!=Route(requests:new[]{"box:2","dot:1"})&&route!=Route(requests:new[]{"box:3","box:2","dot:1"}),
                "multiplicity and quantity matter");
            Check(route!=Route(requests:new[]{"dot:1","box:2","box:2"})&&route!=Route(pages:new[]{"p2","p1"}),
                "order-sensitive ties are not conflated");
            var fifo=new InsertFailureFifo();
            InsertFailureKey Key(int n)=>new(route,n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            for(int i=0;i<InsertFailureFifo.Capacity;i++)fifo.RememberNoLayout(Key(i));
            Check(fifo.Count==32&&fifo.HasRoute(route)&&fifo.Contains(Key(0)),"only 32 records");
            fifo.RememberNoLayout(Key(0));
            fifo.RememberNoLayout(Key(32));
            Check(fifo.Count==32&&!fifo.Contains(Key(0))&&fifo.Contains(Key(1))&&fifo.Contains(Key(32)),
                "hits and duplicate remembers never promote FIFO position");
            fifo.Clear();Check(fifo.Count==0&&!fifo.HasRoute(route),"clear removes route and contents");

            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),
                typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch)})
                harmony.CreateClassProcessor(patch).Patch();
            GameItemElement Item(string id,int w,int h,int x=0,int y=0)=>new()
                {identifier=id,Name=id,uniqueId=++serial,unitCount=1,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
            void Fill(GameGridInventory inv)
            {
                for(int z=0;z<4;z++)inv.Add(Item("resident-"+z,1,1,z%2,z/2));
            }
            string Pose(GameGridInventory grid)=>string.Join("|",grid.childItems.Select(i=>
                i.identifier+":"+i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)));
            DirectoryMaster.Factory=id=>Item(id,1,1);
            foreach(var scope in new[]{InsertFailureScope.Open,InsertFailureScope.SpecifiedTab,InsertFailureScope.ContainerIcon})
            {
                SmartInsertController.Cancel();InsertFailureMemo.Cache.Clear();ArrangeUndo.Clear();
                SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
                SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetShortcutPreserve(false);
                var src=new GameGridInventory(8,8);
                var target=new GameGridInventory(2,2);
                var other=new GameGridInventory(2,2);
                var owner=Item("cabinet",1,1,7,7);src.Add(owner);
                var incoming=Item("incoming",2,2);src.Add(incoming);
                Fill(target);Fill(other);
                var tabs=new MachineryTabs{selected=0};tabs.Tabs.Add(other);tabs.Tabs.Add(target);
                target.Owner=other.Owner=owner;
                var row=new MachineryPanelRow();row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};
                WindowsHandler.current=new();
                WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=src});
                if(scope==InsertFailureScope.Open)WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=target});
                ModHelper.InterceptBackground=work=>{workers++;Task.Run(()=>work(default)).GetAwaiter().GetResult();return true;};
                void Drop()
                {
                    RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;ItemMultiSelectHandler.current=null;
                    MachineryTabs.DropTarget=scope==InsertFailureScope.SpecifiedTab?target:null;
                    ItemMouseDragHandler.current=new(){currentItem=incoming,currentRemove=incoming.unitCount,
                        lastInventory=scope==InsertFailureScope.Open?target:null,lastItem=scope==InsertFailureScope.ContainerIcon?owner:null,IsDraggingItem=true};
                    ItemMouseDragHandler.current.EndDrag();SmartInsertController.Tick();MelonCoroutines.Drain();
                }
                void Fail(bool hit,string label)
                {
                    string before=Pose(src)+Pose(target)+Pose(other);int n=workers;
                    Drop();
                    Check(SmartInsertController.LastOutcome=="no-layout"&&Pose(src)+Pose(target)+Pose(other)==before&&
                          ReferenceEquals(incoming.parentInventory,src),scope+" same failure/state/transfer "+label);
                    Check(!(ArrangeUndo.Route(target,out var targetUndo)&&targetUndo)&&!(ArrangeUndo.Route(other,out var otherUndo)&&otherUndo),"failure creates no undo");
                    Check(hit?workers==n:workers>n,scope+" solver "+label+" before="+n+" after="+workers);
                    if(hit)hits++;else misses++;
                }
                Fail(false,"uncached");
                Check(InsertFailureMemo.Cache.Count==1,"first genuine no-layout admitted");
                Fail(true,"unchanged retry");
                target.childItems[0].unitCount++;
                Fail(false,"changed receiving page");
                Fail(true,"new content retry");
                incoming.unitCount++;
                Fail(false,"changed requested units");
                Fail(true,"new request retry");
                src.Add(Item("source-only changed",1,1,5));
                Fail(false,"changed source page");
                if(scope==InsertFailureScope.ContainerIcon)
                {
                    other.childItems[0].unitCount++;
                    Fail(false,"changed secondary tab");
                    Fail(true,"new secondary-tab fingerprint retry");
                }
                SettingsRuntime.SetDefaultOrientation(true);
                Fail(false,"orientation setting changed");
                SettingsRuntime.SetDefaultOrientation(false);
                foreach(var item in target.childItems)item.parentInventory=null;
                target.childItems.Clear();
                foreach(var item in other.childItems)item.parentInventory=null;
                other.childItems.Clear();
                int count=InsertFailureMemo.Cache.Count;
                Drop();
                Check(!ReferenceEquals(incoming.parentInventory,src)&&InsertFailureMemo.Cache.Count==count,
                    scope+" freeing cells bypasses failure cache and success is not remembered");
                Check(ArrangeUndo.StartLatest(),"successful transfer has undo");MelonCoroutines.Drain();
                Check(ReferenceEquals(incoming.parentInventory,src),"successful transfer still undoes back to source");
            }
            Console.WriteLine($"INSERT_FAILURE_MEMO PASS checks={asserts} capacity=32 caughtMisses={misses} actualHits={hits} matchingOutcomeLayoutTransferUndo=True openAAndB=True");
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
        finally{ModHelper.InterceptBackground=null;harmony.UnpatchAll(harmony.Id);}
    }
}
