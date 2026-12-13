using HarmonyLib;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// One drag, one sparse journal. Resident originals come from insertion's
// existing snapshots. The journal never retains the solver or all source items.
internal sealed class InsertUndo
{
    internal readonly record struct Pose(GameGridInventory? Inventory,int Count,GridShape? Shape,string Geometry)
    {
        internal static Pose Read(GameItem item)
        {
            if(item.parentInventory==null)return new(null,item.unitCount,null,"");
            if(item.parentInventory is not GameGridInventory inventory)throw new InvalidOperationException("Undo item left grid inventory.");
            return new(inventory,item.unitCount,item.modifiedShape.Clone(),UndoInventory.Geometry(item.modifiedShape));
        }
        internal static Pose Original(GameGridInventory inventory,int count,GridShape shape)
            =>new(inventory,count,shape,UndoInventory.Geometry(shape));
        internal bool Matches(Pose other)=>ReferenceEquals(Inventory,other.Inventory)&&Count==other.Count&&Geometry==other.Geometry;
        internal bool Matches(GameItem item)=>ReferenceEquals(Inventory,item.parentInventory)&&Count==item.unitCount&&
            (Inventory==null||UndoInventory.Geometry(item.modifiedShape)==Geometry);
    }

    private sealed record Change(GameItem Item,Pose Before,Pose After,string Identifier,int Id,bool Anchored,string Types,CapturedNativeState? AfterContent,
        NativeTransferContent.State? BeforeCounter,NativeTransferContent.State? AfterCounter,GameGridInventory? CounterPeer)
    {
        internal bool Identical=>Item.identifier==Identifier&&Item.uniqueId==Id&&NativeRules.IsAnchored(Item)==Anchored&&ReadTypes(Item)==Types;
        internal bool ChangesPosition=>!ReferenceEquals(Before.Inventory,After.Inventory)||Before.Geometry!=After.Geometry;
        internal static string ReadTypes(GameItem item)=>string.Join("\u001f",(item.itemTypes??new()).OrderBy(t=>t,StringComparer.Ordinal));
    }
    private readonly Dictionary<GameItem,Change> _changes=new();
    internal bool Forwarded(IEnumerable<SmartInsertItem> original)
    {
        bool forwarded=false;
        foreach(var source in original)
        {
            var item=source.Item;
            if(!_changes.TryGetValue(item,out var receipt)||receipt.Id!=item.uniqueId||receipt.Identifier!=item.identifier)return false;
            if(ReferenceEquals(receipt.After.Inventory,item.parentInventory))continue;
            if(receipt.After.Inventory==null||receipt.After.Inventory.childItems.Contains(item)||
                item.parentInventory is not GameGridInventory next||!next.childItems.Contains(item)||
                ReferenceEquals(next,source.Source)||receipt.After.Count!=item.unitCount)return false;
            forwarded=true;
        }
        return forwarded;
    }
    private readonly Dictionary<GameGridInventory,string> _grids=new();
    private ClosedInsertScope? _closedScope;
    private InsertInventorySnapshot[] _closedAfter=Array.Empty<InsertInventorySnapshot>();
    private InsertInventorySnapshot[]? _orderedBefore;
    internal void RequireMemberOrder(InsertInventorySnapshot[] before)=>_orderedBefore=before;
    internal bool AltPlacement {get;init;}
    internal bool SuppressPublication {get;init;}
    internal void SealClosed(ClosedInsertScope scope,IEnumerable<GameGridInventory> grids)
    {foreach(var _ in SealClosedSteps(scope,grids)){}}
    internal IEnumerable<int> SealClosedSteps(ClosedInsertScope scope,IEnumerable<GameGridInventory> grids)
    {
        var guard=grids.Concat(Inventories).Distinct().Select(grid=>new InsertInventorySnapshot(grid)).ToArray();
        foreach(var snapshot in guard)foreach(var step in snapshot.Capture())yield return step;
        SealVerifiedClosed(scope,guard);
    }
    internal void SealVerifiedClosed(ClosedInsertScope scope,InsertInventorySnapshot[] guard)
    {_closedScope=scope;_closedAfter=guard;}

    internal bool FollowRoutedArrangement(UndoInventory arranged)
    {
        int index=Array.FindIndex(_closedAfter,guard=>ReferenceEquals(guard.Inventory,arranged.Inventory));
        if(Invalid||index<0||_closedAfter[index].AfterArrangement(arranged) is not {} verified)return false;
        var past=arranged.Before.ToDictionary(e=>e.Item);
        var changed=arranged.After.Where(e=>e.Geometry!=past[e.Item].Geometry).ToArray();
        foreach(var next in changed)
        {
            var before=past[next.Item];
            if(_changes.TryGetValue(next.Item,out var prior)&&(!prior.Identical||
                !prior.After.Matches(new Pose(arranged.Inventory,before.Count,before.Shape,before.Geometry))))return false;
        }
        foreach(var next in changed)
        {
            var before=past[next.Item];
            Note(next.Item,new(arranged.Inventory,before.Count,before.Shape,before.Geometry),
                new(arranged.Inventory,next.Count,next.Shape,next.Geometry));
        }
        _closedAfter[index]=verified;
        return true;
    }
    internal bool Invalid {get;private set;}
    internal int Count=>_changes.Count;
    internal IEnumerable<GameGridInventory> Inventories=>_grids.Keys;
    internal void Invalidate()=>Invalid=true;

    internal void Note(GameItem item,Pose before,Pose after,CapturedNativeState? afterState=null,
        NativeTransferContent? content=null,GameGridInventory? peer=null)
    {
        if(before.Matches(after))return;
        if(_changes.TryGetValue(item,out var prior)&&(!prior.After.Matches(before)||!prior.Identical))
            throw new InvalidOperationException("Undo journal discontinuity: "+item.identifier);
        var original=prior?.Before??before;
        if(original.Matches(after)){_changes.Remove(item);return;}
        foreach(var inventory in new[]{before.Inventory,after.Inventory})
            if(inventory!=null&&!_grids.ContainsKey(inventory))_grids.Add(inventory,UndoInventory.Geometry(inventory.inventoryShape));
        var beforeCounter=prior==null?content?.Before(item):prior.BeforeCounter;
        var afterCounter=content!=null?new NativeTransferContent.State(item):prior?.AfterCounter;
        _changes[item]=new(item,original,after,item.identifier,item.uniqueId,NativeRules.IsAnchored(item),Change.ReadTypes(item),
            (original.Count!=after.Count||!ReferenceEquals(original.Inventory,after.Inventory))?afterState??afterCounter?.Raw??InstanceOrderNative.CaptureRaw(item):null,
            beforeCounter,afterCounter,peer??prior?.CounterPeer);
    }

    internal bool MatchesNativeRemainder(SmartInsertItem request)
    {
        if(_changes.TryGetValue(request.Item,out var change))
            return change.Before.Inventory==request.Source&&change.Before.Count==request.ObservedCount&&change.Before.Geometry==request.QueuedGeometry&&change.After.Matches(request.Item);
        return ReferenceEquals(request.Item.parentInventory,request.Source)&&request.Item.unitCount==request.ObservedCount&&UndoInventory.Geometry(request.Item.modifiedShape)==request.QueuedGeometry;
    }

    internal void Publish()
    {
        if(SuppressPublication)return;
        if(Invalid||Count==0){ArrangeUndo.ForgetLatest();return;}
        ArrangeUndo.RememberInsertion(this);
    }

    private sealed class Rejected : InvalidOperationException
    {
        internal readonly string Chinese,English;
        internal Rejected(string cn,string en,string detail=""):base(en+" "+detail){Chinese=cn;English=en;}
    }

    // Only needed once an earlier stage of this same route is committed.
    internal Action PreserveRouteJournal()
    {
        var changes=_changes.ToArray();var grids=_grids.ToArray();
        return ()=>
        {
            _changes.Clear();foreach(var pair in changes)_changes.Add(pair.Key,pair.Value);
            _grids.Clear();foreach(var pair in grids)_grids.Add(pair.Key,pair.Value);
        };
    }

    internal Action PreserveNativeReceipt(GameItem first,GameItem second,GameGridInventory? source,GameGridInventory? target)
    {
        var oldFirst=_changes.GetValueOrDefault(first);var oldSecond=_changes.GetValueOrDefault(second);
        bool newSource=source!=null&&!_grids.ContainsKey(source),newTarget=target!=null&&!_grids.ContainsKey(target);
        return ()=>
        {
            Restore(first,oldFirst);if(!ReferenceEquals(first,second))Restore(second,oldSecond);
            if(newSource)_grids.Remove(source!);if(newTarget)_grids.Remove(target!);
        };
        void Restore(GameItem item,Change? old){if(old==null)_changes.Remove(item);else _changes[item]=old;}
    }

    internal bool RevertUnfinishedRoute()=>!Invalid&&(_changes.Count==0||Execute(()=>GameWork.Running,routeRollback:true));
    internal void Execute(Func<bool> eligible)=>Execute(eligible,routeRollback:false);
    private bool Execute(Func<bool> eligible,bool routeRollback)
    {
        var changes=_changes.Values.ToArray();
        var scopes=_grids.Keys.ToArray();
        var touched=changes.Select(c=>c.Item).ToHashSet();
        Dictionary<GameItem,CapturedNativeState>? states=null;
        NativeTransferContent? content=null;
        (GameGridInventory Inventory,UndoInventory.Entry Entry)[] untouched=Array.Empty<(GameGridInventory,UndoInventory.Entry)>();
        bool staged=false;
        string rollback="not-attempted";
        Exception? recovery=null;
        try
        {
            if(Invalid||!eligible()||ItemMouseDragHandler.current?.IsDraggingItem==true||ItemMultiSelectHandler.current?.IsGroupDragging==true)
                throw new InvalidOperationException("Insertion undo expired or a drag is active.");
            if(!routeRollback)foreach(var snapshot in _closedAfter)
                try{snapshot.AssertOriginal("undo-closed-page");}
                catch(OperationCanceledException){throw Changed("page");}
            foreach(var g in _grids)
                if(!routeRollback&&!(OpenInventories.Contains(g.Key,requireSortable:!AltPlacement&&!BatchInventoryPolicy.IsShowcase(g.Key))||_closedScope?.Owns(g.Key)==true)||
                    UndoInventory.Geometry(g.Key.inventoryShape)!=g.Value)
                    throw new Rejected("撤销未完成：请重新打开相关容器，容器布局必须未改变。","Undo unavailable: reopen the affected containers; their grids must be unchanged.");
            AssertSide(false);
            if(changes.GroupBy(c=>c.Identifier,StringComparer.Ordinal).Any(g=>g.Sum(c=>(long)c.Before.Count-c.After.Count)!=0))
                throw new InvalidOperationException("Undo journal does not conserve quantities.");
            // Capture unrelated items only on explicit undo, not on every drag.
            // They may have been edited by the player after insertion.
            untouched=scopes.SelectMany(i=>UndoInventory.Capture(i).Where(e=>!touched.Contains(e.Item)).Select(e=>(i,e))).ToArray();
            foreach(var c in changes)
            {
                var item=c.Item;
                if(ExpandedStorageHost.Is(item)||!routeRollback&&RepackProtection.Holds(item))throw Changed(c.Identifier);
                if(c.AfterCounter!=null&&!c.AfterCounter.MatchesContent(item))
                {
                    MonoLog.Msg("SIA_UNDO_REFUSED item="+c.Identifier+" field="+c.AfterCounter.Difference(item));
                    throw Changed(c.Identifier);
                }
                if(!routeRollback&&c.After.Inventory is {} from&&c.Before.Inventory is {} to&&
                    !NativeTransferContent.CanStage(item,from,to))throw Changed(c.Identifier);
                if(c.AfterContent!=null)
                {
                    var current=InstanceOrderNative.CaptureRaw(item);
                    if(!c.AfterContent.SameValues(current)&&!TemperatureDriftGuard.IsTemperatureOnly(c.AfterContent.Snapshot,current.Snapshot))
                        throw Changed(c.Identifier);
                }
                int remove=c.ChangesPosition?c.After.Count:Math.Max(0,c.After.Count-c.Before.Count);
                if(!routeRollback&&c.After.Inventory!=null&&remove>0&&(NativeRules.IsAnchored(item)||!item.MayRemove()||item.MaxNumRemove()<remove))
                    throw Changed(c.Identifier);
            }
            var moving=changes.Where(c=>c.ChangesPosition).Select(c=>c.Item).ToList();
            if(AltPlacement)
            {
                var destinations=changes.Where(c=>c.Before.Inventory!=null&&!ReferenceEquals(c.Before.Inventory,c.After.Inventory))
                    .ToDictionary(c=>c.Item,c=>c.Before.Inventory!);
                foreach(var d in destinations)
                    if(FixedPlacementController.WouldNest(d.Key,d.Value)||FixedPlacementController.WouldNest(d.Key,d.Value,destinations))
                        throw Occupied(d.Key.identifier);
            }
            var desiredCells=new HashSet<(GameGridInventory,int,int)>();
            foreach(var c in changes)
            {
                if(!c.ChangesPosition||c.Before.Inventory is not {} grid)continue;
                var shape=c.Before.Shape!;
                if((!routeRollback&&!ReferenceEquals(grid,c.After.Inventory)&&(!GeneralHelper.MayPlayerInsertInto(grid)||!grid.MayHaveValidInventorySlot(c.Item)))||
                    !grid.CheckShapePlacement(c.Item,shape,moving))throw Occupied(c.Identifier);
                for(int y=shape.minY;y<shape.minY+shape.globalHeight;y++)
                for(int x=shape.minX;x<shape.minX+shape.globalWidth;x++)
                    if(shape.Get(x,y)!=0&&!desiredCells.Add((grid,x,y)))throw Occupied(c.Identifier);
            }
            // No yield between precheck and commit. Native callbacks can still
            // run, so preserve the exact live state and recheck afterward.
            states=changes.ToDictionary(c=>c.Item,c=>InstanceOrderNative.CaptureRaw(c.Item));
            content=NativeTransferContent.Capture(scopes,changes.Select(c=>c.Item).Concat(untouched.Select(p=>p.Entry.Item)));
            AssertSide(false);
            if(!eligible())throw new InvalidOperationException("Insertion undo expired before commit.");
            staged=true;
            Apply(true);
            Verify(true);
            if(!eligible())throw new OperationCanceledException("Insertion undo expired during commit.");
        }
        catch(Exception primary)
        {
            if(staged)
            {
                try{Apply(false);Verify(false);rollback="restored-verified";}
                catch(Exception ex){rollback="failed";recovery=ex;Invalidate();}
            }
            if(routeRollback)
            {
                new SortErrorRecord(source:"page-route"){Stage="route-rollback "+rollback}.Write(primary,recovery:recovery,warning:!staged);
                return false;
            }
            var failure=new InvalidOperationException("Insertion undo rejected/failed; rollback="+rollback,primary);
            new SortErrorRecord(source:"undo"){Stage="undo-smart-insert"}.Write(failure,recovery:recovery,warning:!staged);
            if(primary is Rejected reason)ArrangeFeedback.UndoRejected(reason.Chinese,reason.English);
            else ArrangeFeedback.UndoRejected("未能撤销自动腾位，请查看日志。","Could not undo automatic room-making; see the log.");
            return false;
        }
        if(routeRollback)return true;
        ArrangeUndo.ForgetLatest();
        SmartArrangeMod.Invalidate();
        if(AltPlacement)ArrangeFeedback.Notice("已撤销上一次强制放置。","Last forced placement undone.");
        else ArrangeFeedback.Notice("已撤销上一次自动腾位。","Last automatic room-making undone.");
        return true;

        static Rejected Changed(string id)=>new("撤销未完成：本次腾位涉及的物品已变动。","Undo unavailable: an item involved in room-making changed.",id);
        static Rejected Occupied(string id)=>new("撤销未完成：物品原位已被占用或不可放置。","Undo unavailable: an original slot is occupied or no longer accepts the item.",id);
        void AssertSide(bool undo)
        {
            foreach(var c in changes)
            {
                var pose=undo?c.Before:c.After;
                if(!c.Identical||!pose.Matches(c.Item)||(pose.Inventory!=null&&!pose.Inventory.childItems.Contains(c.Item)))
                    throw Changed(c.Identifier);
            }
        }
        void Apply(bool undo)
        {
            Pose Expected(Change c)=>undo?c.Before:c.After;
            foreach(var c in changes)
            {
                var item=c.Item;
                if(item.parentInventory==null||ReferenceEquals(item.parentInventory,Expected(c).Inventory))continue;
                if(!ReferenceEquals(item.parentInventory,c.Before.Inventory)&&!ReferenceEquals(item.parentInventory,c.After.Inventory))
                    throw Changed(c.Identifier);
                if(!item.parentInventory.Expel(item))throw new InvalidOperationException("Undo detach rejected: "+c.Identifier);
            }
            var amounts=new List<GameItem>();
            foreach(var c in changes)
            {
                var item=c.Item;var wanted=Expected(c);
                if(wanted.Shape!=null&&(item.modifiedShape==null||UndoInventory.Geometry(item.modifiedShape)!=wanted.Geometry))item.modifiedShape=wanted.Shape.Clone();
                if(item.unitCount!=wanted.Count){item.unitCount=wanted.Count;amounts.Add(item);}
            }
            foreach(var c in changes)
            {
                var item=c.Item;var wanted=Expected(c);
                if(wanted.Inventory is not {} grid||ReferenceEquals(item.parentInventory,grid))continue;
                if(item.parentInventory!=null||!grid.CheckShapePlacement(item,wanted.Shape!,new()))throw Occupied(c.Identifier);
                if(undo&&!routeRollback)
                {
                    var native=grid.TryInventorySlot(item,wanted.Count,wanted.Shape!,item.modifiedState);
                    if(native==null||native.targetItem!=null||native.numTransfer<wanted.Count)throw Occupied(c.Identifier);
                }
                if(!grid.UncheckedAccept(item))throw new InvalidOperationException("Undo attachment rejected: "+c.Identifier);
            }
            foreach(var item in amounts)
            {
                item.Validate();item.onChangeAmountItemFunc?.Invoke(item);
                if(item.parentInventory is not {} grid)continue;
                var slot=grid.GetIncompleteItemInventorySlot(item);
                item.onSlotChangeAmountItemFunc?.Invoke(item,grid,slot);
                grid.onSlotChangeAmountItemFunc?.Invoke(item,grid,slot);
            }
            foreach(var grid in scopes){grid.Validate();grid.ForceRecomputeDynamicBackground();}
            if(_orderedBefore!=null)
                foreach(var snapshot in undo?_orderedBefore:_closedAfter)snapshot.RestoreAndVerifyMemberOrder();
        }
        void Verify(bool undo)
        {
            foreach(var c in changes)
                if(c.Item.parentInventory is GameGridInventory grid&&!grid.CheckInventorySlotStillValid(c.Item,c.Item.modifiedShape,c.Item.modifiedState))
                    throw new InvalidOperationException("Undo native slot/state rejected: "+c.Identifier);
            AssertSide(undo);
            foreach(var grid in scopes)
            {
                if(UndoInventory.Geometry(grid.inventoryShape)!=_grids[grid])throw new InvalidOperationException("Undo changed container geometry.");
                int expected=untouched.Count(p=>ReferenceEquals(p.Inventory,grid))+changes.Count(c=>ReferenceEquals((undo?c.Before:c.After).Inventory,grid));
                if(grid.childItems.Count!=expected)throw new InvalidOperationException("Undo changed unrelated container membership.");
            }
            foreach(var p in untouched)
                if(!ReferenceEquals(p.Entry.Item.parentInventory,p.Inventory)||!p.Inventory.childItems.Contains(p.Entry.Item)||p.Entry.Item.unitCount!=p.Entry.Count||
                    UndoInventory.Geometry(p.Entry.Item.modifiedShape)!=p.Entry.Geometry)throw new InvalidOperationException("Undo changed unrelated item.");
            foreach(var c in changes)
            {
                var item=c.Item;
                NativeTransferContent.Assert(item,states![item],content,undo&&!ReferenceEquals(c.Before.Inventory,c.After.Inventory)?
                    new NativeTransferContent.Landing(c.Before.Inventory,c.CounterPeer):null);
                // Internal route rollback is a recovery claim, not a new
                // player transfer. When journaled, require the true original.
                if(undo&&routeRollback&&c.BeforeCounter!=null&&!c.BeforeCounter.MatchesContent(item))
                    throw new InvalidOperationException("Route rollback did not restore original content: "+c.Identifier+" field="+c.BeforeCounter.Difference(item));
            }
            if(content!=null)
            {
                foreach(var p in untouched)
                    NativeTransferContent.Assert(p.Entry.Item,content.Before(p.Entry.Item).Raw,content);
                content.AssertDependents();
                if(!undo)content.AssertOriginal();
            }
            AssertSide(undo);
        }
    }
}

// Native drag accepts items before our planner runs. Observe only its exact
// accepted source/receiver/split instances, not arbitrary same-name items.
[HarmonyPatch(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce))]
internal static class NativeInsertUndoCapture
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.MakeRoom,typeof(NativeInsertUndoCapture));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.MakeRoom,__exception,__originalMethod);

    internal static SmartInsertRequest? Active;
    private sealed record Observation(SmartInsertRequest Request,GameItem Item,InsertUndo.Pose Source,GameItem? Receiver,InsertUndo.Pose ReceiverPose)
    {
        internal GameGridInventory? Target;
        internal SmartInsertTransaction.Move? Move;
        internal Action? RestoreJournal;
        internal bool Recovered;
    }
    private readonly record struct AcceptState(bool Entered,Observation? Receipt);

    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void ObserveSkip(System.Reflection.MethodBase __originalMethod,bool __runOriginal,AcceptState __state)
    {
        if(!__runOriginal&&!__state.Entered)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(NativeInsertUndoCapture));
    }
    private static bool Prefix(SlotMarker __instance,ref int __result,out AcceptState __state)
    {
        __state=new(true,null);GroupPlacementGuard.NativeAttempt(__instance.item);var request=Active;
        if(request==null||!GameWork.Running||GroupPlacementGuard.Intervened)return true;
        var route=request.ContentRoute;
        try
        {
            if(request.Undo.Invalid||__instance.item is not {} item)return true;
            var receiver=__instance.targetItem;
            var target=(receiver?.parentInventory??__instance.inventory) as GameGridInventory;
            var incoming=request.Items.FirstOrDefault(i=>ReferenceEquals(i.Item,item)&&ReferenceEquals(i.Source,item.parentInventory));
            if(incoming==null)return true;
            if(target==null||!request.AcceptsNativePage(target))
            {
                if(route==null)return true;
                // A native slot outside the planned pages is valid only in the
                // unclaimed fallback; there is no routed receipt for this page.
                route.NativeTransferFailed=true;__result=0;return false;
            }
            if(route!=null&&(route.NativeTransferFailed||RepackProtection.Holds(item)||receiver!=null&&RepackProtection.Holds(receiver)||!NativeTransferContent.CanStage(item,incoming.Source,target)))
            {route.NativeTransferFailed=true;__result=0;return false;}
            var observation=new Observation(request,item,InsertUndo.Pose.Read(item),receiver,receiver!=null?InsertUndo.Pose.Read(receiver):default);
            if(route!=null)
            {
                if(SmartInsertSplitJournal.Active!=null)throw new InvalidOperationException("Nested native route transfer.");
                var content=NativeTransferContent.Capture(new[]{incoming.Source,target},receiver==null?new[]{item}:new[]{item,receiver});
                observation.Move=new(incoming,observation.Source.Shape){Slot=__instance,Content=content};
                observation.Target=target;
                SmartInsertSplitJournal.Active=observation.Move;
            }
            __state=new(true,observation);
            return true;
        }
        catch(Exception ex)
        {
            InputRecovery.PatchFault("smart-insert-native-undo-observe",ex);
            if(route==null){request.Undo.Invalidate();return true;}
            route.NativeTransferFailed=true;__result=0;return false;
        }
    }
    private static void Postfix(SlotMarker __instance,ref int __result,AcceptState __state)
    {
        GroupPlacementGuard.Receipt(__instance,__result);
        if(__state.Receipt is not {} obs||!GameWork.Running)return;
        var journal=obs.Request.Undo;
        try
        {
            if(__result<=0)
            {
                if(obs.Move is {} move)
                {
                    if(!obs.Source.Matches(obs.Item)||!ReferenceEquals(move.Actual,obs.Item)||
                        obs.Receiver!=null&&!obs.ReceiverPose.Matches(obs.Receiver))
                        RecoverTransfer(obs);
                    else move.Content?.AssertOriginal();
                }
                return;
            }
            var actual=obs.Receiver??__instance.item??throw new InvalidOperationException("Native drop did not return an item.");
            var after=InsertUndo.Pose.Read(actual);
            var sourceAfter=InsertUndo.Pose.Read(obs.Item);
            if(!obs.Request.AcceptsNativePage(after.Inventory)||
                (ReferenceEquals(actual,obs.Item)?after.Count!=obs.Source.Count||__result!=obs.Source.Count:
                    obs.Source.Count-sourceAfter.Count!=__result||after.Count-(obs.Receiver!=null?obs.ReceiverPose.Count:0)!=__result))
                throw new InvalidOperationException("Native drop quantity or target changed during observation.");
            if(obs.Move!=null)obs.RestoreJournal=journal.PreserveNativeReceipt(obs.Item,actual,obs.Source.Inventory,after.Inventory);
            var content=obs.Move?.Content;
            journal.Note(obs.Item,obs.Source,sourceAfter,content:content,peer:sourceAfter.Inventory==null?after.Inventory:null);
            if(!ReferenceEquals(actual,obs.Item))
                journal.Note(actual,obs.Receiver!=null?obs.ReceiverPose:new InsertUndo.Pose(null,0,null,""),after,
                    content:content,peer:obs.Receiver==null?obs.Source.Inventory:null);
            if(obs.Request.ContentRoute is {} route&&after.Inventory is {} grid)
            {
                route.WriteJournal=journal;
                route.Received(grid,false);
                route.AcceptedUnits+=__result;
                var tab=obs.Request.ClosedScope!.Pages.First(p=>ReferenceEquals(p.Grid,grid)).Tab;
                route.Timing.Selected.Add("N:"+tab+":native");
                route.Timing.Native.Add(tab.ToString());
            }
        }
        catch(Exception ex)
        {
            if(obs.Move!=null){RecoverTransfer(obs);__result=0;}
            else journal.Invalidate();
            InputRecovery.PatchFault("smart-insert-native-undo-observe",ex);
        }
    }
    private static Exception? Finalizer(AcceptState __state,Exception? __exception)
    {
        if(__state.Receipt is not {Move:{} move} receipt)return __exception;
        if(ReferenceEquals(SmartInsertSplitJournal.Active,move))SmartInsertSplitJournal.Active=null;
        if(__exception!=null)RecoverTransfer(receipt);
        return __exception;
    }
    private static void RecoverTransfer(Observation obs)
    {
        if(obs.Recovered)return;
        obs.Recovered=true;
        var route=obs.Request.ContentRoute!;
        route.NativeTransferFailed=true;
        try
        {
            obs.RestoreJournal?.Invoke();
            if(obs.Source.Matches(obs.Item)&&obs.Source.Inventory!.childItems.Contains(obs.Item)&&
                (obs.Receiver==null||obs.ReceiverPose.Matches(obs.Receiver)&&obs.Target!.childItems.Contains(obs.Receiver))&&
                ReferenceEquals(obs.Move!.Actual,obs.Item))
            {
                obs.Move.Content?.AssertOriginal();
                return;
            }
            var source=obs.Source.Inventory!;
            var target=obs.Target!;
            ClosedInsertOperation.RestoreNativeTransfer(target,obs.Receiver,obs.Move!,obs.ReceiverPose.Count);
            source.Validate();source.ForceRecomputeDynamicBackground();
            if(!ReferenceEquals(target,source)){target.Validate();target.ForceRecomputeDynamicBackground();}
            if(!obs.Source.Matches(obs.Item)||!source.childItems.Contains(obs.Item)||
                obs.Receiver!=null&&(!obs.ReceiverPose.Matches(obs.Receiver)||!target.childItems.Contains(obs.Receiver)))
                throw new InvalidOperationException("Native route transfer restoration did not verify.");
            obs.Move!.Content?.AssertOriginal();
        }
        catch(Exception ex)
        {
            route.RollbackUnsafe=true;
            obs.Request.Undo.Invalidate();
            SortErrorRecord.External("storage-routing-native-transfer-rollback",ex);
        }
    }
}
