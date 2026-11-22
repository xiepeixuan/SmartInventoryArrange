using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// One active coroutine/worker and one newest pending request. No idle scanning.
internal static class SmartInsertController
{
    private static SmartInsertRequest? _pending;
    private static Task<SmartInventoryArrange.Core.InsertPlan>? _worker;
    private static bool _running;
    private static long _epoch;
    private static string _cancelReason="explicit-cancel";
    internal static bool Busy=>_running||(_worker!=null&&!_worker.IsCompleted);
    internal static bool RequestCurrent(long epoch)=>epoch==Volatile.Read(ref _epoch);
    internal static int PendingCount=>_pending==null?0:1;
    internal static string LastOutcome {get;private set;}="";
    internal static void Cancel(string reason="explicit-cancel")
    {
        if(_pending==null&&!Busy)return;
        var pending=_pending;_cancelReason=reason;Interlocked.Increment(ref _epoch);_pending=null;
        SmartInsertFeedback.Cancel();
        if(pending!=null)LogQueuedCancellation(pending,reason);
    }
    private static void LogQueuedCancellation(SmartInsertRequest request,string reason)
    {
        request.Timing.Finish("cancelled",request.Work);
        LastOutcome="cancelled";var error=new SortErrorRecord(source:"smart-insert"){Stage="smart-insert-queued"};
        SmartInsertFeedback.Cancel(request.Feedback);
        error.Write(new OperationCanceledException(reason),warning:true,category:"cancelled");
        MonoLog.Msg($"SIA_INSERT_CANCEL id={error.Id}, stage=queued, requested={request.Items.Length}, inventory={NativeIdentity.Of(request.Target.Inventory)}, reason={OneLine(reason)}");
    }
    internal static SmartInsertRequest? Capture(GameGridInventory target,IReadOnlyList<(GameItem Item,int Amount)> items,ClosedInsertScope? closed=null,long released=0)
    {
        NativeIdentity.AssertMainThread();
        if(!SettingsRuntime.AutoInsert||!SmartArrangeMod.Lifecycle.Enabled||items.Count==0||items.Count>256||
            SettingsRuntime.Gui?.Model.IsOpen==true||BatchInventoryPolicy.IsMachineModuleArea(target)||!GeneralHelper.MayPlayerInsertInto(target))return null;
        var windows=OpenInventories.Snapshot(requireSortable:false);
        var visible=windows.FirstOrDefault(t=>ReferenceEquals(t.Inventory,target));
        if(closed==null&&(visible==null||!InventorySortHelper.MaySort(target)||!InventorySortHelper.CanSort(target)))return null;
        if(closed!=null&&(!SettingsRuntime.IncludeHiddenPages||!closed.Current()))return null;
        visible??=new(target,"",closed?.Window,closed?.Window.childElement);
        var seen=new HashSet<GameItem>();var requests=new List<SmartInsertItem>();
        var sourceWindows=new Dictionary<IntPtr,OpenInventories.Target?>();
        foreach(var (item,amount) in items)
        {
            if(item==null||!seen.Add(item)||item.parentInventory is not GameGridInventory source||ReferenceEquals(source,target)||closed?.Pages.Any(p=>ReferenceEquals(p.Grid,source))==true||
                ExpandedStorageHost.Is(item)||!item.MayRemove()||
                !(closed==null?target.MayHaveValidInventorySlot(item):closed.NativeOrder.Any(p=>p.Grid.MayHaveValidInventorySlot(item))))continue;
            var sourceId=NativeIdentity.Of(source);
            if(!sourceWindows.TryGetValue(sourceId,out var sourceWindow))
            {
                sourceWindow=windows.FirstOrDefault(t=>ReferenceEquals(t.Inventory,source));
                // The source never gets sorted by this transaction. A showcase
                // can allow taking an item even when it cannot be sorted.
                if(sourceWindow!=null&&(BatchInventoryPolicy.IsMachineModuleArea(source)||
                    (!BatchInventoryPolicy.IsShowcase(source)&&(!InventorySortHelper.MaySort(source)||!InventorySortHelper.CanSort(source)))))
                    sourceWindow=null;
                sourceWindows.Add(sourceId,sourceWindow);
            }
            if(sourceWindow==null)continue;
            int requested=Math.Min(amount,Math.Min(item.unitCount,item.MaxNumRemove()));if(requested<1)continue;
            requests.Add(new(item,source,requested,item.unitCount,UndoInventory.Geometry(item.modifiedShape),"\u0001insert:"+item.identifier+"\u001f"+item.uniqueId.ToString("D10")+":"+requests.Count.ToString("D4"),sourceWindow));
        }
        if(requests.Count==0)return null;
        return new(visible,requests.ToArray(),Volatile.Read(ref _epoch),SmartArrangeMod.Lifecycle.Generation,SettingsRuntime.DefaultOrientation,SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve),new()){ClosedScope=closed,Timing=new(released)};
    }
    internal static void Queue(SmartInsertRequest request)
    {
        if(!SettingsRuntime.AutoInsert)return;
        request.Timing.NativeFinished();
        if(request.ClosedScope is {} scope)
        {
            request.Timing.Operation=scope.Specified?"A":"B";
            request.Timing.Pages=scope.NativeOrder.Length;
        }
        // Original drag handlers have completed; retain only still-present leftovers.
        var items=request.Items.Where(i=>ReferenceEquals(i.Item.parentInventory,i.Source)&&i.Item.unitCount>0)
            .Select(i=>i with{Amount=Math.Min(i.Item.unitCount,Math.Max(0,i.Amount-Math.Max(0,i.ObservedCount-i.Item.unitCount)))}).Where(i=>i.Amount>0).Select(i=>i with{ObservedCount=i.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(i.Item.modifiedShape)}).ToArray();
        if(items.Length==0)
        {
            request.Timing.Geometry(Usable(request.Target.Inventory));
            request.Timing.Finish("native-only",request.Work);return;
        }
        if(request.Undo.Invalid||request.Items.Any(i=>!request.Undo.MatchesNativeRemainder(i))){LogQueuedCancellation(request,"native-drop-undo-untracked");return;}
        _pending=request with{Items=items,Epoch=Volatile.Read(ref _epoch),Feedback=SmartInsertFeedback.Queue(request.Target,request.Lifecycle,items.Sum(i=>(long)i.Amount),request.ClosedScope)};
        if(request.ClosedScope!=null)PostInsertArrange.RoomMakingClaimed();
        else PostInsertArrange.RoomMakingQueued(request.Target.Inventory);
    }
    internal static void Tick()
    {
        if(_worker?.IsCompleted==true&&!_running){if(_worker.IsFaulted)_ = _worker.Exception;_worker=null;}
        if(!SettingsRuntime.AutoInsert||!SmartArrangeMod.Lifecycle.Enabled){Cancel("option-or-lifecycle-disabled");return;}
        if(Busy||_pending==null||SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||OpenInventoryBatch.PendingCount>0)return;
        var request=_pending;_pending=null;
        string? reason=EligibilityFailure(request);
        if(reason!=null){LogQueuedCancellation(request,reason);return;}
        _running=true;
        SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Capture);
        try{GameWork.StartCoroutine(Execute(request));}
        catch(Exception ex){_running=false;request.Timing.Finish("start-failed",request.Work);SmartInsertFeedback.Failed(request.Feedback,false);SortErrorRecord.External("smart-insert-start",ex);}
    }
    private static bool Eligible(SmartInsertRequest r,bool committing=false)
        =>EligibilityFailure(r,committing)==null;
    private static string? EligibilityFailure(SmartInsertRequest r,bool committing=false)
    {
        if(!StartupCompatibility.Available(CompatFeature.MakeRoom))return "compatibility-disabled";
        if(r.Epoch!=Volatile.Read(ref _epoch))return "request-invalidated: "+_cancelReason;
        if(!SmartArrangeMod.Lifecycle.IsCurrent(r.Lifecycle))return "lifecycle-changed";
        if(!SettingsRuntime.AutoInsert)return "option-disabled";
        if(r.DefaultOrientation!=SettingsRuntime.DefaultOrientation)return "orientation-setting-changed";
        if(r.KeepContainers!=SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve))return "arrange-mode-changed";
        if(!Application.isFocused)return "application-unfocused";
        if(SettingsRuntime.Gui?.Model.IsOpen==true)return "settings-window-open";
        if(ItemMouseDragHandler.current?.IsDraggingItem==true)return "single-drag-active";
        if(ItemMultiSelectHandler.current?.IsGroupDragging==true)return "group-drag-active";
        if(r.ClosedScope is {} scope)
        {
            if(!SettingsRuntime.IncludeHiddenPages||!scope.Current())return "closed-page-visibility-or-owner-changed";
        }
        else if(!OpenInventories.Contains(r.Target))return "target-closed-or-rebound inventory="+NativeIdentity.Of(r.Target.Inventory);
        foreach(var i in r.Items)
        {
            string? field=!OpenInventories.Contains(i.SourceWindow,requireSortable:!committing&&!BatchInventoryPolicy.IsShowcase(i.Source))?"source-closed-or-rebound":committing?null:
                !ReferenceEquals(i.Item.parentInventory,i.Source)?"source-parent":i.Item.unitCount!=i.ObservedCount?$"source-count expected={i.ObservedCount} actual={i.Item.unitCount}":
                UndoInventory.Geometry(i.Item.modifiedShape)!=i.QueuedGeometry?"source-pose":null;
            if(field!=null)return field+" inventory="+NativeIdentity.Of(i.Source)+" item="+i.Item.identifier+":"+i.Item.uniqueId;
        }
        return null;
    }
    private static int Usable(GameGridInventory inventory)
    {
        var shape=inventory.inventoryShape;
        int cells=0,w=shape.width,h=shape.height,x0=shape.minX,y0=shape.minY;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(shape.Get(x+x0,y+y0)==0)cells++;
        return cells;
    }
    private static string OneLine(string value)=>value.Replace('\r',' ').Replace('\n',' ').Replace('\u001f','/');
    private static IEnumerator Execute(SmartInsertRequest request)
    {
        InventoryTransaction? tx=null;
        InventoryTransaction.LightInsertPage? light=null;
        SmartInsertTransaction? transfer=null;
        LayoutItem[]? models=null;
        InsertPlan? result=null,solved=null;
        string stage="capture";
        var error=new SortErrorRecord(source:"smart-insert");
        var budget=new CaptureFrameBudget(CaptureFrameClock.Baseline());
        var snapshots=Array.Empty<InsertInventorySnapshot>();
        string? cancellation=null;bool reported=false;

        void Check()
        {
            string? reason=EligibilityFailure(request);
            if(reason==null)return;
            cancellation??=reason;
            if(request.Epoch==Volatile.Read(ref _epoch))Cancel(reason);
            throw new OperationCanceledException(reason);
        }
        bool CommitEligible()=>EligibilityFailure(request,true) is {} reason?throw new OperationCanceledException(reason):true;
        IEnumerable<int> Capture(IEnumerable<int> actions)
        {
            using var steps=actions.GetEnumerator();
            bool done=false;
            while(!done)
            {
                Check();
                if(budget.BeginFrame(CaptureFrameClock.Delta(),false,Input.mouseScrollDelta.y!=0))
                {
                    try{done=budget.RunSlice(steps);}
                    finally{budget.EndFrame();}
                }
                if(!done)yield return 0;
            }
        }
        IEnumerable<int> CaptureSafety()
        {
            var target=request.Target.Inventory;
            snapshots=request.Items.Select(i=>i.Source).Append(target).Distinct().Select(i=>new InsertInventorySnapshot(i)).ToArray();
            foreach(var snapshot in snapshots)
            {
                stage=ReferenceEquals(snapshot.Inventory,target)?"capture-target-safety":"capture-source";
                foreach(var step in snapshot.Capture())yield return step;
            }
        }
        IEnumerable<int> Search(LayoutProblem problem,IReadOnlyList<Placement> originals,InsertPlanner.Pass pass,int betterThan)
        {
            Check();
            long epoch=request.Epoch,start=InsertTiming.Start();
            var detached=models!;
            long left=request.Work.Remaining;
            var work=request.Work.For(problem,detached.Length);
            _worker=GameWork.Run(token=>request.Timing.Solve(problem,originals,detached,request.DropAnchor,pass,betterThan,250000,work,left,
                ()=>token.IsCancellationRequested||epoch!=Volatile.Read(ref _epoch)));
            while(!_worker.IsCompleted)
            {
                var reason=EligibilityFailure(request);
                if(reason!=null&&cancellation==null)
                {
                    cancellation=reason;
                    if(RequestCurrent(request.Epoch))Cancel(reason);
                }
                yield return 0;
            }
            if(cancellation!=null)throw new OperationCanceledException(cancellation);
            solved=_worker.GetAwaiter().GetResult();_worker=null;Check();
            request.Timing.Phase(pass==InsertPlanner.Pass.LocalOnly?"local":"global",start);
            request.Timing.Nodes+=solved.Nodes;request.Timing.Probes+=solved.LocalProbes;
        }

        IEnumerable<int> Flow()
        {
            if(request.ClosedScope!=null)
            {
                var operation=new ClosedInsertOperation(request);
                foreach(var step in operation.Run(Capture,Check,CommitEligible,planWorker=>_worker=planWorker))yield return step;
                LastOutcome=operation.Success?"inserted":"no-layout";
                Log(LastOutcome,operation.Plan);
                yield break;
            }
            var target=request.Target.Inventory;
            Check();
            // This fingerprint guards native transfers/callbacks, not the
            // solver input. Light geometry never reads any ordering payloads.
            long safetyStart=InsertTiming.Start();
            foreach(var step in Capture(CaptureSafety()))yield return step;
            request.Timing.Phase("captureTransfer",safetyStart);
            MonoLog.Msg("Smart insert transfer snapshots captured.");
            var receivers=target.childItems;
            bool stack=request.Items.Any(i=>receivers.Any(o=>o.identifier==i.Item.identifier&&o.MayStack(i.Item)&&o.GetStackSlot(i.Item) is {numTransfer:>0}));
            if(stack)
            {
                stage="native-stack";SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);
                long commitStart=InsertTiming.Start();
                int stacked=SmartInsertStacks.Try(request,snapshots,()=>Eligible(request,true));
                if(stacked>0)request.Timing.Commit(commitStart);
                if(stacked>0)
                {
                    var remaining=request.Items.Select(i=>i with{Amount=Math.Min(i.Item.unitCount,Math.Max(0,i.Amount-(i.ObservedCount-i.Item.unitCount))),
                        ObservedCount=i.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(i.Item.modifiedShape)})
                        .Where(i=>i.Amount>0&&ReferenceEquals(i.Item.parentInventory,i.Source)).ToArray();
                    request.Undo.Publish();
                    SmartInsertFeedback.Stacked(request.Feedback,stacked);
                    request.Timing.Involved=1;
                    request.Timing.Geometry(Usable(target));
                    if(remaining.Length>0){_pending=request with{Items=remaining};SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Queued);}
                    else{SmartInsertFeedback.Success(request.Feedback,false);request.Timing.Finish("stacked",request.Work);}
                    LastOutcome="stacked";
                    MonoLog.Msg($"Smart insert: outcome=stacked, acceptedUnits={stacked}, remainingItems={remaining.Length}, nodes=0, rollback=not-needed.");
                    reported=true;
                    yield break;
                }
            }
            stage="capture-light";
            long stamp=InsertTiming.Start();
            foreach(var step in Capture(InventoryTransaction.LightInsertPage.Steps(target,request.KeepContainers,v=>light=v)))yield return step;
            models=request.Items.Select(i=>InventoryTransaction.CaptureInsertGeometryModel(i.Item,i.Id,request.DefaultOrientation)).ToArray();
            request.Timing.Capture(1,"light",stamp);light!.AssertCurrent();
            request.SelectBudget(InsertBudgetTable.Usable(light.Problem.Usable),1);
            stage="solve";
            SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Solve);
            foreach(var step in Search(light.Problem,light.Originals,InsertPlanner.Pass.LocalOnly,0))yield return step;
            result=solved!;
            bool full=result.IncomingIds.Length<result.MaxByArea&&request.Work.Remaining>0;
            if(full)
            {
                stamp=InsertTiming.Start();
                var preflight=request.Work.For(light.Problem,models.Length);
                full=InsertPlanner.MightImproveCore(light.Problem,light.Originals,models,result.IncomingIds.Length,preflight);
                request.Timing.Phase("necessary",stamp);
                if(!full&&!preflight.Stopped)request.Timing.Early++;
            }
            if(full)
            {
                stage="capture-target-model";stamp=InsertTiming.Start();
                foreach(var step in Capture(InventoryTransaction.CaptureSteps(target,request.KeepContainers,value=>tx=value)))yield return step;
                light.AssertCurrent();
                models=request.Items.Select(i=>InventoryTransaction.CaptureInsertModel(i.Item,i.Id,request.DefaultOrientation)).ToArray();
                request.Timing.Capture(1,"full",stamp);
                stage="solve";
                foreach(var step in Search(tx!.Problem,tx.OriginalPlacements,InsertPlanner.Pass.GlobalOnly,result.IncomingIds.Length))yield return step;
                if(solved!.Complete)
                    result=tx.OrderInsertPlan(solved,request.Items.Select(i=>InstanceOrderNative.ReadRaw(i.Item,i.Id).Materialize()).ToArray());
                else
                {
                    result=result with{Nodes=solved.Nodes,Attempts=solved.Attempts,SearchStop=result.Complete?result.SearchStop:solved.SearchStop};
                    tx=null;
                }
            }
            if(!result.Complete)
            {LastOutcome="no-layout";SmartInsertFeedback.NoLayout(request.Feedback);Log("no-layout",result);yield break;}
            foreach(var snapshot in snapshots)snapshot.AssertOriginal("insert-capture-complete",true);
            MonoLog.Msg("Smart insert transfer snapshots before commit.");
            stage="commit";
            SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);
            if(SettingsRuntime.ShowSmartInsertStatus||SettingsRuntime.ShowArrangeNotifications)yield return 0;
            Check();
            stamp=InsertTiming.Start();
            light.AssertCurrent();
            transfer=tx!=null?new(tx,request,snapshots):new(light,request,snapshots);
            try{transfer.Commit(result,CommitEligible);}
            finally{request.Timing.Commit(stamp);}
            request.Timing.Phase("commit-verify-undo",stamp);
            request.Timing.Involved=1;
            var old=light.Originals.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
            request.Timing.Moved=result.Placements.Count(p=>old.TryGetValue(p.StableId,out var q)&&
                (p.X!=q.X||p.Y!=q.Y||p.GameOrientation!=q.GameOrientation||p.Mask.Signature!=q.Mask.Signature));
            LastOutcome="inserted";
            SmartInsertFeedback.Stacked(request.Feedback,transfer.AcceptedUnits);
            SmartInsertFeedback.Success(request.Feedback,transfer.AcceptedItems<request.Items.Length||transfer.AcceptedUnits<request.Items.Sum(i=>(long)i.Amount));
            Log("inserted",result);
        }

        using var flow=Flow().GetEnumerator();
        try
        {
            for(;;)
            {
                Exception? exception=null;bool more=false;
                try{more=flow.MoveNext();}
                catch(Exception ex){exception=ex;}
                if(exception!=null){Fail(exception);yield break;}
                if(!more)yield break;
                request.Timing.WaitFrame();
                yield return null;
            }
        }
        finally
        {
            _running=false;
            if(!reported)Fail(new OperationCanceledException(request.Epoch!=Volatile.Read(ref _epoch)?"request-invalidated: "+_cancelReason:"host-coroutine-disposed"));
            if(_worker?.IsCompleted==true){if(_worker.IsFaulted)_ = _worker.Exception;_worker=null;}
        }
        void Fail(Exception ex)
        {
            LastOutcome=ex is OperationCanceledException?"cancelled":"failed";
            if(ex is OperationCanceledException)cancellation??=EligibilityFailure(request);
            if(cancellation!=null&&ex is OperationCanceledException)ex=new OperationCanceledException(cancellation,ex);
            error.Stage="smart-insert-"+stage+" rollback="+(transfer?.RollbackStatus??"not-started");
            error.Write(ex,warning:LastOutcome=="cancelled",category:LastOutcome);
            if(LastOutcome=="cancelled")MonoLog.Msg($"SIA_INSERT_CANCEL id={error.Id}, stage={stage}, reason={OneLine(ex.Message)}");
            if(LastOutcome=="cancelled")SmartInsertFeedback.Cancelled(request.Feedback);
            else SmartInsertFeedback.Failed(request.Feedback,transfer?.RollbackStatus=="restored-verified");
            Log(LastOutcome,result);
        }
        void Log(string outcome,SmartInventoryArrange.Core.InsertPlan? plan)
        {
            reported=true;
            request.Timing.Finish(outcome,request.Work);
            string nodes=plan?.Nodes.ToString()??((stage is "solve" or "commit")?"unknown":"0"),attempts=plan?.Attempts.ToString()??((stage is "solve" or "commit")?"unknown":"0");
            string poses=outcome=="no-layout"&&models!=null?string.Join("|",models.Take(4).Select(i=>string.Join("/",i.Orientations.Select(o=>$"{o.Mask.Width}x{o.Mask.Height}@{o.GameOrientation}")))):"-";
            MonoLog.Msg($"Smart insert: outcome={outcome}, requested={request.Items.Length}, acceptedItems={transfer?.AcceptedItems??0}, acceptedUnits={transfer?.AcceptedUnits??0}, direct={plan?.Direct??false}, nodes={nodes}, attempts={attempts}, rollback={transfer?.RollbackStatus??"not-started"}, id={error.Id}, stage={stage}, grid={(tx?.Width??light?.Problem.Width)?.ToString()??"unknown"}x{(tx?.Height??light?.Problem.Height)?.ToString()??"unknown"}, residentItems={(tx?.MovableCount??light?.Problem.Items.Count)?.ToString()??"unknown"}, fixed={(tx?.FixedCount??light?.Problem.Fixed.Count)?.ToString()??"unknown"}, localMoves={plan?.LocalMoves??0}, localProbes={plan?.LocalProbes??0}, localBudget={plan?.LocalBudgetLimited??false}, stop={plan?.SearchStop??"-"}, defaultOrientation={request.DefaultOrientation}, preserve={request.KeepContainers}, incomingPoses={poses}.");
        }
    }
}

[HarmonyPatch(typeof(ItemMouseDragHandler),"EndDrag")]
internal static class SmartInsertSingleDrop
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.MakeRoom,typeof(SmartInsertSingleDrop));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.MakeRoom,__exception,__originalMethod);

    private static readonly System.Reflection.FieldInfo Item=AccessTools.Field(typeof(ItemMouseDragHandler),"currentItem");
    private static readonly System.Reflection.FieldInfo Target=AccessTools.Field(typeof(ItemMouseDragHandler),"lastInventory");
    private static readonly System.Reflection.FieldInfo TargetItem=AccessTools.Field(typeof(ItemMouseDragHandler),"lastItem");
    private static readonly System.Reflection.FieldInfo Amount=AccessTools.Field(typeof(ItemMouseDragHandler),"currentRemove");
    private static readonly System.Reflection.FieldInfo? LastSlot=AccessTools.Field(typeof(ItemMouseDragHandler),"lastSlot");
    private static void Prefix(ItemMouseDragHandler __instance,object[] __args,out SmartInsertRequest? __state)
    {
        __state=null;if(!SettingsRuntime.AutoInsert||NativeInsertUndoCapture.Active!=null)return;SmartInsertController.Cancel("new-single-drop");
        try
        {
            if(__args.Length>0&&__args[0] is true||Item.GetValue(__instance) is not GameItem item)return;
            long stamp=InsertTiming.Start();
            var incoming=new[]{(item,(int)Amount.GetValue(__instance)!)};
            var current=Target.GetValue(__instance) as GameInventory;
            var owner=TargetItem.GetValue(__instance) as GameItem;
            if(owner==null&&current is GameGridInventory target)
            {
                __state=SmartInsertController.Capture(target,incoming,released:stamp);
                if(__state!=null&&LastSlot?.GetValue(__instance) is SlotMarker slot&&ReferenceEquals(slot.inventory,target)&&slot.itemGridShape is {} shape)
                    __state=__state with{DropAnchor=new(shape.minX-target.inventoryShape.minX,shape.minY-target.inventoryShape.minY)};
            }
            else if(SettingsRuntime.IncludeHiddenPages&&current==null)
                __state=ClosedInsertDrop.Resolve(owner,item as GameItemElement,incoming,stamp);
            NativeInsertUndoCapture.Active=__state;
        }
        catch(Exception ex){SortErrorRecord.External("smart-insert-drop-observe",ex,true);}
    }
    private static void Postfix(SmartInsertRequest? __state)
    {
        if(__state==null)return;
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        try{SmartInsertController.Queue(__state);}catch(Exception ex){SortErrorRecord.External("smart-insert-drop-complete",ex,true);}
    }
    private static Exception? Finalizer(SmartInsertRequest? __state,Exception? __exception)
    {
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        return __exception;
    }
}

[HarmonyPatch(typeof(ItemMultiSelectHandler),"EndGroupDrag")]
internal static class SmartInsertGroupDrop
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.MakeRoom,typeof(SmartInsertGroupDrop));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.MakeRoom,__exception,__originalMethod);

    private static readonly System.Reflection.FieldInfo Selected=AccessTools.Field(typeof(ItemMultiSelectHandler),"selectedItems");
    private static readonly System.Reflection.MethodInfo Precise=AccessTools.Method(typeof(ItemMultiSelectHandler),"IsPreciseModifierHeld");
    private static void Prefix(ItemMultiSelectHandler __instance,out SmartInsertRequest? __state)
    {
        __state=null;if(!SettingsRuntime.AutoInsert||NativeInsertUndoCapture.Active!=null)return;SmartInsertController.Cancel("new-group-drop");
        try
        {
            long stamp=InsertTiming.Start();
            if((bool)Precise.Invoke(null,null)!)return;
            var items=((IEnumerable)Selected.GetValue(__instance)!).Cast<GameItem>().ToArray();
            var hit=RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if(items.Contains(hit))hit=null;
            var incoming=items.Select(i=>(i,i.unitCount)).ToArray();
            var current=hit==null?RenderHandler.RaycastFindParentElement<GameInventory>(Input.mousePosition):null;
            if(current is GameGridInventory target)__state=SmartInsertController.Capture(target,incoming,released:stamp);
            else if(SettingsRuntime.IncludeHiddenPages&&current==null)__state=ClosedInsertDrop.Resolve(hit,null,incoming,stamp);
            NativeInsertUndoCapture.Active=__state;
        }
        catch(Exception ex){SortErrorRecord.External("smart-insert-group-observe",ex,true);}
    }
    private static void Postfix(SmartInsertRequest? __state)
    {
        if(__state==null)return;
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        try{SmartInsertController.Queue(__state);}catch(Exception ex){SortErrorRecord.External("smart-insert-drop-complete",ex,true);}
    }
    private static Exception? Finalizer(SmartInsertRequest? __state,Exception? __exception)
    {
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        return __exception;
    }
}

[HarmonyPatch]
internal static class SmartInsertDragStart
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.DragLifetime,typeof(SmartInsertDragStart));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.DragLifetime,__exception,__originalMethod);

    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ItemMouseDragHandler),"StartDrag");
        yield return AccessTools.Method(typeof(ItemMultiSelectHandler),"StartGroupDrag");
    }
    private static void Prefix(){FixedPlacementController.Cancel();if(SettingsRuntime.AutoInsert)SmartInsertController.Cancel("new-drag");}
}
