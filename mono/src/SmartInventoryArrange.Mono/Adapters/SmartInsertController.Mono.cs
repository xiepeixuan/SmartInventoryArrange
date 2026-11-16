using System.Collections;
using System.Diagnostics;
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
        LastOutcome="cancelled";var error=new SortErrorRecord(source:"smart-insert"){Stage="smart-insert-queued"};
        SmartInsertFeedback.Cancel(request.Feedback);
        error.Write(new OperationCanceledException(reason),warning:true,category:"cancelled");
        MonoLog.Msg($"SIA_INSERT_CANCEL id={error.Id}, stage=queued, requested={request.Items.Length}, inventory={NativeIdentity.Of(request.Target.Inventory)}, reason={OneLine(reason)}");
    }
    internal static SmartInsertRequest? Capture(GameGridInventory target,IReadOnlyList<(GameItem Item,int Amount)> items)
    {
        NativeIdentity.AssertMainThread();
        if(!SettingsRuntime.AutoInsert||!SmartArrangeMod.Lifecycle.Enabled||items.Count==0||items.Count>256||
            SettingsRuntime.Gui?.Model.IsOpen==true||BatchInventoryPolicy.IsMachineModuleArea(target)||!GeneralHelper.MayPlayerInsertInto(target))return null;
        var windows=OpenInventories.Snapshot(requireSortable:false);
        var visible=windows.FirstOrDefault(t=>ReferenceEquals(t.Inventory,target));
        if(visible==null||!InventorySortHelper.MaySort(target)||!InventorySortHelper.CanSort(target))return null;
        var seen=new HashSet<GameItem>();var requests=new List<SmartInsertItem>();
        var sourceWindows=new Dictionary<IntPtr,OpenInventories.Target?>();
        foreach(var (item,amount) in items)
        {
            if(item==null||!seen.Add(item)||item.parentInventory is not GameGridInventory source||ReferenceEquals(source,target)||
                ExpandedStorageHost.Is(item)||!item.MayRemove()||!target.MayHaveValidInventorySlot(item))continue;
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
        return new(visible,requests.ToArray(),Volatile.Read(ref _epoch),SmartArrangeMod.Lifecycle.Generation,SettingsRuntime.DefaultOrientation,SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve),new());
    }
    internal static void Queue(SmartInsertRequest request)
    {
        if(!SettingsRuntime.AutoInsert)return;
        // Original drag handlers have completed; retain only still-present leftovers.
        var items=request.Items.Where(i=>ReferenceEquals(i.Item.parentInventory,i.Source)&&i.Item.unitCount>0)
            .Select(i=>i with{Amount=Math.Min(i.Item.unitCount,Math.Max(0,i.Amount-Math.Max(0,i.ObservedCount-i.Item.unitCount)))}).Where(i=>i.Amount>0).Select(i=>i with{ObservedCount=i.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(i.Item.modifiedShape)}).ToArray();
        if(items.Length==0)return;
        if(request.Undo.Invalid||request.Items.Any(i=>!request.Undo.MatchesNativeRemainder(i))){LogQueuedCancellation(request,"native-drop-undo-untracked");return;}
        _pending=request with{Items=items,Epoch=Volatile.Read(ref _epoch),Feedback=SmartInsertFeedback.Queue(request.Target,request.Lifecycle,items.Sum(i=>(long)i.Amount))};
        PostInsertArrange.RoomMakingQueued(request.Target.Inventory);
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
        catch(Exception ex){_running=false;SmartInsertFeedback.Failed(request.Feedback,false);SortErrorRecord.External("smart-insert-start",ex);}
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
        if(!OpenInventories.Contains(r.Target))return "target-closed-or-rebound inventory="+NativeIdentity.Of(r.Target.Inventory);
        foreach(var i in r.Items)
        {
            string? field=!OpenInventories.Contains(i.SourceWindow,requireSortable:!committing&&!BatchInventoryPolicy.IsShowcase(i.Source))?"source-closed-or-rebound":committing?null:
                !ReferenceEquals(i.Item.parentInventory,i.Source)?"source-parent":i.Item.unitCount!=i.ObservedCount?$"source-count expected={i.ObservedCount} actual={i.Item.unitCount}":
                UndoInventory.Geometry(i.Item.modifiedShape)!=i.QueuedGeometry?"source-pose":null;
            if(field!=null)return field+" inventory="+NativeIdentity.Of(i.Source)+" item="+i.Item.identifier+":"+i.Item.uniqueId;
        }
        return null;
    }
    private static string OneLine(string value)=>value.Replace('\r',' ').Replace('\n',' ').Replace('\u001f','/');
    private static IEnumerator Execute(SmartInsertRequest request)
    {
        var whole=Stopwatch.StartNew();InventoryTransaction? tx=null;SmartInsertTransaction? transfer=null;
        string stage="capture";var error=new SortErrorRecord(source:"smart-insert");
        var captureTime=new Stopwatch();var searchTime=new Stopwatch();var commitTime=new Stopwatch();var budget=new CaptureFrameBudget();
        long captureCheck=0,stackCheck=0,modelBuild=0;
        double Ms(long ticks)=>ticks*1000d/Stopwatch.Frequency;
        SmartInventoryArrange.Core.InsertPlan? result=null;string? cancellation=null;bool reported=false;
        var snapshots=Array.Empty<InsertInventorySnapshot>();
        LayoutItem[]? models=null;
        IEnumerable<int> Capture()
        {
            snapshots=request.Items.Select(i=>i.Source).Append(request.Target.Inventory).Distinct().Select(i=>new InsertInventorySnapshot(i)).ToArray();
            foreach(var snapshot in snapshots)
            {
                stage=ReferenceEquals(snapshot.Inventory,request.Target.Inventory)?"capture-target":"capture-source";
                foreach(var step in snapshot.Capture())yield return step;
            }
            stage="capture-target-model";
            foreach(var step in InventoryTransaction.CaptureSteps(request.Target.Inventory,request.KeepContainers,value=>tx=value))yield return step;
        }
        using var steps=Capture().GetEnumerator();
        try
        {
            bool done=false;
            while(!done)
            {
                Exception? failure=null;
                try
                {
                    string? reason=EligibilityFailure(request);if(reason!=null)throw new OperationCanceledException(reason);
                    if(budget.BeginFrame(Time.unscaledDeltaTime*1000d,false,Input.mouseScrollDelta.y!=0))
                    {
                        captureTime.Start();
                        try{do{done=!steps.MoveNext();}while(!done&&steps.Current!=1&&budget.CanContinue());}
                        finally{captureTime.Stop();budget.EndFrame();}
                    }
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null){Fail(failure);yield break;}
                if(!done)yield return null;
            }
            Exception? preparation=null;
            try
            {
                stage="capture-validate";
                long started=Stopwatch.GetTimestamp();
                try{foreach(var s in snapshots)s.AssertOriginal("insert-capture-complete",true);tx!.AssertSnapshotCurrent("insert-capture-complete");}
                finally{captureCheck=Stopwatch.GetTimestamp()-started;}
                stage="native-stack";
                SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);
                started=Stopwatch.GetTimestamp();int stacked;
                try{stacked=SmartInsertStacks.Try(request,snapshots,()=>Eligible(request,true));}
                finally{stackCheck=Stopwatch.GetTimestamp()-started;}
                if(stacked>0)
                {
                    var remaining=request.Items.Select(i=>i with{Amount=Math.Min(i.Item.unitCount,Math.Max(0,i.Amount-(i.ObservedCount-i.Item.unitCount))),
                        ObservedCount=i.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(i.Item.modifiedShape)})
                        .Where(i=>i.Amount>0&&ReferenceEquals(i.Item.parentInventory,i.Source)).ToArray();
                    request.Undo.Publish();
                    SmartInsertFeedback.Stacked(request.Feedback,stacked);
                    if(remaining.Length>0){_pending=request with{Items=remaining};SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Queued);}
                    else SmartInsertFeedback.Success(request.Feedback,false);
                    LastOutcome="stacked";
                    MonoLog.Msg($"Smart insert: outcome=stacked, acceptedUnits={stacked}, remainingItems={remaining.Length}, nodes=0, rollback=not-needed, captureMs={captureTime.Elapsed.TotalMilliseconds:F3}, captureCheckMs={Ms(captureCheck):F3}, nativeStackMs={Ms(stackCheck):F3}, totalMs={whole.Elapsed.TotalMilliseconds:F3}.");
                    reported=true;
                    yield break;
                }
                started=Stopwatch.GetTimestamp();
                CapturedOrder[] order;
                try
                {
                    models=request.Items.Select(i=>InventoryTransaction.CaptureInsertModel(i.Item,i.Id,request.DefaultOrientation)).ToArray();
                    order=request.Items.Select(i=>InstanceOrderNative.ReadRaw(i.Item,i.Id)).ToArray();
                }
                finally{modelBuild=Stopwatch.GetTimestamp()-started;}
                stage="solve";
                SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Solve);
                var residents=tx.Problem;var originals=tx.OriginalPlacements;long epoch=request.Epoch;
                searchTime.Start();
                _worker=GameWork.Run(token=>
                {
                    var plan=InsertPlanner.Plan(residents,originals,models,()=>token.IsCancellationRequested||epoch!=Volatile.Read(ref _epoch),250000,request.DropAnchor);
                    token.ThrowIfCancellationRequested();
                    return !plan.Complete||plan.Direct||plan.LocalMoves>0?plan:tx.OrderInsertPlan(plan,order.Select(i=>i.Materialize()).ToArray());
                });
            }
            catch(Exception ex){preparation=ex;}
            if(preparation!=null){Fail(preparation);yield break;}
            while(!_worker!.IsCompleted)
            {
                string? reason=EligibilityFailure(request);
                if(reason!=null&&cancellation==null)
                {
                    cancellation=reason;
                    // A newer drop has already advanced the epoch and owns the
                    // pending slot. An expired worker must not cancel that drop.
                    if(request.Epoch==Volatile.Read(ref _epoch))Cancel(reason);
                }
                yield return null;
            }
            Exception? solvedFailure=null;
            try
            {
                result=_worker.GetAwaiter().GetResult();_worker=null;searchTime.Stop();var plan=result;
                string? reason=cancellation??EligibilityFailure(request);if(reason!=null)throw new OperationCanceledException(reason);
                if(!plan.Complete){LastOutcome="no-layout";SmartInsertFeedback.NoLayout(request.Feedback);Log("no-layout",plan);yield break;}
            }
            catch(Exception ex){solvedFailure=ex;}
            if(solvedFailure!=null){Fail(solvedFailure);yield break;}
            stage="commit";SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);
            // Let the pending native commit paint once. Commit still performs
            // ALL eligibility, snapshot and native rule checks after this yield.
            if(SettingsRuntime.ShowSmartInsertStatus||SettingsRuntime.ShowArrangeNotifications)yield return null;
            try
            {
                transfer=new(tx!,request,snapshots);commitTime.Start();
                transfer.Commit(result!,()=>EligibilityFailure(request,true) is {} reason?throw new OperationCanceledException(reason):true);commitTime.Stop();LastOutcome="inserted";
                SmartInsertFeedback.Stacked(request.Feedback,transfer.AcceptedUnits);
                SmartInsertFeedback.Success(request.Feedback,transfer.AcceptedItems<request.Items.Length||transfer.AcceptedUnits<request.Items.Sum(i=>(long)i.Amount));
                Log("inserted",result);
            }
            catch(Exception ex){Fail(ex);}
        }
        finally
        {
            _running=false;captureTime.Stop();searchTime.Stop();commitTime.Stop();
            if(!reported)Fail(new OperationCanceledException(request.Epoch!=Volatile.Read(ref _epoch)?"request-invalidated: "+_cancelReason:"host-coroutine-disposed"));
            // Retain an unfinished worker on host coroutine disposal; Busy reaps
            // it only after completion, never starting another concurrent search.
            if(_worker?.IsCompleted==true){if(_worker.IsFaulted)_ = _worker.Exception;_worker=null;}
        }
        void Fail(Exception ex)
        {
            captureTime.Stop();searchTime.Stop();commitTime.Stop();LastOutcome=ex is OperationCanceledException?"cancelled":"failed";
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
            reported=true;whole.Stop();
            string nodes=plan?.Nodes.ToString()??(searchTime.ElapsedTicks>0?"unknown":"0"),attempts=plan?.Attempts.ToString()??(searchTime.ElapsedTicks>0?"unknown":"0");
            string search=plan!=null?$"{plan.SearchMs:F3}":searchTime.ElapsedTicks>0?"unknown":"0.000";
            string poses=outcome=="no-layout"&&models!=null?string.Join("|",models.Take(4).Select(i=>string.Join("/",i.Orientations.Select(o=>$"{o.Mask.Width}x{o.Mask.Height}@{o.GameOrientation}")))):"-";
            MonoLog.Msg($"Smart insert: outcome={outcome}, requested={request.Items.Length}, acceptedItems={transfer?.AcceptedItems??0}, acceptedUnits={transfer?.AcceptedUnits??0}, direct={plan?.Direct??false}, nodes={nodes}, attempts={attempts}, captureMs={captureTime.Elapsed.TotalMilliseconds:F3}, maxCaptureSliceMs={budget.MaxSliceMs:F3}, captureCheckMs={Ms(captureCheck):F3}, nativeStackMs={Ms(stackCheck):F3}, modelBuildMs={Ms(modelBuild):F3}, searchMs={search}, searchWallMs={searchTime.Elapsed.TotalMilliseconds:F3}, commitMs={commitTime.Elapsed.TotalMilliseconds:F3}, totalMs={whole.Elapsed.TotalMilliseconds:F3}, rollback={transfer?.RollbackStatus??"not-started"}, id={error.Id}, stage={stage}, grid={tx?.Width.ToString()??"unknown"}x{tx?.Height.ToString()??"unknown"}, residentItems={tx?.MovableCount.ToString()??"unknown"}, fixed={tx?.FixedCount.ToString()??"unknown"}, localMoves={plan?.LocalMoves??0}, localProbes={plan?.LocalProbes??0}, localBudget={plan?.LocalBudgetLimited??false}, stop={plan?.SearchStop??"-"}, defaultOrientation={request.DefaultOrientation}, preserve={request.KeepContainers}, incomingPoses={poses}.");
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
    private static void Prefix(ItemMouseDragHandler __instance,out SmartInsertRequest? __state)
    {
        __state=null;if(!SettingsRuntime.AutoInsert||NativeInsertUndoCapture.Active!=null)return;SmartInsertController.Cancel("new-single-drop");
        try
        {
            if(TargetItem.GetValue(__instance)!=null||Item.GetValue(__instance) is not GameItem item||Target.GetValue(__instance) is not GameGridInventory target)return;
            __state=SmartInsertController.Capture(target,new[]{(item,(int)Amount.GetValue(__instance)!)});
            if(__state!=null&&LastSlot?.GetValue(__instance) is SlotMarker slot&&ReferenceEquals(slot.inventory,target)&&slot.itemGridShape is {} shape)
                __state=__state with{DropAnchor=new(shape.minX-target.inventoryShape.minX,shape.minY-target.inventoryShape.minY)};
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
            if((bool)Precise.Invoke(null,null)!)return;
            var items=((IEnumerable)Selected.GetValue(__instance)!).Cast<GameItem>().ToArray();
            var hit=RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if(hit!=null&&!items.Contains(hit))return; // native stack/use/assembly wins
            var target=RenderHandler.RaycastFindParentElement<GameInventory>(Input.mousePosition) as GameGridInventory;
            if(target==null)return;
            __state=SmartInsertController.Capture(target,items.Select(i=>(i,i.unitCount)).ToArray());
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
