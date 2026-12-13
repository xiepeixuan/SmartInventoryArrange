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
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch)})harmony.CreateClassProcessor(patch).Patch();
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
                RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;SettingsRuntime.Gui!.Close();SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetShortcutPreserve(false);
                EmporiumEntry.Instance=null;
                DirectoryMaster.Factory=id=>Item(id,1,1);
            }
            string Pose(GameGridInventory inv)=>string.Join("|",inv.childItems.OrderBy(i=>i.uniqueId).Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)));
            void Execute(){SmartInsertController.Tick();MelonCoroutines.Drain();}
            void Drop(GameGridInventory source,GameGridInventory target,GameItem item,int amount=-1,Action? native=null,GridShape? dropShape=null)
            {
                ItemMouseDragHandler.current=new(){currentItem=item,lastInventory=target,currentRemove=amount<0?item.unitCount:amount,NativeDropAction=native,IsDraggingItem=true};
                if(dropShape!=null)ItemMouseDragHandler.current.lastSlot=new(){inventory=target,item=item,itemGridShape=dropShape};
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
            var initialViewport=(Screen.width,Screen.height,RenderHandler.current);
            foreach(var (sw,sh,native,factor) in new[]{(1280,720,0f,1f),(1920,1080,0f,1f),(2560,1440,0f,4f/3),(3840,2160,0f,2f),
                (1920,1080,3f,1.5f),(1920,1080,float.NaN,1f),(1280,720,1f,1f),(500,720,0f,480f/584)})
            {
                Screen.width=sw;Screen.height=sh;Time.frameCount++;
                RenderHandler.current=native==0?null:new(){windowUICanvas=new(){scaleFactor=native}};
                gui.Model.IsOpen=true;gui.Draw();
                var rect=UnifiedSettingsGui.Panel();var close=UnifiedSettingsGui.HitBounds(SettingsAction.TopClose);
                Check(Math.Abs(rect.width-584*factor)<=.5f&&Math.Abs(rect.height-Math.Min(UnifiedSettingsGui.LayoutHeight*factor,sh-20))<=.5f&&
                    Math.Abs(rect.x*2+rect.width-sw)<=.5f&&rect.x>=9.5f&&rect.y>=9.5f&&rect.y+rect.height<=sh-9.5f&&
                    close.width>0&&close.height>0&&close.x>=rect.x&&close.x+close.width<=rect.x+rect.width+.5f&&
                    close.y>=rect.y&&close.y+close.height<=rect.y+rect.height+.5f,"F6 scaled panel and close "+sw+" "+native);
                gui.Close();
            }
            (Screen.width,Screen.height,RenderHandler.current)=initialViewport;Time.frameCount++;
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
            Check(ArrangeUndo.Route(f.Target,out var undoReady)&&undoReady,"smart transfer registers complete undo");
            Check(MelonLogger.Lines.Any(l=>l.Contains("acceptedItems=1")&&l.Contains("direct=False")),"joint-search diagnostics identify real action");
            Check(MelonLogger.Lines.Any(l=>l.Contains("localMoves=2")&&l.Contains("nodes=0")),"two blockers use local pass before global search");

            Reset();SettingsRuntime.SetDefaultOrientation(true);
            var localSrc=new GameGridInventory(4,4);var localDst=new GameGridInventory(5,2);
            var turned=Item("local-bar",1,3,1,0);turned.modifiedShape.orientation=1;turned.modifiedShape.flipped=true;
            var localBox=Item("local-box",2,2);localSrc.Add(localBox);localDst.Add(turned);Windows(localSrc,localDst);
            string localBefore=Pose(localSrc)+Pose(localDst);
            Drop(localSrc,localDst,localBox,dropShape:GridShape.Rect(2,2,3,0));
            Check(ReferenceEquals(localBox.parentInventory,localDst)&&localBox.modifiedShape.minX==3&&localBox.modifiedShape.orientation==0,"nearest legal drop and incoming default direction");
            Check(turned.modifiedShape.minX==0&&turned.modifiedShape.orientation==1&&turned.modifiedShape.flipped,"local staging preserves captured resident orientation and flip");
            Check(MelonLogger.Lines.Any(l=>l.Contains("localMoves=1")&&l.Contains("nodes=0")),"one resident moved without starting global search");
            Check(ArrangeUndo.StartLatest(),"local translation can be undone");MelonCoroutines.Drain();
            Check(Pose(localSrc)+Pose(localDst)==localBefore,"local undo restores both inventories and original orientation/flip");

            foreach(bool outgoing in new[]{true,false})
            {
                Reset();var display=Fragmented();
                var showcase=outgoing?display.Source:display.Target;
                EmporiumEntry.Instance=new(){showcaseElement=showcase};
                if(outgoing)showcase.CanSort=false;
                string before=Pose(display.Source)+Pose(display.Target);
                Check(!BatchInventoryPolicy.Allows(showcase),"showcase remains excluded from all-open sorting");
                Drop(display.Source,display.Target,display.Incoming);
                Check(ReferenceEquals(display.Incoming.parentInventory,display.Target)&&SmartInsertController.LastOutcome=="inserted",
                    outgoing?"last item out of visible unsortable showcase":"room-making into native showcase");
                Check(ArrangeUndo.StartLatest(),"showcase insertion undo available");MelonCoroutines.Drain();
                Check(Pose(display.Source)+Pose(display.Target)==before,"showcase undo restores exact source and target");
            }

            Reset();var displayRejected=Fragmented();EmporiumEntry.Instance=new(){showcaseElement=displayRejected.Target};
            string rejectedBefore=Pose(displayRejected.Source)+Pose(displayRejected.Target);
            displayRejected.Target.InsertAllowed=false;
            Drop(displayRejected.Source,displayRejected.Target,displayRejected.Incoming);
            Check(Pose(displayRejected.Source)+Pose(displayRejected.Target)==rejectedBefore&&SmartInsertController.PendingCount==0,"native showcase permission denial does not queue");
            displayRejected.Target.InsertAllowed=true;displayRejected.Target.RejectAcceptAfterAttach=true;
            Drop(displayRejected.Source,displayRejected.Target,displayRejected.Incoming);
            Check(SmartInsertController.LastOutcome=="failed"&&Pose(displayRejected.Source)+Pose(displayRejected.Target)==rejectedBefore,"native showcase transfer rejection restores both layouts");

            Reset();var displayClosed=Fragmented();EmporiumEntry.Instance=new(){showcaseElement=displayClosed.Source};displayClosed.Source.CanSort=false;
            var displayRequest=SmartInsertController.Capture(displayClosed.Target,new[]{(displayClosed.Incoming,1)})!;
            SmartInsertController.Queue(displayRequest);
            WindowsHandler.current!.visibleWindows.Remove(displayRequest.Items[0].SourceWindow.Window!);
            string closedBefore=Pose(displayClosed.Source)+Pose(displayClosed.Target);Execute();
            Check(SmartInsertController.LastOutcome=="cancelled"&&Pose(displayClosed.Source)+Pose(displayClosed.Target)==closedBefore,"really closed showcase source still cancels");


            // In a three-column target the middle column must move before a 2x2 fits.
            // Both modes use the same real drag/transaction path, not a mocked solver.
            foreach(var kind in new[]{"machine","container","charger","battery","powerblock"})
            foreach(bool preserve in new[]{true,false})
            {
                Reset();SettingsRuntime.SetShortcutPreserve(preserve);
                var src=new GameGridInventory(4,4);var dst=new GameGridInventory(3,2);
                var occupant=Item(kind,1,2,1,0);
                if(kind is "machine" or "container" or "charger")occupant.contentWindow=new PixelWindow();
                occupant.itemTypes=new(){kind=="battery"?"ENERGY_CELL":kind=="container"?"STORAGE":"MACHINE"};
                var incoming=Item("box",2,2);
                dst.Add(occupant);src.Add(incoming);Windows(src,dst);
                string before=Pose(src)+Pose(dst);
                Drop(src,dst,incoming);
                if(preserve)
                    Check(SmartInsertController.LastOutcome=="no-layout"&&Pose(src)+Pose(dst)==before&&ReferenceEquals(incoming.parentInventory,src),"preserve mode keeps "+kind+" and leaves incoming at source");
                else
                    Check(SmartInsertController.LastOutcome=="inserted"&&ReferenceEquals(incoming.parentInventory,dst)&&occupant.modifiedShape.minX!=1,"smart mode can move "+kind+" as before");
            }

            Reset();SettingsRuntime.SetShortcutPreserve(true);
            var keepSrc=new GameGridInventory(4,4);var keepDst=new GameGridInventory(5,2);
            var keepMachine=Item("machine",1,2,1,0);keepMachine.contentWindow=new PixelWindow();keepMachine.itemTypes.Add("MACHINE");
            var movableBar=Item("bar",1,2,3,0);var keepIncoming=Item("box",2,2);
            keepDst.Add(keepMachine);keepDst.Add(movableBar);keepSrc.Add(keepIncoming);Windows(keepSrc,keepDst);
            string machinePose=UndoInventory.Geometry(keepMachine.modifiedShape);
            Drop(keepSrc,keepDst,keepIncoming);
            Check(ReferenceEquals(keepIncoming.parentInventory,keepDst)&&UndoInventory.Geometry(keepMachine.modifiedShape)==machinePose&&movableBar.modifiedShape.minX!=3,"preserve mode makes room by moving only ordinary residents");

            foreach(var pins in new[]{
                new[]{(0,0,2,2),(8,5,2,2)},
                new[]{(0,4,3,2),(7,0,3,2),(4,3,2,2)},
                new[]{(0,0,2,2),(7,0,3,2),(3,3,2,3),(7,5,2,2)}})
            {
                Reset();SettingsRuntime.SetDefaultOrientation(true);
                var grid=new GameGridInventory(10,8);
                var kept=pins.Select((p,index)=>
                {
                    var item=Item(index%2==0?"preserved-container":"preserved-machine",p.Item3,p.Item4,p.Item1,p.Item2);
                    item.contentWindow=new PixelWindow();item.itemTypes.Add(index%2==0?"STORAGE":"MACHINE");
                    grid.Add(item);
                    return item;
                }).ToArray();
                foreach(var p in new[]{(0,7),(1,7),(2,7),(3,7),(4,7),(5,7),(6,7),(7,7)})
                    grid.Add(Item("ordinary",1,1,p.Item1,p.Item2));
                var initial=kept.Select(i=>UndoInventory.Geometry(i.modifiedShape)).ToArray();
                var smart=InventoryTransaction.Capture(grid);
                Check(smart.FixedCount==0,"ordinary smart mode does not pin removable content windows");
                var tx=InventoryTransaction.Capture(grid,keepContainers:true);
                Check(tx.FixedCount==kept.Length&&tx.PreservedContainerCount==kept.Length,"preserve mode classifies all containers and machines");
                using var solver=new GlobalArrangeController();
                var request=solver.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext,tx.DefaultOrientation);
                var result=tx.OrderInstances(request.Session.Advance(request.NodeBudget,request.SolutionBatch).Result);
                Check(result.Complete&&!result.UsedFallback&&Native34Solver.ValidateLayout(tx.Problem,result.Placements),"multi-pin preserve result is legal");
                tx.Apply(result.Placements);
                Check(kept.Select(i=>UndoInventory.Geometry(i.modifiedShape)).SequenceEqual(initial),"native transaction leaves every preserved container and machine unchanged");
                Check(grid.childItems.Count==kept.Length+8,"native transaction conserves members");
            }

            Reset();SettingsRuntime.SetShortcutPreserve(true);
            var changedMode=Fragmented();
            var queued=SmartInsertController.Capture(changedMode.Target,new[]{(changedMode.Incoming,1)})!;
            SmartInsertController.Queue(queued);
            string queuedBefore=Pose(changedMode.Source)+Pose(changedMode.Target);
            SettingsRuntime.SetShortcutPreserve(false);Execute();
            Check(SmartInsertController.LastOutcome=="cancelled"&&Pose(changedMode.Source)+Pose(changedMode.Target)==queuedBefore,"queued request cannot commit using an outdated preserve policy");



            // Single latest operation across independent containers and producers.
            Reset();var previous=Fragmented();var prevTx=InventoryTransaction.Capture(previous.Target);
            prevTx.Apply(prevTx.OriginalPlacements.Select(p=>p with{X=0}).ToArray());ArrangeUndo.Remember(prevTx.CreateUndo());
            var latest=Fragmented();string originalLatest=Pose(latest.Source)+Pose(latest.Target);
            Drop(latest.Source,latest.Target,latest.Incoming);
            Check(!ArrangeUndo.Route(previous.Target,out var oldReady)||!oldReady,"insertion supersedes unrelated manual record");
            Check(ArrangeUndo.Start(latest.Target),"right-click target routes to latest insertion");MelonCoroutines.Drain();
            Check(Pose(latest.Source)+Pose(latest.Target)==originalLatest&&!ArrangeUndo.StartLatest(),"undo reflow restores both layouts and consumes record");

            Reset();var nativeMixedSource=new GameGridInventory(8,8);var nativeMixedTarget=new GameGridInventory(8,8);
            var mixed=Item("mixed",1,1,3,3,count:5);nativeMixedSource.Add(mixed);Windows(nativeMixedSource,nativeMixedTarget);
            DirectoryMaster.Factory=id=>Item(id,1,1);
            string beforeMixed=Pose(nativeMixedSource)+Pose(nativeMixedTarget);
            Drop(nativeMixedSource,nativeMixedTarget,mixed,native:()=>
                nativeMixedTarget.TryInventorySlot(mixed,2,GridShape.Rect(1,1,4,4),mixed.state).TryAcceptOnce());
            Check(nativeMixedTarget.childItems.Count==2&&nativeMixedTarget.childItems.Sum(i=>i.unitCount)==5,"native split plus mod transfer use one drag");
            Check(ArrangeUndo.StartLatest(),"undo mixed native and mod legs");MelonCoroutines.Drain();
            Check(Pose(nativeMixedSource)+Pose(nativeMixedTarget)==beforeMixed&&!ArrangeUndo.StartLatest(),"native and mod portions restored to exact original instance");

            Reset();var staleInsert=Fragmented();Drop(staleInsert.Source,staleInsert.Target,staleInsert.Incoming);
            var blocker=Item("unrelated",1,1);staleInsert.Source.Add(blocker);
            string blocked=Pose(staleInsert.Source)+Pose(staleInsert.Target);
            Check(ArrangeUndo.StartLatest(),"start insert undo with original slot occupied");MelonCoroutines.Drain();
            Check(Pose(staleInsert.Source)+Pose(staleInsert.Target)==blocked&&ArrangeFeedback.ExplicitUndoNotice,"blocked undo writes no changes and explains");
            blocker.modifiedShape=GridShape.Rect(1,1,7,7);
            Check(ArrangeUndo.StartLatest(),"retry after moving unrelated blocker");MelonCoroutines.Drain();
            Check(ReferenceEquals(staleInsert.Incoming.parentInventory,staleInsert.Source)&&blocker.modifiedShape.minX==7,"unrelated later movement is preserved");

            Reset();var edited=Fragmented();Drop(edited.Source,edited.Target,edited.Incoming);
            edited.Incoming.unitCount++;string editedAfter=Pose(edited.Source)+Pose(edited.Target);
            Check(ArrangeUndo.StartLatest(),"start undo after affected count changed");MelonCoroutines.Drain();
            Check(Pose(edited.Source)+Pose(edited.Target)==editedAfter&&ArrangeFeedback.ExplicitUndoNotice,"affected count change blocks entire undo");

            Reset();var recoverUndo=Fragmented();Drop(recoverUndo.Source,recoverUndo.Target,recoverUndo.Incoming);
            string recoverAfter=Pose(recoverUndo.Source)+Pose(recoverUndo.Target);
            recoverUndo.Source.AfterAccept=_=>{recoverUndo.Source.AfterAccept=null;throw new InvalidOperationException("undo attach failure");};
            Check(ArrangeUndo.StartLatest(),"start injected undo failure");MelonCoroutines.Drain();
            Check(Pose(recoverUndo.Source)+Pose(recoverUndo.Target)==recoverAfter&&MelonLogger.Lines.Any(l=>l.Contains("rollback=restored-verified")),"undo failure restores state before undo");
            Check(ArrangeUndo.StartLatest(),"verified recovery keeps record retryable");MelonCoroutines.Drain();
            Check(ReferenceEquals(recoverUndo.Incoming.parentInventory,recoverUndo.Source),"retry restores after transient failure");

            Reset();var seqA=Fragmented();Drop(seqA.Source,seqA.Target,seqA.Incoming);
            var seqB=Fragmented();Drop(seqB.Source,seqB.Target,seqB.Incoming);
            Check(ArrangeUndo.StartLatest(),"undo most recent of two inserts");MelonCoroutines.Drain();
            Check(ReferenceEquals(seqA.Incoming.parentInventory,seqA.Target)&&ReferenceEquals(seqB.Incoming.parentInventory,seqB.Source)&&!ArrangeUndo.StartLatest(),"first insert is not resurrected");

            Reset();var sortAfter=Fragmented();Drop(sortAfter.Source,sortAfter.Target,sortAfter.Incoming);
            var other=new GameGridInventory(4,4);other.Add(Item("unrelated-sort",1,1,3,3));
            var nextSort=InventoryTransaction.Capture(other);nextSort.Apply(nextSort.OriginalPlacements.Select(p=>p with{X=0,Y=0}).ToArray());ArrangeUndo.Remember(nextSort.CreateUndo());
            Check(!ArrangeUndo.Start(sortAfter.Target)&&ArrangeUndo.StartLatest(),"manual sort supersedes latest insertion globally");MelonCoroutines.Drain();
            Check(ReferenceEquals(sortAfter.Incoming.parentInventory,sortAfter.Target)&&other.childItems[0].modifiedShape.minX==3&&!ArrangeUndo.StartLatest(),"only the later manual sort is undone");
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
            Check(ArrangeUndo.StartLatest(),"partial group undo available");MelonCoroutines.Drain();
            Check(ReferenceEquals(thin.parentInventory,groupSource)&&UndoInventory.Geometry(large.modifiedShape)==largeBefore&&groupTarget.childItems.Count==1,"undo only returns accepted member");

            void Group(GameGridInventory target,params GameItem[] items)
            {
                RenderHandler.RaycastInventory=target;ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
                ItemMultiSelectHandler.current.selectedItems.AddRange(items);ItemMultiSelectHandler.current.EndGroupDrag();Execute();
            }
            foreach(bool reverse in new[]{false,true})
            {
                Reset();SettingsRuntime.SetDefaultOrientation(true);
                var src=new GameGridInventory(4,4);var dst=new GameGridInventory(2,2);
                var immovable=Item("floor",2,1,0,1,pinned:true);dst.Add(immovable);
                var vertical=Item("a-vertical",1,2);var horizontal=Item("z-horizontal",2,1,2,0);
                src.Add(vertical);src.Add(horizontal);Windows(src,dst);string before=Pose(src)+Pose(dst);
                Group(dst,reverse?new[]{horizontal,vertical}:new[]{vertical,horizontal});
                Check(ReferenceEquals(horizontal.parentInventory,dst)&&ReferenceEquals(vertical.parentInventory,src),"same-area group uses feasible shape independent of request order");
                Check(MelonLogger.Lines.Any(l=>l.Contains("local-partial")&&l.Contains("direct=True")&&l.Contains("localMoves=0")&&!l.Contains("captureCheckMs=")&&!l.Contains("modelBuildMs=")),"partial placement is zero-move without phase timing telemetry");
                Check(ArrangeUndo.StartLatest(),"new partial group undo available");MelonCoroutines.Drain();
                Check(Pose(src)+Pose(dst)==before,"undo restores partial group without touching remainder");
            }
            Reset();SettingsRuntime.SetDefaultOrientation(true);
            var partialSource=new GameGridInventory(6,4);var partialTarget=new GameGridInventory(5,2);
            var box1=Item("box1",2,2);var box2=Item("box2",2,2,3,0);
            var partialBar=Item("horizontal",1,3,1,0);partialBar.modifiedShape.orientation=1;
            partialSource.Add(box1);partialSource.Add(box2);partialTarget.Add(partialBar);Windows(partialSource,partialTarget);
            string partialBefore=Pose(partialSource)+Pose(partialTarget);
            Group(partialTarget,box1,box2);
            Check(ReferenceEquals(box1.parentInventory,partialTarget)&&ReferenceEquals(box2.parentInventory,partialSource)&&partialBar.modifiedShape.orientation==1,"local partial group keeps stable item choice and original pose");
            Check(MelonLogger.Lines.Any(l=>l.Contains("local-partial")&&l.Contains("localMoves=1")),"one blocker moved for area-limited group");
            Check(ArrangeUndo.StartLatest(),"local partial group undo available");MelonCoroutines.Drain();
            Check(Pose(partialSource)+Pose(partialTarget)==partialBefore,"local partial group undo restores both sides");

            foreach(bool reject in new[]{false,true})
            {
                Reset();SettingsRuntime.SetDefaultOrientation(true);
                var src=new GameGridInventory(4,4);var dst=new GameGridInventory(5,2){RejectAcceptAfterAttach=reject};
                var bar=Item("chain-bar",1,3,1,0);bar.modifiedShape.orientation=1;bar.modifiedShape.flipped=true;
                var helper=Item("chain-helper",1,1);var chainFixed=Item("chain-fixed",2,1,1,1,pinned:true);var box=Item("chain-incoming",2,2);
                src.Add(box);dst.Add(bar);dst.Add(helper);dst.Add(chainFixed);Windows(src,dst);string before=Pose(src)+Pose(dst);
                Drop(src,dst,box,dropShape:GridShape.Rect(2,2,3,0));
                if(reject)
                {
                    Check(SmartInsertController.LastOutcome=="failed"&&Pose(src)+Pose(dst)==before,"native refusal rolls back chain and transfer exactly");
                    continue;
                }
                Check(ReferenceEquals(box.parentInventory,dst)&&box.modifiedShape.minX==3&&bar.modifiedShape.minX==0&&helper.modifiedShape.minY==1,"chain moves one auxiliary blocker to fit the incoming box");
                Check(bar.modifiedShape.orientation==1&&bar.modifiedShape.flipped&&chainFixed.modifiedShape.minX==1&&chainFixed.modifiedShape.minY==1,"chain keeps flipped orientation and fixed object");
                Check(MelonLogger.Lines.Any(l=>l.Contains("localMoves=2")&&l.Contains("nodes=0")),"chain stays within existing two-resident limit and avoids global solver");
                Check(ArrangeUndo.StartLatest(),"chain undo available");MelonCoroutines.Drain();
                Check(Pose(src)+Pose(dst)==before,"chain undo restores both residents and incoming");
            }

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
            Check(ArrangeUndo.StartLatest(),"split transfer is undoable");MelonCoroutines.Drain();
            Check(splitTarget.childItems.Count==0&&stack.unitCount==10&&ReferenceEquals(stack.parentInventory,splitSource),"split undo rejoins exact original source");

            Reset();var stackSource=new GameGridInventory(4,4);var stackTarget=new GameGridInventory(1,1);
            var outside=Item("same",1,1,count:10);var inside=Item("same",1,1,count:4);inside.StackLimit=9;outside.StackLimit=inside.StackLimit;
            stackSource.Add(outside);stackTarget.Add(inside);Windows(stackSource,stackTarget);Drop(stackSource,stackTarget,outside);
            Check(outside.unitCount==5&&inside.unitCount==9,"native stack first fills available quantity even with no free grid cells");
            Check(stackTarget.childItems.Count==1&&ReferenceEquals(outside.parentInventory,stackSource),"stack overflow remains in original source");
            // Process the queued remainder on the next driver frame.
            Execute();Check(outside.unitCount==5&&inside.unitCount==9,"full stacked target does not duplicate queued leftovers");
            Check(ArrangeUndo.StartLatest(),"partial stack retains undo after remainder cannot fit");MelonCoroutines.Drain();
            Check(outside.unitCount==10&&inside.unitCount==4,"undo removes only the merged amount");



            Reset();var mergedSource=new GameGridInventory(4,4);var mergedTarget=new GameGridInventory(2,2);
            var donor=Item("merge",1,1,3,2,count:3);var receiver=Item("merge",1,1,count:4);receiver.StackLimit=12;donor.StackLimit=receiver.StackLimit;
            mergedSource.Add(donor);mergedTarget.Add(receiver);Windows(mergedSource,mergedTarget);
            string mergeBefore=Pose(mergedSource)+Pose(mergedTarget);
            Drop(mergedSource,mergedTarget,donor);
            Check(donor.parentInventory==null&&donor.unitCount==0&&receiver.unitCount==7,"full stack detaches exact source instance");
            SettingsRuntime.SetBatch(true);
            Check(SettingsRuntime.Gui!.Model.TrySet(SettingsBinding.Undo,new(KeyCode.R,true),out _),"bind existing undo hotkey");
            Input.Frame(KeyCode.LeftControl,KeyCode.R);SettingsRuntime.Gui.Update();MelonCoroutines.Drain();Input.Frame();SettingsRuntime.SetBatch(false);
            Check(Pose(mergedSource)+Pose(mergedTarget)==mergeBefore&&ReferenceEquals(mergedSource.childItems.Single(),donor)&&!ArrangeUndo.StartLatest(),"hotkey restores fully merged original instance and consumes record");

            Reset();var groupMixSource=new GameGridInventory(6,6);var groupMixTarget=new GameGridInventory(6,6);
            var vanillaMoved=Item("first",1,1,1,1);var modMoved=Item("second",1,1,2,2);
            groupMixSource.Add(vanillaMoved);groupMixSource.Add(modMoved);Windows(groupMixSource,groupMixTarget);
            string beforeGroupMix=Pose(groupMixSource)+Pose(groupMixTarget);
            RenderHandler.RaycastInventory=groupMixTarget;
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true,NativeDropAction=()=>
                groupMixTarget.TryInventorySlot(vanillaMoved,1,GridShape.Rect(1,1,4,4),vanillaMoved.state).TryAcceptOnce()};
            ItemMultiSelectHandler.current.selectedItems.AddRange(new[]{vanillaMoved,modMoved});
            ItemMultiSelectHandler.current.EndGroupDrag();Execute();
            Check(groupMixTarget.childItems.Count==2,"native group full move and mod remainder committed");
            Check(InventorySortHelper.Undo(groupMixTarget),"existing native undo endpoint dispatches insertion");MelonCoroutines.Drain();
            Check(Pose(groupMixSource)+Pose(groupMixTarget)==beforeGroupMix,"group undo includes already accepted native instance");
            Reset();var stackFaultSource=new GameGridInventory(4,4);var stackFaultTarget=new GameGridInventory(1,1);
            var stackFaultItem=Item("same",1,1,count:10);var stackFaultReceiver=Item("same",1,1,count:4);stackFaultReceiver.StackLimit=20;stackFaultItem.StackLimit=stackFaultReceiver.StackLimit;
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

            var trials=ClosedInsertSelection.Trials(8).ToArray();
            Check(trials.Length==7&&trials.Take(5).Select(t=>t.Rank).SequenceEqual(Enumerable.Range(0,5))
                &&trials.Skip(5).Select(t=>t.Rank).SequenceEqual(new[]{0,1})&&trials.Sum(t=>t.Nodes)==375000,
                "closed ranking uses exactly five local attempts and two budgeted global attempts");

            var area=new bool[5,3];for(int y=0;y<3;y++)for(int x=0;x<5;x++)area[x,y]=true;
            var trialBar=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});
            var trialBlock=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1)});
            LayoutItem Piece(string name,ShapeMask shape)=>new(){StableId=name,ItemId=name,Orientations=new[]{new Orientation(0,shape,false)}};
            var packing=new LayoutProblem{Width=5,Height=3,Usable=area,Items=new[]{Piece("p0",trialBar),Piece("p1",trialBar),Piece("p2",trialBar)}};
            var packedBefore=new[]{0,1,2}.Select(y=>new Placement("p"+y,1,y,0,trialBar,"~unknown",false)).ToArray();
            var packed=ClosedInsertSelection.Run(trials[0],packing,packedBefore,new[]{Piece("next",trialBlock)},
                new Dictionary<string,int>{{"next",3}},()=>false);
            Check(packed!=null&&packed.Plan.Nodes==0&&packed.Plan.SearchStop is "local" or "direct"&&packed.Units==3,
                "closed local pass uses the existing local kernel and never enters global search");
            var partialPlan=(packed??throw new InvalidOperationException("local witness absent")).Plan;
            ClosedInsertSelection.Candidate Rank(int r,string[] ids,int units,int moved)
                =>new(r,partialPlan with{IncomingIds=ids},units,moved);
            var one=Rank(0,new[]{"a"},4,0);var two=Rank(2,new[]{"a","b"},2,3);
            Check(ReferenceEquals(ClosedInsertSelection.Choose(one,two),two),"partial candidates compare pieces before units");
            var moreUnits=Rank(3,new[]{"a","c"},5,4);
            Check(ReferenceEquals(ClosedInsertSelection.Choose(two,moreUnits),moreUnits),"partial candidates compare units before movement");
            var fewerMoves=Rank(4,new[]{"a","c"},5,1);
            Check(ReferenceEquals(ClosedInsertSelection.Choose(moreUnits,fewerMoves),fewerMoves),"partial candidates prefer fewer moved residents");
            var earlier=Rank(1,new[]{"a","c"},5,1);
            Check(ReferenceEquals(ClosedInsertSelection.Choose(fewerMoves,earlier),earlier),"partial equal work chooses the higher-ranked page");

            var choice=new ClosedInsertSelection.Decision(5,2);
            var firstTrial=choice.Take()??throw new InvalidOperationException("no first ticket");
            choice.Offer(firstTrial,one);
            var laterTrial=choice.Take()??throw new InvalidOperationException("partial stopped scheduling");
            Check(!choice.Complete&&ReferenceEquals(choice.Best,one)&&laterTrial.Rank==1,
                "a partial local placement retains its witness and continues to another page");
            var fullLater=Rank(laterTrial.Rank,new[]{"a","b"},2,1);
            choice.Offer(laterTrial,fullLater);
            Check(choice.Complete&&ReferenceEquals(choice.Best,fullLater)&&choice.Take()==null,
                "the first full result wins without capturing later pages");

            Reset();
            var parent=new GameGridInventory(10,8);
            var cabinet=Item("tab-cabinet",1,1,2,2);parent.Add(cabinet);
            var physicalPages=new[]{new GameGridInventory(4,4),new GameGridInventory(4,4),new GameGridInventory(4,4)};
            var tabStrip=new MachineryTabs{selected=1};tabStrip.Tabs.AddRange(physicalPages);
            foreach(var page in physicalPages)page.Owner=cabinet;
            var tabRow=new MachineryPanelRow();
            tabRow.Panels.Add("storage",new MachineryPanel("storage",tabStrip));
            cabinet.contentWindow=new PixelWindow{Visible=false,childElement=tabRow};
            Windows(parent);
            var multiScope=ClosedInsertScope.Capture(cabinet);
            Check(multiScope!=null&&multiScope.NativeOrder.Select(x=>x.Tab).SequenceEqual(new[]{2,3,1})&&multiScope.Current(),
                "closed scope keeps exact native selected then reverse page order");
            var exactScope=ClosedInsertScope.Capture(cabinet,physicalPages[2]);
            Check(exactScope!=null&&exactScope.Specified&&exactScope.NativeOrder.Single().Tab==3,
                "explicit tab has exact page identity and cannot fall through to other pages");
            tabStrip.selected=0;
            Check(multiScope?.Current()==false&&exactScope?.Current()==false,"changing selected tab invalidates an earlier request");
            tabStrip.selected=1;cabinet.contentWindow.Visible=true;
            Check(exactScope?.Current()==false,"opening a closed window invalidates the request");
            cabinet.contentWindow.Visible=false;
            cabinet.modifiedShape.minX=3;
            Check(multiScope?.Current()==false,"moving the native storage item invalidates request");
            cabinet.modifiedShape.minX=2;tabRow.searchUsingPriority=true;
            Check(ClosedInsertScope.Capture(cabinet)==null&&ClosedInsertScope.Capture(cabinet,physicalPages[2])!=null,
                "unsupported native priority ordering stays native while explicit page is still knowable");
            tabRow.searchUsingPriority=false;
            EmporiumEntry.Instance=new(){showcaseElement=physicalPages[2]};
            Check(ClosedInsertScope.Capture(cabinet,physicalPages[2])==null,"closed scope excludes display case");
            EmporiumEntry.Instance=null;

            // Full 800-cell capture/direct-commit timings, API doubles only.
            var perf=new List<object>();
            Reset();var largeSource=new GameGridInventory(8,8);var largeTarget=new GameGridInventory(16,30);
            largeTarget.Add(Item("bar",7,1,4,0));largeTarget.Add(Item("bar",7,1,4,1));int block=0;
            for(int y=2;y<30;y++)for(int x=0;x<16;x+=4)
            {if(block++<26){largeTarget.Add(Item("tile",2,1,x,y));largeTarget.Add(Item("tile",2,1,x+2,y));}else largeTarget.Add(Item("tile",4,1,x,y));}
            var largeGun=Item("pistol",8,2);largeSource.Add(largeGun);var passive=Item("bottle",1,1,6,6);largeSource.Add(passive);
            passive.state.dict[TemperatureDriftGuard.TemperatureTag]=new(){identifier=TemperatureDriftGuard.TemperatureTag,valueDouble=20};Windows(largeSource,largeTarget);
            bool injectedTemperature=false;MelonLogger.BeforeMsg=line=>{if(!injectedTemperature&&line=="Smart insert transfer snapshots captured."){injectedTemperature=true;passive.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble=21;}};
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
