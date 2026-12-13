using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// A single active mutation lane. Legacy room-making keeps its newest-only
// slot. Distinct queued routing gestures can wait without replacing each other.
internal static class SmartInsertController
{
    private const int MaxQueuedRoutes=8;
    private static SmartInsertRequest? _pending;
    private static readonly Queue<SmartInsertRequest> Routes=new();
    private static PageRouteGesture? _activeRoute;
    private static readonly Queue<(SmartInsertRequest Request,string Reason)> RouteFallbacks=new();
    internal static long RoutingWorld {get;private set;}
    internal static bool NativeFallbackRunning {get;private set;}
    private static Task<SmartInventoryArrange.Core.InsertPlan>? _worker;
    private static bool _running,_runningRoute;
    private static long _epoch;
    private static string _cancelReason="explicit-cancel";
    internal static bool Busy=>_running||(_worker!=null&&!_worker.IsCompleted);
    internal static long Epoch=>Volatile.Read(ref _epoch);
    internal static bool RequestCurrent(long epoch)=>epoch==Volatile.Read(ref _epoch);
    internal static int PendingCount=>(_pending==null?0:1)+Routes.Count;
    internal static bool HasRoutingWork=>_runningRoute||Routes.Count>0;
    internal static bool CanQueueRoute=>Routes.Count<MaxQueuedRoutes;
    private static bool DragInProgress=>ItemMouseDragHandler.current?.IsDraggingItem==true||ItemMultiSelectHandler.current?.IsGroupDragging==true;
    internal static SmartInsertRequest PrepareContent(SmartInsertRequest request)
    {
        bool Overlaps(SmartInsertRequest earlier)=>earlier.Items.Any(a=>request.Items.Any(b=>ReferenceEquals(a.Item,b.Item)));
        if(_pending!=null||Busy&&!_runningRoute||_activeRoute is {} active&&Overlaps(active.Request)||Routes.Any(Overlaps))
        {
            _activeRoute?.Supersede(request.Items);
            foreach(var earlier in Routes)earlier.ContentRoute?.Supersede(request.Items);
            foreach(var fallback in RouteFallbacks)fallback.Request.ContentRoute?.Supersede(request.Items);
            Cancel("replaced-overlapping-content-drop");
        }
        else foreach(var fallback in RouteFallbacks)fallback.Request.ContentRoute?.Supersede(request.Items);
        return request with{Epoch=Epoch};
    }
    internal static string LastOutcome {get;private set;}="";
    internal static void Cancel(string reason="explicit-cancel",bool keepFeedback=false,bool silent=false)
    {
        bool worldChange=reason is "scene-changed" or "mod-disabled" or "host-stopped";
        if(worldChange){RoutingWorld++;RouteFallbacks.Clear();}
        if(PendingCount==0&&!Busy)return;
        var pending=_pending;_cancelReason=reason;Interlocked.Increment(ref _epoch);_pending=null;
        if(!keepFeedback)SmartInsertFeedback.Cancel();
        if(!silent&&pending!=null)LogQueuedCancellation(pending,reason);
        if(worldChange)Routes.Clear();
        else
        {
            while(Routes.Count!=0)AbortRoute(Routes.Dequeue(),reason,drain:false);
            DrainRouteFallbacks();
        }
    }
    internal static void AbortRoute(SmartInsertRequest request,string reason,bool drain=true)
    {
        var route=request.ContentRoute!;
        if(route.Posted||route.RecoveryQueued)return;
        route.RecoveryQueued=true;
        if(!route.WorldCurrent||!GameWork.Running){route.Timing.Done("abandoned",request.Work);return;}
        if(request.Feedback!=null)SmartInsertFeedback.Cancel(request.Feedback);
        MonoLog.Msg($"SIA_INSERT_CANCEL stage=route operation=route reason={OneLine(reason)} partialDrag={request.Items.Any(i=>i.ExplicitPartial)}");
        RouteFallbacks.Enqueue((request,reason));
        if(drain)DrainRouteFallbacks();
    }
    internal static void DrainRouteFallbacks()
    {
        if(_running||NativeFallbackRunning||DragInProgress||PostInsertArrange.Applying||ArrangeUndo.Running||ArrangeUndo.NativeSorting||PageRouteGesture.Active!=null||
            NativeInsertUndoCapture.Active!=null||!GameWork.Running)return;
        NativeFallbackRunning=true;
        try
        {
            while(RouteFallbacks.Count>0&&!DragInProgress&&GameWork.Running)
            {
                var pending=RouteFallbacks.Dequeue();
                pending.Request.ContentRoute!.Recover(pending.Request,pending.Reason);
            }
        }
        finally{NativeFallbackRunning=false;}
    }
    private static void LogQueuedCancellation(SmartInsertRequest request,string reason)
    {

        LastOutcome="cancelled";var error=new SortErrorRecord(source:"smart-insert"){Stage="smart-insert-queued"};
        SmartInsertFeedback.Cancel(request.Feedback);
        error.Write(new OperationCanceledException(reason),warning:true,category:"cancelled");
        MonoLog.Msg($"SIA_INSERT_CANCEL id={error.Id}, stage=queued, requested={request.Items.Length}, inventory={NativeIdentity.Of(request.Target.Inventory)}, operation={(request.ContentRoute==null?"make-room":"route")}, reason={OneLine(reason)}, partialDrag={request.Items.Any(i=>i.ExplicitPartial)}");
    }
    internal static SmartInsertRequest? Capture(GameGridInventory target,IReadOnlyList<(GameItem Item,int Amount)> items,ClosedInsertScope? closed=null,bool selectPage=false,System.Action<string>? reject=null)
    {
        NativeIdentity.AssertMainThread();
        if(!(selectPage?SettingsRuntime.RouteByContents:SettingsRuntime.AutoInsert)||!SmartArrangeMod.Lifecycle.Enabled||items.Count==0||items.Count>256||
            SettingsRuntime.Gui?.Model.IsOpen==true||BatchInventoryPolicy.IsMachineModuleArea(target)||!GeneralHelper.MayPlayerInsertInto(target))return null;
        var windows=OpenInventories.Snapshot(requireSortable:false);
        var visible=windows.FirstOrDefault(t=>ReferenceEquals(t.Inventory,target));
        if(closed==null&&(visible==null||!InventorySortHelper.MaySort(target)||!InventorySortHelper.CanSort(target)))return null;
        if(closed!=null&&(!selectPage&&!SettingsRuntime.IncludeHiddenPages||!closed.Current()))return null;
        visible??=new(target,"",closed?.Window,closed?.Window.childElement);
        var seen=new HashSet<GameItem>();var requests=new List<SmartInsertItem>();
        var sourceWindows=new Dictionary<IntPtr,OpenInventories.Target?>();
        foreach(var (item,amount) in items)
        {
            if(item==null||!seen.Add(item)||item.parentInventory is not GameGridInventory source||ReferenceEquals(source,target)||closed?.Pages.Any(p=>ReferenceEquals(p.Grid,source))==true||
                ExpandedStorageHost.Is(item)){reject?.Invoke("source-identity-or-target");continue;}
            if(!item.MayRemove()){reject?.Invoke("source-removal-denied");continue;}
            if(!(closed==null?target.MayHaveValidInventorySlot(item):closed.NativeOrder.Any(p=>p.Grid.MayHaveValidInventorySlot(item))))
            {reject?.Invoke("page-admission");continue;}
            if(RepackProtection.Holds(item))return null;
            if(!NativeTransferContent.CanStage(item,source,target))
            {reject?.Invoke("counter-callback-unverified");return null;}
            bool output=selectPage&&BatchInventoryPolicy.IsOutputArea(source);
            var sourceId=NativeIdentity.Of(source);
            if(!sourceWindows.TryGetValue(sourceId,out var sourceWindow))
            {
                sourceWindow=windows.FirstOrDefault(t=>ReferenceEquals(t.Inventory,source));
                // The source never gets sorted by this transaction. A showcase
                // can allow taking an item even when it cannot be sorted.
                if(sourceWindow!=null&&(BatchInventoryPolicy.IsMachineModuleArea(source)||
                    (!output&&!BatchInventoryPolicy.IsShowcase(source)&&(!InventorySortHelper.MaySort(source)||!InventorySortHelper.CanSort(source)))))
                    sourceWindow=null;
                sourceWindows.Add(sourceId,sourceWindow);
            }
            if(sourceWindow==null){reject?.Invoke(windows.Any(t=>ReferenceEquals(t.Inventory,source))?"source-not-sortable-or-output":"source-closed");continue;}
            int requested=Math.Min(amount,Math.Min(item.unitCount,item.MaxNumRemove()));
            if(requested!=amount)reject?.Invoke($"partial-drag requested={amount} permitted={requested} count={item.unitCount}");
            if(requested<1)continue;
            requests.Add(new(item,source,requested,item.unitCount,UndoInventory.Geometry(item.modifiedShape),"\u0001insert:"+item.identifier+"\u001f"+item.uniqueId.ToString("D10")+":"+requests.Count.ToString("D4"),sourceWindow){OutputSource=output,ExplicitPartial=amount<item.unitCount});
        }
        if(requests.Count==0)return null;
        return new(visible,requests.ToArray(),Volatile.Read(ref _epoch),SmartArrangeMod.Lifecycle.Generation,SettingsRuntime.DefaultOrientation,SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve),new(){SuppressPublication=requests.Any(x=>x.OutputSource)}){ClosedScope=closed};
    }
    internal static void Queue(SmartInsertRequest request)
    {
        if(!GameWork.AutomaticAllowed)return;
        if(!SettingsRuntime.AutoInsert){request.FacilityNotice?.ShowFailure();return;}
        // Original drag handlers have completed; retain only still-present leftovers.
        var items=request.Items.Where(i=>ReferenceEquals(i.Item.parentInventory,i.Source)&&i.Item.unitCount>0)
            .Select(i=>i with{Amount=Math.Min(i.Item.unitCount,Math.Max(0,i.Amount-Math.Max(0,i.ObservedCount-i.Item.unitCount)))}).Where(i=>i.Amount>0).Select(i=>i with{ObservedCount=i.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(i.Item.modifiedShape)}).ToArray();
        if(items.Length==0)return;
        // Match every member, including the native receipts already obtained.
        // Plan against the entire verified remainder, not a filtered source subset.
        if(request.Undo.Invalid||request.Items.Any(i=>!request.Undo.MatchesNativeRemainder(i)))
        {request.FacilityNotice?.ShowFailure();LogQueuedCancellation(request,"native-drop-undo-untracked");return;}
        var facility=request.FacilityNotice;
        if(facility!=null&&!facility.Matches(items[0].Item,request.ClosedScope!.Owner))
            facility=FacilityDropNotice.For(items[0].Item,request.ClosedScope.Owner);
        _pending=request with{Items=items,Epoch=Volatile.Read(ref _epoch),FacilityNotice=facility,
            Feedback=SmartInsertFeedback.Queue(request.Target,request.Lifecycle,items.Sum(i=>(long)i.Amount),request.ClosedScope,facility)};
        if(request.ClosedScope!=null)PostInsertArrange.RoomMakingClaimed();
        else PostInsertArrange.RoomMakingQueued(request.Target.Inventory);
    }
    internal static void QueueContent(SmartInsertRequest request)
    {
        request=RefreshQueuedOutput(request);
        string? reason=EligibilityFailure(request,checkDrag:false,queued:true);
        if(reason!=null){AbortRoute(request,reason);return;}
        PostInsertArrange.SuspendForRouting();
        Routes.Enqueue(request);
    }

    internal static void Tick()
    {
        DrainRouteFallbacks();
        if(!GameWork.AutomaticAllowed){if(GameWork.Running)Cancel("host-refused",silent:true);return;}
        if(_worker?.IsCompleted==true&&!_running){if(_worker.IsFaulted)_ = _worker.Exception;_worker=null;}
        if(!SmartArrangeMod.Lifecycle.Enabled||!SettingsRuntime.AutoInsert&&!HasRoutingWork){Cancel("option-or-lifecycle-disabled");return;}
        if(Busy||PendingCount==0||SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||OpenInventoryBatch.PendingCount>0)return;
        if(Routes.Count!=0&&DragInProgress)return;
        var request=Routes.Count!=0?Routes.Dequeue():_pending!;
        if(request.ContentRoute==null)_pending=null;
        try
        {
            request=RefreshQueuedOutput(request);
            string? reason=EligibilityFailure(request,queued:true);
            if(reason!=null)
            {
                if(request.ContentRoute!=null)AbortRoute(request,reason);
                else{LogQueuedCancellation(request,reason);SmartInsertFeedback.ShowCancellationReason(reason);}
                return;
            }
        }
        catch(Exception ex) when(request.ContentRoute!=null)
        {
            SortErrorRecord.External("storage-routing-pre-dispatch",ex,true);
            AbortRoute(request,"pre-dispatch-error");return;
        }
        _running=true;_activeRoute=request.ContentRoute;_runningRoute=_activeRoute!=null;
        if(_runningRoute)
            request=request with{Feedback=SmartInsertFeedback.Queue(request.Target,request.Lifecycle,request.Items.Sum(i=>(long)i.Amount),request.ClosedScope,routing:true)};
        SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Capture);
        try{GameWork.StartCoroutine(Execute(request),()=>
        {
            _running=false;_runningRoute=false;_activeRoute=null;
            if(request.ContentRoute is {} route){route.Stop();AbortRoute(request,"host-coroutine-not-started");}
            else SmartInsertFeedback.Cancelled(request.Feedback,false);
        });}
        catch(Exception ex)
        {
            _running=false;_runningRoute=false;_activeRoute=null;
            if(request.ContentRoute!=null)AbortRoute(request,"host-coroutine-start-error");
            else SmartInsertFeedback.Failed(request.Feedback,false);
            SortErrorRecord.External("smart-insert-start",ex);
        }
    }
    private static SmartInsertRequest RefreshQueuedOutput(SmartInsertRequest r)
    {
        SmartInsertItem[]? refresh=null;
        for(int index=0;index<r.Items.Length;index++)
        {
            var i=r.Items[index];
            if(!i.OutputSource||!ReferenceEquals(i.Item.parentInventory,i.Source)||i.Item.uniqueId!=i.QueuedUniqueId||
                i.Item.identifier!=i.QueuedIdentifier||!i.Item.MayRemove()||UndoInventory.Geometry(i.Item.modifiedShape)!=i.QueuedGeometry)continue;
            int now=i.Item.unitCount;
            int requested=now>i.ObservedCount&&!i.ExplicitPartial?now:i.Amount;
            if(now==i.ObservedCount||now<requested||i.Item.MaxNumRemove()<requested)continue;
            (refresh??=(SmartInsertItem[])r.Items.Clone())[index]=i with{ObservedCount=now,Amount=requested};
        }
        return refresh==null?r:r with{Items=refresh};
    }
    private static bool Eligible(SmartInsertRequest r,bool committing=false)
        =>EligibilityFailure(r,committing)==null;
    private static string? EligibilityFailure(SmartInsertRequest r,bool committing=false,bool checkDrag=true,bool queued=false)
    {
        if(!GameWork.AutomaticAllowed)return "host-not-accepting-work";
        if(!StartupCompatibility.Available(CompatFeature.MakeRoom))return "compatibility-disabled";
        if(r.Epoch!=Volatile.Read(ref _epoch))return "request-invalidated: "+_cancelReason;
        if(!SmartArrangeMod.Lifecycle.IsCurrent(r.Lifecycle))return "lifecycle-changed";
        if(r.ContentRoute is {} routing)
        {
            if(!SettingsRuntime.RouteByContents||routing.BatchRoom!=SettingsRuntime.BatchPageRoom||routing.MakeRoom!=(SettingsRuntime.AutoInsert&&SettingsRuntime.IncludeHiddenPages))
                return "page-routing-option-changed";
        }
        else if(!SettingsRuntime.AutoInsert)return "option-disabled";
        if(r.DefaultOrientation!=SettingsRuntime.DefaultOrientation)return "orientation-setting-changed";
        if(r.KeepContainers!=SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve))return "arrange-mode-changed";
        if(!Application.isFocused)return "application-unfocused";
        if(SettingsRuntime.Gui?.Model.IsOpen==true)return "settings-window-open";
        if(checkDrag&&ItemMouseDragHandler.current?.IsDraggingItem==true)return "single-drag-active";
        if(checkDrag&&ItemMultiSelectHandler.current?.IsGroupDragging==true)return "group-drag-active";
        if(r.ClosedScope is {} scope)
        {
            if(r.ContentRoute!=null&&scope.Owner is GameItemElement owner&&owner.IsDestroyed())return "target-destroyed";
            if(r.ContentRoute==null&&!SettingsRuntime.IncludeHiddenPages||!scope.Current())return "closed-page-visibility-or-owner-changed";
        }
        else if(!OpenInventories.Contains(r.Target))return "target-closed-or-rebound inventory="+NativeIdentity.Of(r.Target.Inventory);
        var checkedSources=r.ContentRoute!=null&&r.Items.Length>1?new HashSet<GameGridInventory>():null;
        foreach(var i in r.Items)
        {
            string? field=(checkedSources==null||checkedSources.Add(i.Source))&&
                !OpenInventories.Contains(i.SourceWindow,requireSortable:false)?"source-closed-or-rebound field=source-window":committing?null:
                r.ContentRoute!=null&&i.Item is GameItemElement sourceElement&&sourceElement.IsDestroyed()?"source-destroyed":
                i.Item.uniqueId!=i.QueuedUniqueId?$"source-uniqueId expected={i.QueuedUniqueId} actual={i.Item.uniqueId}":
                i.Item.identifier!=i.QueuedIdentifier?$"source-identifier expected={i.QueuedIdentifier} actual={i.Item.identifier}":
                !ReferenceEquals(i.Item.parentInventory,i.Source)?$"source-parent expected={NativeIdentity.Of(i.Source)} actual={NativeIdentity.Of(i.Item.parentInventory)}":i.Item.unitCount!=i.ObservedCount?$"source-count expected={i.ObservedCount} actual={i.Item.unitCount}":
                RepackProtection.Holds(i.Item)?"repackager-protected":
                !i.Item.MayRemove()?"source-removal-denied field=may-remove":
                queued&&i.Item.MaxNumRemove()<i.Amount?$"partial-drag requested={i.Amount} permitted={i.Item.MaxNumRemove()}":
                !i.OutputSource&&!BatchInventoryPolicy.IsShowcase(i.Source)&&(!InventorySortHelper.MaySort(i.Source)||!InventorySortHelper.CanSort(i.Source))?"source-sortability-changed field=may-sort":
                (queued&&(r.ClosedScope is {} legalScope?!legalScope.NativeOrder.Any(p=>p.Grid.MayHaveValidInventorySlot(i.Item)):!r.Target.Inventory.MayHaveValidInventorySlot(i.Item)))?"page-admission field=may-have-slot":
                SourcePoseChanged(i);
            static string? SourcePoseChanged(SmartInsertItem item)
            {
                string now=UndoInventory.Geometry(item.Item.modifiedShape);
                return now==item.QueuedGeometry?null:$"source-pose expected={item.QueuedGeometry} actual={now}";
            }
            if(field!=null)return field+" inventory="+NativeIdentity.Of(i.Source)+" item="+i.Item.identifier+":"+i.Item.uniqueId;
        }
        return null;
    }
    internal static string OneLine(string value)=>value.Replace('\r',' ').Replace('\n',' ').Replace('\u001f','/');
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
        var content=request.ContentRoute;

        void Check()
        {
            string? reason=EligibilityFailure(request);
            if(reason==null)return;
            cancellation??=reason;
            if(content!=null)content.Stop();
            else if(request.Epoch==Volatile.Read(ref _epoch))Cancel(reason);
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
                    long started=content==null?0:PageRouteTiming.Start();
                    try{done=budget.RunSlice(steps);}
                    finally{budget.EndFrame();content?.Timing.Slice(started);}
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
            long epoch=request.Epoch;
            var detached=models!;
            var work=request.Work.For(problem,detached.Length);
            _worker=GameWork.Run(token=>InsertPlanner.Plan(problem,originals,detached,
                ()=>token.IsCancellationRequested||epoch!=Volatile.Read(ref _epoch),250000,request.DropAnchor,pass,work,betterThan));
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

        }

        IEnumerable<int> Flow()
        {
            if(content!=null)
            {
                stage="page-routing";
                var seed=request;
                bool retried=false;
                ClosedInsertOperation routed;
                while(true)
                {
                    routed=new ClosedInsertOperation(request);
                    bool retry=false;
                    using var attempt=routed.RunByContents(Capture,Check,CommitEligible,worker=>_worker=worker,active=>request=active).GetEnumerator();
                    while(true)
                    {
                        bool more;
                        try{more=attempt.MoveNext();}
                        catch(OperationCanceledException ex) when(!retried&&!content.NativeChanged&&content.AcceptedUnits==0&&
                            (ex is PageRouteGesture.Conflict||ex.Message.StartsWith("Insert snapshot rejected:",StringComparison.Ordinal)||
                                ex.Message.StartsWith("Closed-page fingerprint",StringComparison.Ordinal))&&
                            EligibilityFailure(seed)==null)
                        {retry=true;content.Timing.Retrying(ex.Message);break;}
                        if(!more)break;
                        yield return attempt.Current;
                    }
                    if(!retry)break;
                    retried=true;
                    // No receipt or native transfer exists yet. Keep the same
                    // work ledger and drag epoch, and rebuild from current pages.
                    request=seed;
                    yield return 0;
                }
                LastOutcome=content.AcceptedUnits>0?"inserted":"no-layout";
                Log(LastOutcome,routed.Plan);yield break;
            }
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

            foreach(var step in Capture(CaptureSafety()))yield return step;

            MonoLog.Msg("Smart insert transfer snapshots captured.");
            var receivers=target.childItems;
            bool stack=request.Items.Any(i=>receivers.Any(o=>o.identifier==i.Item.identifier&&!RepackProtection.Holds(o)&&o.MayStack(i.Item)&&o.GetStackSlot(i.Item) is {numTransfer:>0}));
            if(stack&&!request.IsGroup)
            {
                stage="native-stack";SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);

                int stacked=SmartInsertStacks.Try(request,snapshots,()=>Eligible(request,true));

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
                    MonoLog.Msg($"Smart insert: outcome=stacked, acceptedUnits={stacked}, remainingItems={remaining.Length}, nodes=0, rollback=not-needed.");
                    reported=true;
                    yield break;
                }
            }
            stage="capture-light";

            foreach(var step in Capture(InventoryTransaction.LightInsertPage.Steps(target,request.KeepContainers,v=>light=v)))yield return step;
            models=request.Items.Select(i=>InventoryTransaction.CaptureInsertGeometryModel(i.Item,i.Id,request.DefaultOrientation)).ToArray();
            light!.AssertCurrent();
            request.SelectBudget(InsertBudgetTable.Usable(light.Problem.Usable),1);
            var geometryModels=models;
            bool memoizable=InsertFailureMemo.Applicable(request);
            string MakeFailureRoute()=>InsertFailureMemo.Route(request,geometryModels,
                new[]{InsertGeometryKey.Of(light.Problem,light.Originals)});
            bool StillExact()
            {
                try{light.AssertCurrent();foreach(var snapshot in snapshots)snapshot.AssertOriginal("insert-memo");return true;}
                catch(OperationCanceledException){return false;}
            }
            var failureRoute=memoizable&&InsertFailureMemo.Cache.Count!=0?MakeFailureRoute():null;
            if(failureRoute!=null&&InsertFailureMemo.Cache.HasRoute(failureRoute)&&
               InsertFailureMemo.Captured(failureRoute,snapshots) is {} cached&&InsertFailureMemo.Cache.Contains(cached)&&StillExact())
            {
                Check();LastOutcome="no-layout";SmartInsertFeedback.NoLayout(request.Feedback);Log("no-layout",null);yield break;
            }
            stage="solve";
            SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Solve);
            foreach(var step in Search(light.Problem,light.Originals,InsertPlanner.Pass.LocalOnly,0))yield return step;
            result=solved!;
            bool full=result.IncomingIds.Length<result.MaxByArea&&request.Work.Remaining>0;
            if(full)
            {

                var preflight=request.Work.For(light.Problem,models.Length);
                full=InsertPlanner.MightImproveCore(light.Problem,light.Originals,models,result.IncomingIds.Length,preflight);

            }
            if(full)
            {
                stage="capture-target-model";
                foreach(var step in Capture(InventoryTransaction.CaptureSteps(target,request.KeepContainers,value=>tx=value)))yield return step;
                light.AssertCurrent();
                models=request.Items.Select(i=>InventoryTransaction.CaptureInsertModel(i.Item,i.Id,request.DefaultOrientation)).ToArray();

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
            if(!result.Complete||request.RequireFormationBatch&&result.IncomingIds.Length!=request.Items.Length)
            {
                // Only stable, read-only failures enter the cache. Store
                // the same light-input key regardless of a reflow attempt.
                if(memoizable&&StillExact()&&InsertFailureMemo.Captured(failureRoute??MakeFailureRoute(),snapshots) is {} key)
                    InsertFailureMemo.Cache.RememberNoLayout(key);
                LastOutcome="no-layout";SmartInsertFeedback.NoLayout(request.Feedback);Log("no-layout",result);yield break;
            }
            foreach(var snapshot in snapshots)snapshot.AssertOriginal("insert-capture-complete",true);
            MonoLog.Msg("Smart insert transfer snapshots before commit.");
            stage="commit";
            SmartInsertFeedback.Advance(request.Feedback,InsertPhase.Commit);
            if(SettingsRuntime.ShowSmartInsertStatus||SettingsRuntime.ShowArrangeNotifications)yield return 0;
            Check();

            light.AssertCurrent();
            transfer=tx!=null?new(tx,request,snapshots):new(light,request,snapshots);
            transfer.Commit(result,CommitEligible);

            LastOutcome="inserted";
            SmartInsertFeedback.Stacked(request.Feedback,transfer.AcceptedUnits);
            SmartInsertFeedback.Success(request.Feedback,transfer.AcceptedItems<request.Items.Length||transfer.AcceptedUnits<request.Items.Sum(i=>(long)i.Amount));
            Log("inserted",result);
        }

        try
        {
            using var flow=Flow().GetEnumerator();
            for(;;)
            {
                // Loading/solving can resume after the next physical drop,
                // but never run the transaction while the player is dragging.
                if(content!=null&&DragInProgress&&RequestCurrent(request.Epoch)&&SmartArrangeMod.Lifecycle.IsCurrent(request.Lifecycle))
                {yield return null;continue;}
                Exception? exception=null;bool more=false;
                try{more=flow.MoveNext();}
                catch(Exception ex){exception=ex;}
                if(exception!=null){Fail(exception);yield break;}
                if(!more)yield break;

                yield return null;
            }
        }
        finally
        {
            _running=false;_runningRoute=false;_activeRoute=null;
            content?.Stop();
            if(!reported)Fail(new OperationCanceledException(request.Epoch!=Volatile.Read(ref _epoch)?"request-invalidated: "+_cancelReason:"host-coroutine-disposed"));
            if(_worker?.IsCompleted==true){if(_worker.IsFaulted)_ = _worker.Exception;_worker=null;}
            if(content!=null)DrainRouteFallbacks();
        }
        void Fail(Exception ex)
        {
            LastOutcome=ex is OperationCanceledException?"cancelled":"failed";
            if(ex is OperationCanceledException)cancellation??=EligibilityFailure(request);
            if(cancellation!=null&&ex is OperationCanceledException)ex=new OperationCanceledException(cancellation,ex);
            error.Stage="smart-insert-"+stage+" rollback="+(transfer?.RollbackStatus??"not-started");
            if(content!=null)
            {
                reported=true;
                if(LastOutcome=="failed")error.Write(ex,warning:true,category:LastOutcome);
                AbortRoute(request,ex.Message);
                return;
            }
            if(!GameWork.AutomaticAllowed&&ex is OperationCanceledException)
            {
                reported=true;
                SmartInsertFeedback.Cancel(request.Feedback);
                return;
            }
            error.Write(ex,warning:LastOutcome=="cancelled",category:LastOutcome);
            if(LastOutcome=="cancelled")
            {
                MonoLog.Msg($"SIA_INSERT_CANCEL id={error.Id}, stage={stage}, operation=make-room, reason={OneLine(ex.Message)}, partialDrag={request.Items.Any(i=>i.ExplicitPartial)}");
                if(!request.Undo.SuppressPublication||!SmartInsertFeedback.HasSpecificCancellationReason(ex.Message))
                    SmartInsertFeedback.Cancelled(request.Feedback,false);
                else
                {
                    SmartInsertFeedback.Cancel(request.Feedback);
                    SmartInsertFeedback.ShowCancellationReason(ex.Message);
                }
            }
            else SmartInsertFeedback.Failed(request.Feedback,transfer?.RollbackStatus=="restored-verified");
            Log(LastOutcome,result);
        }
        void Log(string outcome,SmartInventoryArrange.Core.InsertPlan? plan)
        {
            reported=true;
            content?.Timing.Done(outcome,request.Work);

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
    private sealed record Drop(SmartInsertRequest? Request,FacilityDropNotice? Preview);
    private static void Prefix(ItemMouseDragHandler __instance,object[] __args,bool __runOriginal,out Drop? __state)
    {
        __state=null;
        try
        {
            if(!GameWork.AutomaticAllowed||!__runOriginal||PageRouteGesture.Active!=null||NativeInsertUndoCapture.Active!=null||!SmartArrangeMod.Lifecycle.Enabled)return;
            bool enabled=SettingsRuntime.AutoInsert;
            if(enabled)SmartInsertController.Cancel("new-single-drop");
            if(__args.Length>0&&__args[0] is true||Item.GetValue(__instance) is not GameItem item)
            {FacilityDropPreview.Clear();return;}
            var owner=TargetItem.GetValue(__instance) as GameItem;
            var preview=FacilityDropPreview.Take(item,owner);
            if(preview!=null)__state=new(null,preview);
            if(!enabled)return;

            var incoming=new[]{(item,(int)Amount.GetValue(__instance)!)};
            var current=Target.GetValue(__instance) as GameInventory;
            SmartInsertRequest? request=null;
            if(owner==null&&current is GameGridInventory target)
            {
                request=SmartInsertController.Capture(target,incoming);
                if(request!=null&&LastSlot?.GetValue(__instance) is SlotMarker slot&&ReferenceEquals(slot.inventory,target)&&slot.itemGridShape is {} shape)
                    request=request with{DropAnchor=new(shape.minX-target.inventoryShape.minX,shape.minY-target.inventoryShape.minY)};
            }
            else if(SettingsRuntime.IncludeHiddenPages&&current==null)
                request=ClosedInsertDrop.Resolve(owner,item as GameItemElement,incoming,preview);
            if(request!=null){__state=new(request,preview);NativeInsertUndoCapture.Active=request;}
        }
        catch(Exception ex){InputRecovery.PatchFault("smart-insert-drop-observe",ex);}
    }
    private static void Postfix(Drop? __state,bool __runOriginal)
    {
        if(__state==null||!__runOriginal)return;
        var request=__state.Request;
        if(ReferenceEquals(NativeInsertUndoCapture.Active,request))NativeInsertUndoCapture.Active=null;
        if(!GameWork.Running||GroupPlacementGuard.Intervened)return;
        try
        {
            if(request!=null)SmartInsertController.Queue(request);
            else __state.Preview?.ShowFailure(onlyIfNativeUnchanged:true);
        }
        catch(Exception ex){InputRecovery.PatchFault("smart-insert-drop-complete",ex);}
    }
    private static Exception? Finalizer(Drop? __state,Exception? __exception)
    {
        if(__state?.Request is {} request&&ReferenceEquals(NativeInsertUndoCapture.Active,request))NativeInsertUndoCapture.Active=null;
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
    private static readonly System.Reflection.FieldInfo? Turns=AccessTools.Field(typeof(ItemMultiSelectHandler),"formationTurns");
    private static void Prefix(ItemMultiSelectHandler __instance,bool __runOriginal,out SmartInsertRequest? __state)
    {
        __state=null;
        try
        {
            if(!GameWork.AutomaticAllowed||!__runOriginal||PageRouteGesture.Active!=null||!SettingsRuntime.AutoInsert||NativeInsertUndoCapture.Active!=null||!SmartArrangeMod.Lifecycle.Enabled)return;
            SmartInsertController.Cancel("new-group-drop");
            var items=((IEnumerable)Selected.GetValue(__instance)!).Cast<GameItem>().ToArray();
            if(items.Length==0||(bool)Precise.Invoke(null,null)!)return;
            var hit=RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if(items.Contains(hit))hit=null;
            if(GroupPlacementGuard.Unsupported(items,forContentRoute:false)||GroupPlacementGuard.GroupHandedOff)return;
            var current=hit==null?RenderHandler.RaycastFindParentElement<GameInventory>(Input.mousePosition):null;
            var incoming=items.Select(i=>(i,i.unitCount)).ToArray();
            if(current is GameGridInventory target)__state=SmartInsertController.Capture(target,incoming);
            else if(SettingsRuntime.IncludeHiddenPages&&current==null)__state=ClosedInsertDrop.Resolve(hit,null,incoming);
            if(__state==null||__state.Items.Length!=items.Length||
                __state.Items.Where((x,k)=>!ReferenceEquals(x.Item,items[k])||x.Amount!=items[k].unitCount).Any())
            {__state=null;return;}
            if(GroupPlacementGuard.Defer(hit,items)){__state=null;return;}
            // On a grid, a rejected Q/E formation must remain all-or-none.
            // Icon and facility drops have no formation, even after rotation.
            __state=__state with{IsGroup=true,RequireFormationBatch=current is GameGridInventory&&Turns?.GetValue(__instance) is not 0};
            NativeInsertUndoCapture.Active=__state;
        }
        catch(Exception ex){InputRecovery.PatchFault("smart-insert-group-observe",ex);}
    }
    private static void Postfix(SmartInsertRequest? __state,bool __runOriginal)
    {
        if(__state==null||!__runOriginal)return;
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        if(GroupPlacementGuard.GroupHandedOff)return;
        try{SmartInsertController.Queue(__state);}catch(Exception ex){InputRecovery.PatchFault("smart-insert-group-complete",ex);}
    }
    private static Exception? Finalizer(SmartInsertRequest? __state,Exception? __exception)
    {
        if(ReferenceEquals(NativeInsertUndoCapture.Active,__state))NativeInsertUndoCapture.Active=null;
        if(__state!=null&&PageRouteGesture.Active==null)GroupPlacementGuard.ResetDrop();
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
    private static void Prefix(System.Reflection.MethodBase __originalMethod,bool __runOriginal)
    {
        try
        {
            if(!GameWork.AutomaticAllowed||!__runOriginal)return;
            DropGestureLifetime.Clear();SmartInsertFeedback.ClearFacilityFailure();
            FixedPlacementController.Cancel();
            if(SettingsRuntime.RouteByContents)PostInsertArrange.SuspendForRouting();
            if(SettingsRuntime.AutoInsert&&!SmartInsertController.HasRoutingWork)SmartInsertController.Cancel("new-drag");
        }
        catch(Exception ex){InputRecovery.PatchFault(__originalMethod.Name,ex);}
    }
}
