using System.Collections;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public sealed class ProjectionGrid:GameGridInventory {}

public static class PostInsertArrangeChecks
{
    public static int Run()
    {
        var harmony=new Harmony("codex.sia.post-insert.contract");
        try
        {
            foreach(var patch in new[]{typeof(PostInsertNativeAccept),typeof(PostInsertSingleGesture),typeof(PostInsertGroupGesture),typeof(PostInsertQuickGesture),
                typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(NativeInsertUndoCapture)})
                harmony.CreateClassProcessor(patch).Patch();
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            int checks=0,id=89000;
            void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
            GameItem Item(string name,int x=0,int y=0,int count=1)=>new(){identifier=name,Name=name,uniqueId=++id,unitCount=count,modifiedShape=GridShape.Rect(1,1,x,y),itemTypes=new(){"MATERIAL"}};
            string Pose(GameGridInventory grid)=>string.Join("|",grid.childItems.OrderBy(x=>x.uniqueId).Select(x=>x.uniqueId+":"+x.unitCount+":"+UndoInventory.Geometry(x.modifiedShape)));
            void Visible(params GameGridInventory[] grids){WindowsHandler.current=new();foreach(var g in grids)WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=g});}
            (GameGridInventory source,GameGridInventory target,GameItem incoming) Scenario(bool open=false)
            {
                var source=new GameGridInventory(9,6);var target=new GameGridInventory(9,6);var incoming=Item("nutrifruit",3,2);
                source.Add(incoming);target.Add(Item("nutrifruit",8,5));target.Add(Item("tool",7,4));
                if(open)Visible(source,target);else{Visible(source);target.handler.gameObject.SetActive(false);}
                return (source,target,incoming);
            }
            void Drop(GameItem item,Action native)
            {
                ItemMouseDragHandler.current=new(){currentItem=item,IsDraggingItem=true,NativeDropAction=native};
                ItemMouseDragHandler.current.EndDrag();ItemMouseDragHandler.current=null;
            }
            void Transfer(GameGridInventory grid,GameItem item,int x=5,int y=3,int amount=1)
            {
                var shape=GridShape.Rect(1,1,x,y);
                if(grid.TryInventorySlot(item,amount,shape,item.state).TryAcceptOnce(amount)!=amount)
                    throw new Exception("native fixture did not perform expected transfer");
            }
            void Pump()
            {
                for(int i=0;i<12;i++)
                {
                    PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
                    MelonCoroutines.Drain();
                    if(PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active)return;
                }
                throw new Exception("queue did not drain");
            }
            int Requests()=>MelonLogger.Lines.Count(s=>s.StartsWith("Smart arrange request:",StringComparison.Ordinal));
            void Reset()
            {
                PostInsertArrange.Clear();SmartInsertController.Cancel();ArrangeUndo.Clear();SettingsRuntime.Gui!.Close();
                SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetShortcutPreserve(false);
                SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetArrangeAfterInsert(true);SettingsRuntime.SetNotifications(false);
                Application.isFocused=true;ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;MelonLogger.Lines.Clear();
                RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;
            }

            Check(!SettingsRuntime.ArrangeAfterInsert&&SettingsRuntime.AfterInsertContainers&&SettingsRuntime.AfterInsertInventory,"fresh defaults: master off, both scopes on");
            var off=Scenario();Drop(off.incoming,()=>Transfer(off.target,off.incoming));Pump();
            Check(ReferenceEquals(off.incoming.parentInventory,off.target)&&Requests()==0&&PostInsertArrange.PendingCount==0,"default off is native-only");

            var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
            config.Saved["ArrangeAfterSuccessfulInsert"]="True";
            config.Saved.Remove("ArrangeAfterInsertContainers");config.Saved.Remove("ArrangeAfterInsertInventory");
            SettingsRuntime.Initialize(config);
            Check(SettingsRuntime.ArrangeAfterInsert&&SettingsRuntime.AfterInsertContainers&&SettingsRuntime.AfterInsertInventory,"older enabled profile keeps both scopes");
            foreach(bool containers in new[]{false,true})
            foreach(bool inventory in new[]{false,true})
            foreach(bool isMain in new[]{false,true})
            {
                Reset();var scope=Scenario();
                EmporiumEntry.Instance=new(){invElement=isMain?scope.target:new GameGridInventory(9,6)};
                if(!isMain)scope.target.Owner=Item("page_owner");
                SettingsRuntime.SetAfterInsertContainers(containers);SettingsRuntime.SetAfterInsertInventory(inventory);
                bool expected=isMain?inventory:containers;
                Drop(scope.incoming,()=>Transfer(scope.target,scope.incoming));
                Check(ReferenceEquals(scope.incoming.parentInventory,scope.target)&&PostInsertArrange.PendingCount==(expected?1:0),"scope controls queue only");
                Pump();Check(Requests()==(expected?1:0),"scope controls sorting only");
            }
            Reset();var queued=Scenario();EmporiumEntry.Instance=new(){invElement=queued.target};
            Drop(queued.incoming,()=>Transfer(queued.target,queued.incoming));
            SettingsRuntime.SetAfterInsertInventory(false);Pump();
            Check(Requests()==0&&ReferenceEquals(queued.incoming.parentInventory,queued.target),"disabling a queued scope keeps the native deposit");
            SettingsRuntime.SetAfterInsertInventory(true);EmporiumEntry.Instance=null;

            foreach(bool open in new[]{false,true})
            {
                Reset();var s=Scenario(open);
                var bystander=new GameGridInventory(9,6);bystander.Add(Item("nutrifruit",8,5));string unrelated=Pose(bystander);
                Drop(s.incoming,()=>Transfer(s.target,s.incoming));string accepted=Pose(s.target);
                Check(PostInsertArrange.PendingCount==1&&Requests()==0,"native accept enqueues exactly its actual receiving grid");
                PostInsertArrange.Tick(SmartInsertFeedback.Now);Check(!PostInsertArrange.Active,"quiet window does not block or start a sort immediately");
                Pump();
                Check(Requests()==1&&Pose(s.target)!=accepted&&Pose(bystander)==unrelated,"sort succeeds without changing other inventories");
                Check(OpenInventories.Contains(s.target)==open,"closed inventory not opened by automatic sorting");
                Check(ArrangeFeedback.CurrentNotice==null,"no per-target automatic toast");
                Check(ArrangeUndo.Start(s.target),"existing undo can reach layout record");MelonCoroutines.Drain();
                Check(Pose(s.target)==accepted&&ReferenceEquals(s.incoming.parentInventory,s.target)&&s.source.childItems.Count==0,"undo restores layout after native admission without transferring back");
            }

            Reset();var tabs=Scenario();var page1=new GameGridInventory(9,6);
            for(int i=0;i<4;i++)page1.Add(Item("nutrifruit",i,1));
            page1.Add(Item("tool",7,5));
            var sharedOwner=Item("cabinet");page1.Owner=tabs.target.Owner=sharedOwner;var pageOneBefore=Pose(page1);
            Visible(tabs.source,page1);
            var second=Item("nutrifruit",6,1);tabs.source.Add(second);
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true,NativeDropAction=()=>{Transfer(tabs.target,tabs.incoming,4,3);Transfer(tabs.target,second,5,3);}};
            ItemMultiSelectHandler.current.selectedItems.AddRange(new[]{tabs.incoming,second});
            ItemMultiSelectHandler.current.EndGroupDrag();
            Check(PostInsertArrange.PendingCount==1,"group merge on actual hidden second grid");
            Pump();Check(Requests()==1&&Pose(page1)==pageOneBefore&&tabs.target.childItems.Count==4&&tabs.source.childItems.Count==0,"hidden second page only; first page unchanged");

            Reset();var burst=Scenario();var other=Item("nutrifruit",5,2);burst.source.Add(other);
            Drop(burst.incoming,()=>Transfer(burst.target,burst.incoming,4,3));
            Drop(other,()=>Transfer(burst.target,other,5,3));
            Check(PostInsertArrange.PendingCount==1,"two quick deposits debounce to one job");Pump();Check(Requests()==1,"one sort per burst");

            int CompletedSearches()=>MelonLogger.Lines.Count(s=>s.StartsWith("Smart arrange search complete:",StringComparison.Ordinal));
            Queue<Action<CancellationToken>> held=new();
            IEnumerator BeginHeldSolve()
            {
                held.Clear();ModHelper.InterceptBackground=work=>{held.Enqueue(work);return true;};
                PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
                var routine=MelonCoroutines.Jobs.Single();
                void AdvanceToWorker()
                {
                    for(int i=0;i<128&&held.Count==0;i++)if(!routine.MoveNext())break;
                    Check(held.Count==1,"automatic solver is awaiting exactly one worker");
                }
                AdvanceToWorker();
                RunHeld();
                AdvanceToWorker();
                return routine;
            }
            void RunHeld()
            {
                var worker=held.Dequeue();
                Task.Run(()=>worker(default)).GetAwaiter().GetResult();
            }

            foreach(int count in Enumerable.Range(2,5))
            {
                string Sequence(bool outstanding)
                {
                    Reset();id=190000;
                    var scenario=Scenario(true);
                    var incoming=new[]{scenario.incoming}.Concat(Enumerable.Range(1,count-1).Select(i=>Item(i%2==0?"nutrifruit":"tool",i,2))).ToArray();
                    foreach(var item in incoming.Skip(1))scenario.source.Add(item);
                    var notTouched=new GameGridInventory(9,6);notTouched.Add(Item("other",8,5));
                    string untouched=Pose(notTouched);
                    Drop(incoming[0],()=>Transfer(scenario.target,incoming[0],0,3));
                    IEnumerator? oldRoutine=outstanding?BeginHeldSolve():null;
                    for(int i=1;i<incoming.Length;i++)
                    {
                        int x=i;var item=incoming[i];Drop(item,()=>Transfer(scenario.target,item,x,3));
                    }
                    string finalNative=Pose(scenario.target);
                    Check(PostInsertArrange.PendingCount==1,"latest same-page job replaces 2–6 pending deposits");
                    if(oldRoutine!=null)
                    {
                        RunHeld();ModHelper.InterceptBackground=null;
                        MelonCoroutines.Drain();
                        Check(MelonLogger.Lines.Any(l=>l.Contains("Background solver was cancelled."))&&
                            scenario.target.Validations==0&&Pose(scenario.target)==finalNative,"continued deposit cancels the old worker before any commit");
                    }
                    Pump();
                    Check(CompletedSearches()==1&&scenario.target.Validations==1&&Pose(notTouched)==untouched&&
                        scenario.target.childItems.Count==count+2&&scenario.source.childItems.Count==0,"exactly one final-state commit across a burst");
                    string result=Pose(scenario.target);
                    Check(ArrangeUndo.Start(scenario.target),"one coalesced layout undo");MelonCoroutines.Drain();
                    Check(Pose(scenario.target)==finalNative&&scenario.source.childItems.Count==0,"coalesced undo keeps all deposits");
                    Check(!ArrangeUndo.Start(scenario.target),"no extra undo entry from a superseded attempt");
                    return result;
                }
                Check(Sequence(false)==Sequence(true),"final layout independent of whether prior preparation reached solve, count="+count);
            }

            foreach(string change in new[]{"pose","amount","membership","mask","nonthermal-tag","result-ready"})
            {
                Reset();var pending=Scenario(true);
                Drop(pending.incoming,()=>Transfer(pending.target,pending.incoming));
                var routine=BeginHeldSolve();
                if(change=="result-ready")RunHeld();
                switch(change)
                {
                    case "pose":
                    case "result-ready":pending.incoming.modifiedShape.minX=6;break;
                    case "amount":pending.incoming.unitCount++;break;
                    case "membership":pending.target.Add(Item("external",4,5));break;
                    case "mask":pending.target.inventoryShape.Disabled.Add((0,5));break;
                    case "nonthermal-tag":pending.incoming.state.dict["TEST_STATE"]=new(){identifier="TEST_STATE",valueEnabled=true,valueInt=1};break;
                }
                var changed=Pose(pending.target);
                routine.MoveNext(); // Observe the change on the first main-thread resume.
                if(held.Count!=0)RunHeld();
                ModHelper.InterceptBackground=null;
                MelonCoroutines.Drain();Pump();
                string outcome=change=="result-ready"?"candidate discarded.":"Background solver was cancelled.";
                Check(MelonLogger.Lines.Any(l=>l.Contains(outcome))&&CompletedSearches()==0&&
                    pending.target.Validations==0&&Pose(pending.target)==changed,"stale "+change+" is cancelled before native validation or commit");
                Check(!ArrangeUndo.Start(pending.target),"stale "+change+" creates no undo");
            }

            Reset();var stock=Scenario();var receiver=stock.target.childItems[0];receiver.StackLimit=10;stock.incoming.unitCount=7;
            Drop(stock.incoming,()=>{if(receiver.GetStackSlot(stock.incoming).TryAcceptOnce(3)!=3)throw new Exception("stack fixture");});
            Check(PostInsertArrange.PendingCount==1&&stock.incoming.unitCount==4&&receiver.unitCount==4,"confirmed partial stack triggers; remainder stays at source");
            string stacked=Pose(stock.target);Pump();
            Check(ArrangeUndo.Start(stock.target),"stack deposit followed by layout undo");MelonCoroutines.Drain();
            Check(Pose(stock.target)==stacked&&stock.incoming.unitCount==4&&receiver.unitCount==4,"layout undo never splits a successful native stack");

            Reset();var partial=Scenario();partial.incoming.unitCount=6;
            DirectoryMaster.Factory=name=>Item(name);
            Drop(partial.incoming,()=>Transfer(partial.target,partial.incoming,5,3,2));Pump();
            Check(Requests()==1&&partial.source.childItems.Single().unitCount==4&&partial.target.childItems.Sum(x=>x.unitCount)==4,"split admission sorted; remainder and destination amounts conserved");

            Reset();var pages=Scenario();var projected=new ProjectionGrid();projected.Add(Item("tool",1,1));
            Drop(pages.incoming,()=>Transfer(projected,pages.incoming,2,2));Pump();
            Check(Requests()==0&&ReferenceEquals(pages.incoming.parentInventory,projected),"unknown projected inventory type preserves native deposit without sorting");

            Reset();var switchOff=Scenario();Drop(switchOff.incoming,()=>Transfer(switchOff.target,switchOff.incoming));
            PostInsertArrange.Tick(SmartInsertFeedback.Now+1);SettingsRuntime.SetArrangeAfterInsert(false);
            string switched=Pose(switchOff.target);MelonCoroutines.Drain();Pump();
            Check(Pose(switchOff.target)==switched&&Requests()==0,"switch off cancels scheduled work without rewinding deposit");

            Reset();var large=new GameGridInventory(40,20);large.handler.gameObject.SetActive(false);
            var largeSource=new GameGridInventory(9,6);var arrivals=Enumerable.Range(0,8).Select(i=>Item("nutrifruit",i,2)).ToArray();
            foreach(var arrival in arrivals)largeSource.Add(arrival);
            for(int i=0;i<100;i++)large.Add(Item("material",i%40,i/40));
            Visible(largeSource);
            for(int i=0;i<arrivals.Length;i++){int x=i;Drop(arrivals[x],()=>Transfer(large,arrivals[x],x,10));}
            Check(PostInsertArrange.PendingCount==1,"800-cell closed native grid: eight deposits coalesce");
            Pump();Check(Requests()==1&&large.childItems.Count==108&&largeSource.childItems.Count==0,"800-cell scenario retains membership and executes only once");
            Check(!OpenInventories.Contains(large),"large closed grid stays closed");

            Reset();var quick=Scenario();
            new ItemQuickTransferHandler{currentItem=quick.incoming,isQuickTransfer=true,Transfer=()=>Transfer(quick.target,quick.incoming)}.OnEventRelease(new HashSet<KeyCode>());
            Pump();Check(Requests()==1,"verified native quick-transfer scope uses actual accepted destination");

            Reset();var rejected=Scenario();
            Drop(rejected.incoming,()=>{var slot=new SlotMarker{item=rejected.incoming,inventory=rejected.target};Check(slot.TryAcceptOnce()==0,"native reject");});
            Drop(rejected.incoming,()=>Transfer(rejected.source,rejected.incoming,4,4));
            var unrelatedItem=Item("unrelated",6,1);rejected.source.Add(unrelatedItem);
            Drop(rejected.incoming,()=>Transfer(rejected.target,unrelatedItem));
            var machineOutput=Item("other",6,2);rejected.source.Add(machineOutput);Transfer(rejected.target,machineOutput,6,2);
            Check(PostInsertArrange.PendingCount==0&&Requests()==0,"reject, same inventory, unrelated callback and non-player changes do not trigger");

            Reset();var preserve=Scenario();SettingsRuntime.SetShortcutPreserve(true);
            var battery=Item("battery",7,1);battery.itemTypes.Add("ENERGY_CELL");preserve.target.Add(battery);
            string fixedPose=UndoInventory.Geometry(battery.modifiedShape);
            Drop(preserve.incoming,()=>Transfer(preserve.target,preserve.incoming));Pump();
            Check(Requests()==1&&UndoInventory.Geometry(battery.modifiedShape)==fixedPose,"automatic uses existing preserve rules");

            Reset();var scene=Scenario();Drop(scene.incoming,()=>Transfer(scene.target,scene.incoming));string deposited=Pose(scene.target);
            SettingsRuntime.SceneChanged();Pump();
            Check(Requests()==0&&Pose(scene.target)==deposited,"scene clears queued job without undoing the native deposit");

            Reset();var headless=Scenario();var retainedHandler=headless.target.handler;headless.target.handler=null!;
            Drop(headless.incoming,()=>Transfer(headless.target,headless.incoming));
            PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
            Check(PostInsertArrange.PendingCount==1&&!PostInsertArrange.Active,"uninitialized render waits rather than forcing UI or bypassing native validation");
            headless.target.handler=retainedHandler;
            PostInsertArrange.Tick(SmartInsertFeedback.Now+2);MelonCoroutines.Drain();
            PostInsertArrange.Tick(SmartInsertFeedback.Now+3);
            Check(Requests()==1,"same target processed when native components become ready");

            Reset();var manual=Scenario();Drop(manual.incoming,()=>Transfer(manual.target,manual.incoming));
            PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
            Check(PostInsertArrange.Active&&!SmartArrangeMod.Busy,"automatic capture/solve does not take the manual busy gate");
            SmartArrangeMod.Run(manual.target);MelonCoroutines.Drain();Pump();
            Check(ArrangeFeedback.CurrentNotice?.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"manual request takes priority over automatic work");

            Reset();var interrupted=Scenario();Drop(interrupted.incoming,()=>Transfer(interrupted.target,interrupted.incoming));
            string beforeFault=Pose(interrupted.target);
            interrupted.target.OnValidate=()=>{interrupted.target.OnValidate=null;throw new InvalidOperationException("injected refresh failure");};
            Pump();
            Check(Pose(interrupted.target)==beforeFault&&ReferenceEquals(interrupted.incoming.parentInventory,interrupted.target),"failed arrangement rolls back to post-deposit geometry");
            Check(!ArrangeUndo.Start(interrupted.target),"failed auto layout does not write undo history");

            Reset();var stale=Scenario();Drop(stale.incoming,()=>Transfer(stale.target,stale.incoming));
            PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
            var run=MelonCoroutines.Jobs.Single();bool captured=false;
            for(int i=0;i<64&&!captured;i++)
            {
                if(!run.MoveNext())break;
                captured=MelonLogger.Lines.Any(s=>s.Contains("Smart arrange snapshot:"));
            }
            Check(captured,"reached immutable capture before mutation");
            stale.incoming.modifiedShape=GridShape.Rect(1,1,6,5);string latest=Pose(stale.target);
            MelonCoroutines.Drain();Pump();
            Check(Pose(stale.target)==latest&&ReferenceEquals(stale.incoming.parentInventory,stale.target),"old layout cannot overwrite newer state");

            Reset();var room=Scenario(true);SettingsRuntime.SetAutoInsert(true);
            var blocked=Item("leftover",6,3);room.source.Add(blocked);
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true,NativeDropAction=()=>Transfer(room.target,room.incoming)};
            RenderHandler.RaycastInventory=room.target;ItemMultiSelectHandler.current.selectedItems.AddRange(new[]{room.incoming,blocked});
            ItemMultiSelectHandler.current.EndGroupDrag();ItemMultiSelectHandler.current=null;
            Check(SmartInsertController.PendingCount==1&&PostInsertArrange.PendingCount==0,"room-making owns a partly accepted gesture");
            SmartInsertController.Tick();MelonCoroutines.Drain();Pump();
            Check(Requests()==0,"no second automatic layout after room-making");
            Check(ArrangeUndo.Start(room.target),"room-making undo kept");MelonCoroutines.Drain();
            Check(room.source.childItems.Contains(room.incoming)&&room.source.childItems.Contains(blocked),"existing room-making undo keeps its original transfer semantics");

            var parity=new[]
            {
                (Name:"small",Height:6,Disabled:0,Default:true,Gun:false,Fixed:false,Open:true,Layered:true),
                (Name:"300-usable",Height:16,Disabled:20,Default:true,Gun:false,Fixed:false,Open:false,Layered:true),
                (Name:"301-usable",Height:16,Disabled:19,Default:true,Gun:false,Fixed:false,Open:false,Layered:true),
                (Name:"large-gun",Height:16,Disabled:0,Default:true,Gun:true,Fixed:false,Open:false,Layered:true),
                (Name:"fixed-fallback",Height:16,Disabled:0,Default:true,Gun:false,Fixed:true,Open:true,Layered:false),
                (Name:"gun-and-fixed",Height:16,Disabled:0,Default:true,Gun:true,Fixed:true,Open:false,Layered:true),
                (Name:"vertical",Height:16,Disabled:0,Default:false,Gun:false,Fixed:false,Open:false,Layered:false)
            };
            var differences=new List<string>();
            foreach(var row in parity)
            {
                (string Input,string Output,bool Layered) Compare(bool automatic)
                {
                    Reset();SmartArrangeMod.Invalidate();SmartArrangeMod.ClearLayeredFinalResults();
                    SettingsRuntime.SetDefaultOrientation(row.Default);SettingsRuntime.SetShortcutPreserve(row.Fixed);
                    var source=new GameGridInventory(4,4);
                    var grid=new GameGridInventory(20,row.Height);
                    for(int k=0;k<row.Disabled;k++)grid.inventoryShape.Disabled.Add((k,row.Height-1));
                    GameItem Token(int n,string name,GridShape shape,string? kind=null)
                    {
                        var token=Item(name);
                        token.uniqueId=150000+n;token.modifiedShape=shape;
                        if(kind!=null)token.itemTypes.Add(kind);
                        return token;
                    }
                    var arrival=Token(0,"after-insert-arrival",GridShape.Rect(1,1));
                    source.Add(arrival);
                    for(int k=0;k<8;k++)
                        grid.Add(Token(k+1,k%2==0?"after-insert-bars":"after-insert-boxes",
                            new GridShapeBuilder(GridShape.Rect(2,k%2==0?1:2,1+k%4*4,1+k/4*3,k%2))
                                .SetFlipped(k%3==0).Build()));
                    if(row.Gun)
                        for(int k=0;k<2;k++)
                            grid.Add(Token(10+k,"after-insert-firearm",new GridShape
                            {
                                minX=k*6,minY=9,orientation=k,flipped=k!=0,BaseWidth=4,BaseHeight=2,
                                DefaultCells=new[]{(0,0),(1,0),(2,0),(3,0),(0,1)}
                            },"FIREARM"));
                    var pinned=row.Fixed?Token(20,"after-insert-battery",GridShape.Rect(2,1,16,10),"ENERGY_CELL"):null;
                    if(pinned!=null)grid.Add(pinned);
                    string? fixedBefore=pinned==null?null:UndoInventory.Geometry(pinned.modifiedShape);
                    if(row.Open||!automatic)Visible(source,grid);
                    else{Visible(source);grid.handler.gameObject.SetActive(false);}
                    if(automatic)Drop(arrival,()=>Transfer(grid,arrival,16,2));else Transfer(grid,arrival,16,2);
                    string input=Pose(grid);
                    Check(ReferenceEquals(arrival.parentInventory,grid)&&source.childItems.Count==0,"paired starting layout contains the native deposit "+row.Name);
                    Check(PostInsertArrange.PendingCount==(automatic?1:0),"only a native player gesture schedules the paired automatic test "+row.Name);
                    if(automatic)Pump();
                    else
                    {
                        SmartArrangeMod.Run(grid,row.Fixed);MelonCoroutines.Drain();
                        Check(ArrangeFeedback.CurrentNotice?.Outcome==ArrangeOutcome.Applied,"paired manual succeeds "+row.Name);
                    }
                    bool layered=Requests()==0&&MelonLogger.Lines.Any(l=>l.StartsWith("Smart arrange search complete:",StringComparison.Ordinal));
                    string output=Pose(grid);
                    Check(output!=input&&grid.Validations==1,"paired arrangement commits once "+row.Name);
                    Check(grid.childItems.All(item=>grid.CheckInventorySlotStillValid(item,item.modifiedShape,item.modifiedState)),
                        "paired native slot validation "+row.Name);
                    if(pinned!=null)Check(UndoInventory.Geometry(pinned.modifiedShape)==fixedBefore,"paired preserved item pose "+row.Name);
                    Check(ArrangeUndo.Start(grid),"paired layout has undo "+row.Name);MelonCoroutines.Drain();
                    Check(Pose(grid)==input&&ReferenceEquals(arrival.parentInventory,grid)&&source.childItems.Count==0,
                        "paired undo restores post-deposit layout only "+row.Name);
                    return (input,output,layered);
                }

                var manualResult=Compare(false);var automaticResult=Compare(true);
                Check(manualResult.Input==automaticResult.Input,"same post-deposit snapshot "+row.Name);
                bool samePose=manualResult.Output==automaticResult.Output;
                bool sameRoute=manualResult.Layered==row.Layered&&automaticResult.Layered==(row.Layered&&!row.Gun);
                Console.WriteLine($"PARITY scenario={row.Name} manual={(manualResult.Layered?"layered":"legacy")} automatic={(automaticResult.Layered?"layered":"legacy")} samePose={samePose} fixed={row.Fixed}");
                if((!row.Gun&&!samePose)||!sameRoute)differences.Add(row.Name);
            }
            Check(differences.Count==0,"manual/no-gun parity or first-upload gun route mismatch: "+string.Join(", ",differences));

            Reset();SettingsRuntime.Gui!.Activate(SettingsAction.AfterInsert);
            Check(!SettingsRuntime.ArrangeAfterInsert&&ModHelper.GetConfig(MonoDiagnostics.ModId).Saved["ArrangeAfterSuccessfulInsert"]=="False","F6 saves opt-in");
            foreach(var (code,label) in new[]{("zh-Hans","放入后自动整理"),("en","Arrange after putting items in"),("ru","Сортировать после помещения предметов")})
            {
                LocHelper.Code=code;GameLanguage.Refresh();SettingsRuntime.Gui.Model.IsOpen=true;GUI.Texts.Clear();SettingsRuntime.Gui.Draw();
                Check(GUI.Texts.Contains(label),"F6 label localized: "+code);SettingsRuntime.Gui.Close();
            }
            SettingsRuntime.SetArrangeAfterInsert(true);SettingsRuntime.Gui.Activate(SettingsAction.Defaults);
            Check(!SettingsRuntime.ArrangeAfterInsert,"restore defaults switches off");

            mod.OnDisable();
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,"{\"checks\":"+checks+"}");
            Console.WriteLine($"POST_INSERT_ARRANGE PASS checks={checks}/{checks} nativeMonoApiDoubles=True UnityGameLaunched=False exit=0");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{ModHelper.InterceptBackground=null;harmony.UnpatchAll(harmony.Id);}
    }
}
