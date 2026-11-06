using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;
using System.Diagnostics;

public static class SmartInsertChecks
{
    public static int Run()
    {
        var harmony=new Harmony("codex.sia.smart-insert.contract");
        try
        {
            int checks=0,serial=60000;void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated)})harmony.CreateClassProcessor(patch).Patch();
            GameItem Item(string id,int w,int h,int x=0,int y=0,int count=1,bool pinned=false)=>new(){identifier=id,Name=id,uniqueId=++serial,unitCount=count,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"},Pinned=pinned};
            void Windows(params GameGridInventory[] inventories)
            {
                WindowsHandler.current=new();foreach(var inventory in inventories)
                    WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=inventory});
            }
            void Reset()
            {
                Check(!SmartInsertController.Busy,"previous insert ownership released");
                SmartInsertController.Cancel();ArrangeUndo.Clear();MelonLogger.Lines.Clear();ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;
                RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;SettingsRuntime.Gui!.Close();SettingsRuntime.SetDefaultOrientation(false);
                DirectoryMaster.Factory=id=>Item(id,1,1);
            }
            string Pose(GameGridInventory inv)=>string.Join("|",inv.childItems.OrderBy(i=>i.uniqueId).Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)));
            void Execute(){SmartInsertController.Tick();MelonCoroutines.Drain();}
            void Drop(GameGridInventory source,GameGridInventory target,GameItem item,int amount=-1,Action? native=null)
            {
                ItemMouseDragHandler.current=new(){currentItem=item,lastInventory=target,currentRemove=amount<0?item.unitCount:amount,NativeDropAction=native,IsDraggingItem=true};
                ItemMouseDragHandler.current.EndDrag();Execute();
            }
            (GameGridInventory Source,GameGridInventory Target,GameItem Incoming) Fragmented()
            {
                var source=new GameGridInventory(8,8);var target=new GameGridInventory(4,2);
                target.Add(Item("bar",2,1,1,0));target.Add(Item("bar",2,1,1,1));var incoming=Item("box",2,2);source.Add(incoming);
                Windows(source,target);return(source,target,incoming);
            }
            var gui=SettingsRuntime.Gui!;Check(!SettingsRuntime.AutoInsert,"experimental smart insert defaults OFF");SettingsRuntime.SetAutoInsert(false);
            var off=Fragmented();string offSource=Pose(off.Source),offTarget=Pose(off.Target);
            int reads=GameItem.DisplayNameReads;Drop(off.Source,off.Target,off.Incoming);
            Check(Pose(off.Source)==offSource&&Pose(off.Target)==offTarget&&SmartInsertController.PendingCount==0,"OFF native-only drag no reflow/transfer");
            Check(GameItem.DisplayNameReads==reads,"OFF no new capture/name reads");
            gui.Activate(SettingsAction.AutoInsert);Check(SettingsRuntime.AutoInsert&&ModHelper.GetConfig(MonoDiagnostics.ModId).Saved["ExperimentalSmartInsert"]=="True","F6 checkbox saves independent option");
            var settingsPanel=UnifiedSettingsGui.Panel();
            Check(settingsPanel.width<=570&&settingsPanel.height<=Math.Min(UnifiedSettingsGui.LayoutHeight,Screen.height-20)&&settingsPanel.y>=10&&settingsPanel.y+settingsPanel.height<=Screen.height-10,"settings panel remains responsive with contextual help");
            foreach(var code in new[]{"zh-Hans","en","ru"})
            {
                LocHelper.Code=code;GameLanguage.Refresh();gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();
                Check(GUI.Texts.Contains(code=="zh-Hans"?"拖入放不下时自动腾位":code=="ru"?"Освобождать место, если предметы не помещаются":"Make room if dropped items don't fit"),"three-language new setting "+code);gui.Close();
            }
            gui.Activate(SettingsAction.Defaults);Check(!SettingsRuntime.AutoInsert,"reset defaults disables experimental insert");
            SettingsRuntime.SetAutoInsert(true);
            // Background planning actually makes space for an item rejected by
            // existing occupancy, without an artificial original union.
            Reset();var f=Fragmented();string sourceBefore=Pose(f.Source),targetBefore=Pose(f.Target);
            Check(!f.Target.CheckShapePlacement(f.Incoming,GridShape.Rect(2,2),new()),"original destination rejects incoming box");
            Drop(f.Source,f.Target,f.Incoming);
            Check(SmartInsertController.LastOutcome=="inserted"&&ReferenceEquals(f.Incoming.parentInventory,f.Target),"fragmented layout rearranged and inserted");
            Check(f.Source.childItems.Count==0&&f.Target.childItems.Count==3,"union conserves all resident and incoming instances");
            Check(f.Target.childItems.All(i=>f.Target.CheckInventorySlotStillValid(i,i.modifiedShape,i.state)),"union native slots valid");
            Check(!ArrangeUndo.Route(f.Target,out var undoReady)||!undoReady,"smart transfer does not invent geometry-only undo");
            Check(MelonLogger.Lines.Any(l=>l.Contains("acceptedItems=1")&&l.Contains("direct=False")),"joint-search diagnostics identify real action");

            Reset();var directSource=new GameGridInventory(8,8);var directTarget=new GameGridInventory(6,5);
            var resident=Item("vertical",2,1,4,1);resident.modifiedShape.orientation=1;directTarget.Add(resident);
            var fixedItem=Item("fixed",1,1,5,4,pinned:true);directTarget.Add(fixedItem);var small=Item("small",1,1);directSource.Add(small);Windows(directSource,directTarget);
            string residentBefore=UndoInventory.Geometry(resident.modifiedShape),fixedBefore=UndoInventory.Geometry(fixedItem.modifiedShape);
            SettingsRuntime.SetDefaultOrientation(true);Drop(directSource,directTarget,small);
            Check(ReferenceEquals(small.parentInventory,directTarget)&&UndoInventory.Geometry(resident.modifiedShape)==residentBefore,"direct free-space path preserves non-default resident pose");
            Check(UndoInventory.Geometry(fixedItem.modifiedShape)==fixedBefore,"direct path never moves fixed item");
            Check(MelonLogger.Lines.Any(l=>l.Contains("direct=True")&&l.Contains("nodes=0")),"free-space path avoids global search");

            Reset();var already=Fragmented();already.Target=new GameGridInventory(8,8);Windows(already.Source,already.Target);
            Drop(already.Source,already.Target,already.Incoming,native:()=>already.Target.TryInventorySlot(already.Incoming,1,GridShape.Rect(2,2),already.Incoming.state).TryAcceptOnce());
            Check(ReferenceEquals(already.Incoming.parentInventory,already.Target)&&SmartInsertController.PendingCount==0,"native success never duplicates transfer");

            // Native group selection is observed, not replaced. Partial selected
            // subsets leave large leftovers at their original source.
            Reset();var groupSource=new GameGridInventory(8,8);var groupTarget=new GameGridInventory(3,2);
            groupTarget.Add(Item("fixed-column",1,2,1,0,pinned:true));var large=Item("large",2,2);var thin=Item("thin",1,2,4,0);
            groupSource.Add(large);groupSource.Add(thin);Windows(groupSource,groupTarget);string largeBefore=UndoInventory.Geometry(large.modifiedShape);
            RenderHandler.RaycastInventory=groupTarget;ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
            ItemMultiSelectHandler.current.selectedItems.AddRange(new[]{large,thin});ItemMultiSelectHandler.current.EndGroupDrag();Execute();
            Check(ReferenceEquals(thin.parentInventory,groupTarget)&&ReferenceEquals(large.parentInventory,groupSource),"group subset fills what fits and leaves remainder outside");
            Check(UndoInventory.Geometry(large.modifiedShape)==largeBefore&&groupTarget.childItems.Count==2,"unselected source pose and target residents preserved");

            Reset();var fullSource=new GameGridInventory(4,4);var fullTarget=new GameGridInventory(2,2);
            fullTarget.Add(Item("fixed-full",2,2,pinned:true));var nofit=Item("no-fit",1,1);fullSource.Add(nofit);Windows(fullSource,fullTarget);
            string fullBefore=Pose(fullSource)+Pose(fullTarget);Drop(fullSource,fullTarget,nofit);
            Check(Pose(fullSource)+Pose(fullTarget)==fullBefore&&SmartInsertController.LastOutcome=="no-layout","full target leaves all items unchanged");

            // Partial quantity follows native SlotMarker/GetSplitItem and records
            // the actually created instance rather than guessing by identifier.
            Reset();var splitSource=new GameGridInventory(6,5);var splitTarget=new GameGridInventory(6,5){InsertLimit=3};
            var stack=Item("stack",1,1,count:10);splitSource.Add(stack);Windows(splitSource,splitTarget);Drop(splitSource,splitTarget,stack);
            Check(stack.unitCount==7&&splitTarget.childItems.Single().unitCount==3,"native partial quantity accepted and remainder retained");
            Check(!ReferenceEquals(stack,splitTarget.childItems.Single())&&ReferenceEquals(stack.parentInventory,splitSource),"native split keeps original instance at source");

            Reset();var stackSource=new GameGridInventory(4,4);var stackTarget=new GameGridInventory(1,1);
            var outside=Item("same",1,1,count:10);var inside=Item("same",1,1,count:4);inside.StackLimit=9;
            stackSource.Add(outside);stackTarget.Add(inside);Windows(stackSource,stackTarget);Drop(stackSource,stackTarget,outside);
            Check(outside.unitCount==5&&inside.unitCount==9,"native stack first fills available quantity even with no free grid cells");
            Check(stackTarget.childItems.Count==1&&ReferenceEquals(outside.parentInventory,stackSource),"stack overflow remains in original source");
            // Process the queued remainder on the next driver frame.
            Execute();Check(outside.unitCount==5&&inside.unitCount==9,"full stacked target does not duplicate queued leftovers");

            Reset();var stackFaultSource=new GameGridInventory(4,4);var stackFaultTarget=new GameGridInventory(1,1);
            var stackFaultItem=Item("same",1,1,count:10);var stackFaultReceiver=Item("same",1,1,count:4);stackFaultReceiver.StackLimit=20;
            stackFaultSource.Add(stackFaultItem);stackFaultTarget.Add(stackFaultReceiver);Windows(stackFaultSource,stackFaultTarget);
            stackFaultItem.onChangeAmountItemFunc=i=>{i.onChangeAmountItemFunc=null;throw new InvalidOperationException("stack callback");};
            string stackFaultBefore=Pose(stackFaultSource)+Pose(stackFaultTarget);Drop(stackFaultSource,stackFaultTarget,stackFaultItem);
            Check(Pose(stackFaultSource)+Pose(stackFaultTarget)==stackFaultBefore,"native stack callback failure reverses exact quantity delta");
            Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_SORT_ERROR BEGIN")&&l.Contains("rollback=restored-verified")),"stacking failure remains searchable by uniform error token");

            // Faults both before and after native detach/attach and inside split.
            foreach(string fault in new[]{"before-accept","after-attach-false","after-attach-throw","after-expel","split-factory","split-clone-callback","split-source-callback"})
            {
                Reset();var scenario=Fragmented();
                if(fault.StartsWith("split",StringComparison.Ordinal)){scenario.Source=new GameGridInventory(6,5);scenario.Target=new GameGridInventory(6,5){InsertLimit=3};scenario.Incoming=Item("stack",1,1,count:10);scenario.Source.Add(scenario.Incoming);Windows(scenario.Source,scenario.Target);}
                DirectoryMaster.Factory=id=>Item(id,1,1);
                if(fault=="before-accept")scenario.Target.BeforeAccept=_=>{scenario.Target.BeforeAccept=null;throw new InvalidOperationException("before accept");};
                if(fault=="after-attach-false")scenario.Target.RejectAcceptAfterAttach=true;
                if(fault=="after-attach-throw")scenario.Target.AfterAccept=_=>{scenario.Target.AfterAccept=null;throw new InvalidOperationException("after attach");};
                if(fault=="after-expel")scenario.Source.AfterExpel=_=>{scenario.Source.AfterExpel=null;throw new InvalidOperationException("after expel");};
                if(fault=="split-factory")DirectoryMaster.Factory=_=>throw new InvalidOperationException("factory failed");
                if(fault=="split-clone-callback")DirectoryMaster.Factory=id=>{var clone=Item(id,1,1);clone.onChangeAmountItemFunc=i=>{i.onChangeAmountItemFunc=null;throw new InvalidOperationException("clone callback");};return clone;};
                if(fault=="split-source-callback")scenario.Incoming.onChangeAmountItemFunc=i=>{i.onChangeAmountItemFunc=null;throw new InvalidOperationException("source callback");};
                string before=Pose(scenario.Source)+Pose(scenario.Target);Drop(scenario.Source,scenario.Target,scenario.Incoming);
                Check(SmartInsertController.LastOutcome=="failed","injected failure detected "+fault);
                Check(Pose(scenario.Source)+Pose(scenario.Target)==before,"exact source/target quantity+geometry restored "+fault);
                Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_SORT_ERROR BEGIN")&&l.Contains("rollback=restored-verified")),"uniform complete error block records verified recovery "+fault);
            }

            Reset();var nestedSource=new GameGridInventory(4,4);var nestedTarget=new GameGridInventory(4,4){InsertLimit=3};
            var nestedOriginal=Item("same",1,1,count:10);nestedSource.Add(nestedOriginal);Windows(nestedSource,nestedTarget);GameItem? unrelatedClone=null;
            nestedOriginal.onChangeAmountItemFunc=i=>{i.onChangeAmountItemFunc=null;unrelatedClone=DirectoryMaster.Item(i.identifier);throw new InvalidOperationException("nested factory inside callback");};
            Drop(nestedSource,nestedTarget,nestedOriginal);
            Check(nestedOriginal.unitCount==10&&ReferenceEquals(nestedOriginal.parentInventory,nestedSource),"split recovery uses the exact factory call, not a nested same-name creation");
            Check(unrelatedClone!=null&&unrelatedClone.unitCount==1&&unrelatedClone.parentInventory==null,"unrelated callback-created instance is never merged or changed");

            Reset();var history=Fragmented();
            foreach(var item in history.Target.childItems)item.modifiedShape.minX=0;
            string historyOriginal=Pose(history.Target);var historyTx=InventoryTransaction.Capture(history.Target);
            historyTx.Apply(historyTx.OriginalPlacements.Select(p=>p with{X=1}).ToArray());ArrangeUndo.Remember(historyTx.CreateUndo());
            history.Target.BeforeAccept=_=>{history.Target.BeforeAccept=null;throw new InvalidOperationException("recover with prior undo");};
            Drop(history.Source,history.Target,history.Incoming);
            Check(ArrangeUndo.Route(history.Target,out var priorReady)&&priorReady,"verified failed insertion preserves the pre-existing undo record");
            Check(ArrangeUndo.Start(history.Target),"previous arrangement still undoable after verified insert recovery");MelonCoroutines.Drain();
            Check(Pose(history.Target)==historyOriginal,"previous undo restores original layout, not a fake insertion snapshot");

            // Request invalidation never rewinds later player actions.
            foreach(string change in new[]{"close","source-count","setting","new-drag","scene"})
            {
                Reset();var scenario=Fragmented();var request=SmartInsertController.Capture(scenario.Target,new[]{(scenario.Incoming,1)})!;
                SmartInsertController.Queue(request);SmartInsertController.Tick();
                if(change=="close")WindowsHandler.current!.visibleWindows.Last().Hide();
                if(change=="source-count")scenario.Incoming.unitCount=2;
                if(change=="setting")SettingsRuntime.SetAutoInsert(false);
                if(change=="new-drag"){ItemMouseDragHandler.current=new();ItemMouseDragHandler.current.StartDrag();}
                if(change=="scene")SettingsRuntime.SceneChanged();
                MelonCoroutines.Drain();ItemMouseDragHandler.current=null;
                Check(ReferenceEquals(scenario.Incoming.parentInventory,scenario.Source),"expired request never transfers "+change);
                Check(scenario.Target.childItems.Count==2,"expired request leaves target residents "+change);
                Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_INSERT_CANCEL")&&l.Contains("reason=")&&l.Contains("stage=")),"intentional request invalidation logged "+change);
                SettingsRuntime.SetAutoInsert(true);
            }

            Reset();var policy=Fragmented();policy.Target.InsertAllowed=false;Drop(policy.Source,policy.Target,policy.Incoming);
            Check(ReferenceEquals(policy.Incoming.parentInventory,policy.Source),"native container prohibition not bypassed");
            Reset();var same=new GameGridInventory(5,5);var own=Item("own",1,1,2,2);same.Add(own);Windows(same);
            Check(SmartInsertController.Capture(same,new[]{(own,1)})==null,"within-container manual move ignored");
            Reset();var used=Fragmented();ItemMouseDragHandler.current=new(){currentItem=used.Incoming,lastInventory=used.Target,lastItem=used.Target.childItems[0],currentRemove=1};
            ItemMouseDragHandler.current.EndDrag();Check(SmartInsertController.PendingCount==0,"item-target use/assembly not hijacked");
            Reset();var precise=Fragmented();RenderHandler.RaycastInventory=precise.Target;ItemMultiSelectHandler.current=new(){Precise=true};
            ItemMultiSelectHandler.current.selectedItems.Add(precise.Incoming);ItemMultiSelectHandler.current.EndGroupDrag();Check(SmartInsertController.PendingCount==0,"precise native group placement respected");

            Reset();var stale=Fragmented();stale.Target.OnValidate=()=>{if(stale.Target.childItems.Count==3)stale.Incoming.modifiedShape.minX=20;};
            // A callback that moves a received item after refresh is never accepted.
            // Arm only the final-refresh path, rather than the resident stage.
            stale.Target.AfterAccept=_=>stale.Target.OnValidate=()=>stale.Incoming.modifiedShape.minX=20;
            string staleBefore=Pose(stale.Source)+Pose(stale.Target);Drop(stale.Source,stale.Target,stale.Incoming);
            Check(SmartInsertController.LastOutcome=="failed"&&Pose(stale.Source)+Pose(stale.Target)==staleBefore,"post-refresh pose drift rejected and restored");

            Reset();var conflict=Fragmented();var pending=SmartInsertController.Capture(conflict.Target,new[]{(conflict.Incoming,1)})!;SmartInsertController.Queue(pending);SmartInsertController.Tick();
            Check(SmartArrangeMod.Busy,"insert owns shared sort/undo gate");
            var beforeJobs=MelonCoroutines.Jobs.Count;SmartArrangeMod.Run(conflict.Target);Check(MelonCoroutines.Jobs.Count==beforeJobs,"manual sort cannot run concurrently with insertion");
            SmartInsertController.Cancel();MelonCoroutines.Drain();

            // Complete-original invariant remains strict for the manual API.
            var usable=new bool[2,2];for(int y=0;y<2;y++)for(int x=0;x<2;x++)usable[x,y]=true;
            var mask=new ShapeMask(new[]{new Cell(0,0)});
            var residents=new LayoutProblem{Width=2,Height=2,Usable=usable,Items=new[]{new LayoutItem{StableId="resident",ItemId="r",Orientations=new[]{new Orientation(0,mask,false)},OriginalMask=mask}}};
            var original=new[]{new Placement("resident",0,0,0,mask,"~unknown",false)};
            var incomingModel=new LayoutItem{StableId="incoming",ItemId="i",Orientations=new[]{new Orientation(0,mask,false)}};
            var union=new LayoutProblem{Width=2,Height=2,Usable=usable,Items=residents.Items.Concat(new[]{incomingModel}).ToArray()};
            bool rejected=false;try{new Native34Solver().CreateSession(union,original);}catch(ArgumentException){rejected=true;}
            Check(rejected,"manual session still rejects missing incoming original");
            using(var session=new Native34Solver().CreateInsertionSession(union,original,new[]{"incoming"}))
            {var progress=session.Advance(100,2);Check(progress.Result.Complete&&Native34Solver.ValidateLayout(union,progress.Result.Placements),"separate insertion session accepts valid resident-only rollback evidence");}
            rejected=false;try{new Native34Solver().CreateInsertionSession(union,Array.Empty<Placement>(),new[]{"incoming"});}catch(ArgumentException){rejected=true;}
            Check(rejected,"new boundary never skips resident conservation");
            for(int n=1;n<=12;n++)
            {
                var p=InsertPlanner.Plan(residents,original,new[]{incomingModel},()=>false,n);
                Check(p.Complete&&p.Nodes<=n&&Native34Solver.ValidateLayout(p.Problem,p.Placements),"shared deterministic node budget and complete direct union "+n);
            }
            rejected=false;try{InsertPlanner.Plan(residents,original,new[]{incomingModel},()=>true);}catch(OperationCanceledException){rejected=true;}
            Check(rejected,"detached planner cooperatively cancels");

            // Full 800-cell capture/direct-commit timings, API doubles only.
            var perf=new List<object>();
            Reset();var largeSource=new GameGridInventory(8,8);var largeTarget=new GameGridInventory(16,30);
            largeTarget.Add(Item("bar",7,1,4,0));largeTarget.Add(Item("bar",7,1,4,1));int block=0;
            for(int y=2;y<30;y++)for(int x=0;x<16;x+=4)
            {if(block++<26){largeTarget.Add(Item("tile",2,1,x,y));largeTarget.Add(Item("tile",2,1,x+2,y));}else largeTarget.Add(Item("tile",4,1,x,y));}
            var largeGun=Item("pistol",8,2);largeSource.Add(largeGun);var passive=Item("bottle",1,1,6,6);largeSource.Add(passive);
            passive.state.dict[TemperatureDriftGuard.TemperatureTag]=new(){identifier=TemperatureDriftGuard.TemperatureTag,valueDouble=20};Windows(largeSource,largeTarget);
            bool injectedTemperature=false;MelonLogger.BeforeMsg=line=>{if(!injectedTemperature&&line.StartsWith("Smart arrange snapshot guard passed: stage=capture-complete",StringComparison.Ordinal)){injectedTemperature=true;passive.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble=21;}};
            Drop(largeSource,largeTarget,largeGun);MelonLogger.BeforeMsg=null;
            Check(injectedTemperature&&ReferenceEquals(largeGun.parentInventory,largeTarget),"16x30 140-resident fragmented inventory makes room despite unrelated source cooling");
            Check(largeTarget.childItems.Count==141&&largeSource.childItems.Count==1&&passive.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble==21,"large joint transfer conserves all instances and current temperature");
            Check(largeTarget.childItems.All(i=>largeTarget.CheckInventorySlotStillValid(i,i.modifiedShape,i.modifiedState)),"large joint transfer keeps native slot validation");
            Check(MelonLogger.Lines.Any(l=>l.Contains("direct=False")&&l.Contains("outcome=inserted")),"large fragmented case really uses joint packing");
            foreach(int count in new[]{35,300})
            {
                Reset();var source=new GameGridInventory(8,8);var target=new GameGridInventory(40,20);
                for(int k=0;k<count;k++)target.Add(Item("unit",1,1,k%40,k/40));
                var incoming=Item("box",2,2);source.Add(incoming);Windows(source,target);var watch=Stopwatch.StartNew();
                Drop(source,target,incoming);watch.Stop();Check(ReferenceEquals(incoming.parentInventory,target),"800-cell complete transfer "+count);
                perf.Add(new{grid="40x20",residentItems=count,incomingItems=1,elapsedWallMs=watch.Elapsed.TotalMilliseconds,phaseLog=MelonLogger.Lines.Last(l=>l.StartsWith("Smart insert:",StringComparison.Ordinal)),apiDoubles=true,UnityGameLaunched=false});
            }
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,SmartInventoryArrange.Serialization.GameJson.Serialize(perf));
            mod.OnDisable();
            Console.WriteLine($"SMART_INSERT_SAFETY checks={checks}/{checks} nativeFirst=True jointPacking=True groupPartial=True splitQuantity=True failureRecovery=True cancellation=True threeLanguages=True linkedProduction=True realMonoApiDoubles=True UnityGameLaunched=False exit=0");return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{harmony.UnpatchAll(harmony.Id);}
    }
}
