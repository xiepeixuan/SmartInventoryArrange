using System.Collections;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed record SmartInsertItem(GameItem Item,GameGridInventory Source,int Amount,int ObservedCount,string QueuedGeometry,string Id,OpenInventories.Target SourceWindow)
{
    internal bool OutputSource {get;init;}
    internal bool ExplicitPartial {get;init;}
    internal int QueuedUniqueId {get;init;}=Item.uniqueId;
    internal string QueuedIdentifier {get;init;}=Item.identifier;
}
internal sealed record SmartInsertRequest(OpenInventories.Target Target,SmartInsertItem[] Items,long Epoch,long Lifecycle,bool DefaultOrientation,bool KeepContainers,InsertUndo Undo,SmartInsertFeedback.Attempt? Feedback=null)
{
    internal bool IsGroup {get;init;}
    internal bool RequireFormationBatch {get;init;}
    internal Cell? DropAnchor {get;init;}
    internal InsertWork Work {get;init;}=new(0);
    internal InsertBudgetTable.Rule SelectBudget(int usable,int pages)
    {
        var rule=InsertBudgetTable.Get(usable,pages);
        Work.ExtendTo(rule.EquivalentMs);
        return rule;
    }
    internal ClosedInsertScope? ClosedScope {get;init;}
    internal PageRouteGesture? ContentRoute {get;init;}
    internal FacilityDropNotice? FacilityNotice {get;init;}
    internal bool AcceptsNativePage(GameGridInventory? inventory)=>ClosedScope is {} scope?
        scope.NativeOrder.Any(x=>ReferenceEquals(x.Grid,inventory)):ReferenceEquals(Target.Inventory,inventory);
}

internal sealed class InsertInventorySnapshot
{
    internal readonly GameGridInventory Inventory;
    internal readonly List<UndoInventory.Entry> Entries=new();
    private Dictionary<GameItem,CapturedNativeState> _states=new();
    private readonly string _geometry;
    private readonly GameItem[] _members;
    internal InsertInventorySnapshot(GameGridInventory inventory)
    {Inventory=inventory;_geometry=UndoInventory.Geometry(inventory.inventoryShape);_members=inventory.childItems.ToArray();}
    // Direct placement does one exact confirmation at the atomic boundary;
    // an earlier monolithic re-read at the end of each capture is redundant.
    internal IEnumerable<int> Capture(bool confirm=true)
    {
        foreach(var item in _members)
        {
            Entries.Add(ReadEntry(item));
            _states.Add(item,InstanceOrderNative.CaptureRaw(item));
            yield return 0;
        }
        if(confirm)AssertOriginal("capture-inventory",true);
    }
    private static UndoInventory.Entry ReadEntry(GameItem item)=>new(item,item.identifier,item.uniqueId,item.unitCount,NativeRules.IsAnchored(item),
        string.Join("\u001f",(item.itemTypes??new()).OrderBy(t=>t,StringComparer.Ordinal)),item.modifiedShape.Clone(),UndoInventory.Geometry(item.modifiedShape));

    private InsertInventorySnapshot(GameGridInventory inventory,string geometry,List<GameItem> members,
        IReadOnlyDictionary<GameItem,UndoInventory.Entry> oldEntries,Dictionary<GameItem,CapturedNativeState> exactStates)
    {
        Inventory=inventory;_geometry=geometry;_members=Array.Empty<GameItem>();
        foreach(var item in members)
        {
            string pose=UndoInventory.Geometry(item.modifiedShape);
            Entries.Add(oldEntries.TryGetValue(item,out var prior)&&prior.Geometry==pose
                ?prior with{Count=item.unitCount}:ReadEntry(item));
            _states.Add(item,exactStates.TryGetValue(item,out var state)?state:InstanceOrderNative.CaptureRaw(item));
        }
    }
    internal InsertInventorySnapshot VerifiedAfter(List<GameItem> members,IReadOnlyDictionary<GameItem,UndoInventory.Entry> old,
        Dictionary<GameItem,CapturedNativeState> exactStates)=>new(Inventory,_geometry,members,old,exactStates);

    internal InsertInventorySnapshot? AfterArrangement(UndoInventory arranged)
    {
        var before=arranged.Before.ToDictionary(e=>e.Item);
        if(before.Count!=Entries.Count||Entries.Any(e=>!before.TryGetValue(e.Item,out var b)||e.Geometry!=b.Geometry||
            e.Count!=b.Count||e.Identifier!=b.Identifier||e.UniqueId!=b.UniqueId||e.Anchored!=b.Anchored||e.Types!=b.Types)||
            UndoInventory.Geometry(Inventory.inventoryShape)!=_geometry)return null;
        var after=new InsertInventorySnapshot(Inventory);
        foreach(var _ in after.Capture(confirm:false)){}
        if(after.Entries.Count!=before.Count||after.Entries.Any(e=>!_states.TryGetValue(e.Item,out var old)||
            !old.SameValues(after._states[e.Item])&&!TemperatureDriftGuard.IsTemperatureOnly(old.Snapshot,after._states[e.Item].Snapshot)))return null;
        return after;
    }
    internal void RestoreAndVerifyMemberOrder()
    {
        var members=Inventory.childItems;
        if(members.Count!=Entries.Count)throw new InvalidOperationException("Cross-page recovery membership count changed.");
        var present=members.ToHashSet();
        if(present.Count!=Entries.Count||Entries.Any(x=>!present.Contains(x.Item)||!ReferenceEquals(x.Item.parentInventory,Inventory)))
            throw new InvalidOperationException("Cross-page recovery membership identity changed.");
        for(int i=0;i<Entries.Count;i++)members[i]=Entries[i].Item;
        if(!members.SequenceEqual(Entries.Select(x=>x.Item)))
            throw new InvalidOperationException("Cross-page member order was not restored.");
    }
    internal void AppendFailureFingerprint(InsertFailureFingerprint content)
    {
        content.Add(NativeIdentity.Of(Inventory).ToInt64());content.Add(_geometry);content.Add(Entries.Count);
        foreach(var entry in Entries)
        {
            content.Add(NativeIdentity.Of(entry.Item).ToInt64());content.Add(entry.Identifier);content.Add(entry.UniqueId);
            content.Add(entry.Count);content.Add(entry.Anchored);content.Add(entry.Types);content.Add(entry.Geometry);
            content.Add(_states[entry.Item].Snapshot.Fingerprint);
        }
    }
    internal void AssertOriginal(string stage="original",bool allowTemperatureRebase=false)
    {
        var current=ReadCurrent(stage);
        var changed=current.Where(p=>!_states[p.Key].SameValues(p.Value)).ToArray();
        if(changed.Length==0)return;
        if(!allowTemperatureRebase||changed.Any(p=>!TemperatureDriftGuard.IsTemperatureOnly(_states[p.Key].Snapshot,p.Value.Snapshot)))
            throw StateChanged(stage,_states,current);
        // The SAME exact thermal whitelist as manual sorting: no other tag,
        // identity, count, order/feature or pose may change. Native callbacks
        // must agree with a second strict reading before publishing any rebase.
        foreach(var entry in Entries)
            if(!ExpandedStorageHost.Is(entry.Item)&&!Inventory.CheckInventorySlotStillValid(entry.Item,entry.Item.modifiedShape,entry.Item.modifiedState))
                throw Changed(stage,entry,"native-slot","valid","rejected");
        var confirmed=ReadCurrent(stage+"-confirm");
        if(current.Any(p=>!p.Value.SameValues(confirmed[p.Key])))throw StateChanged(stage+"-confirm",current,confirmed);
        var details=string.Join(" || ",changed.Select(p=>"item="+p.Key.identifier+":"+p.Key.uniqueId+" "+string.Join(" | ",TemperatureDriftGuard.Differences(_states[p.Key].Snapshot,p.Value.Snapshot))));
        _states=confirmed;
        MonoLog.Msg($"Smart insert state delta: stage={stage}, inventory={NativeIdentity.Of(Inventory)}, decision=temperature-only-rebase, changedItems={changed.Length}, {details}");
    }
    private Dictionary<GameItem,CapturedNativeState> ReadCurrent(string stage)
    {
        if(UndoInventory.Geometry(Inventory.inventoryShape)!=_geometry)throw Changed(stage,null,"container-geometry",_geometry,UndoInventory.Geometry(Inventory.inventoryShape));
        if(Inventory.childItems.Count!=Entries.Count)throw Changed(stage,null,"membership-count",Entries.Count,Inventory.childItems.Count);
        var members=new HashSet<GameItem>(Inventory.childItems);
        var current=new Dictionary<GameItem,CapturedNativeState>();
        foreach(var entry in Entries)
        {
            if(!members.Remove(entry.Item))throw Changed(stage,entry,"membership","present once","missing or duplicated");
            if(!ReferenceEquals(entry.Item.parentInventory,Inventory))throw Changed(stage,entry,"parent",NativeIdentity.Of(Inventory),NativeIdentity.Of(entry.Item.parentInventory));
            if(entry.Item.identifier!=entry.Identifier)throw Changed(stage,entry,"identifier",entry.Identifier,entry.Item.identifier);
            if(entry.Item.uniqueId!=entry.UniqueId)throw Changed(stage,entry,"uniqueId",entry.UniqueId,entry.Item.uniqueId);
            if(entry.Item.unitCount!=entry.Count)throw Changed(stage,entry,"count",entry.Count,entry.Item.unitCount);
            if(NativeRules.IsAnchored(entry.Item)!=entry.Anchored)throw Changed(stage,entry,"anchored",entry.Anchored,NativeRules.IsAnchored(entry.Item));
            string types=string.Join("\u001f",(entry.Item.itemTypes??new()).OrderBy(t=>t,StringComparer.Ordinal));
            if(types!=entry.Types)throw Changed(stage,entry,"categories",entry.Types,types);
            string pose=UndoInventory.Geometry(entry.Item.modifiedShape);
            if(pose!=entry.Geometry)throw Changed(stage,entry,"pose",entry.Geometry,pose);
            current.Add(entry.Item,InstanceOrderNative.CaptureRaw(entry.Item));
        }
        return current;
    }
    private OperationCanceledException Changed(string stage,UndoInventory.Entry? entry,string field,object expected,object actual)
        =>new($"Insert snapshot rejected: stage={stage}, inventory={NativeIdentity.Of(Inventory)}, item={entry?.Identifier??"<container>"}:{entry?.UniqueId}, field={field}, expected={expected}, actual={actual}.");
    private OperationCanceledException StateChanged(string stage,IReadOnlyDictionary<GameItem,CapturedNativeState> before,IReadOnlyDictionary<GameItem,CapturedNativeState> after)
        =>new($"Insert snapshot rejected: stage={stage}, inventory={NativeIdentity.Of(Inventory)}, field=state; "+string.Join(" || ",after.Where(p=>!before[p.Key].SameValues(p.Value)).Select(p=>"item="+p.Key.identifier+":"+p.Key.uniqueId+" "+string.Join(" | ",TemperatureDriftGuard.Differences(before[p.Key].Snapshot,p.Value.Snapshot)))));
    internal CapturedNativeState AssertContent(UndoInventory.Entry entry,int count,
        NativeTransferContent? content=null,NativeTransferContent.Landing? landing=null)
    {
        if(entry.Item.identifier==entry.Identifier&&entry.Item.uniqueId==entry.UniqueId&&entry.Item.unitCount==count&&
            NativeRules.IsAnchored(entry.Item)==entry.Anchored&&string.Join("\u001f",(entry.Item.itemTypes??new()).OrderBy(t=>t,StringComparer.Ordinal))==entry.Types)
            return NativeTransferContent.Assert(entry.Item,_states[entry.Item],content,landing);
        throw new InvalidOperationException("Insertion changed native identity/count/content: "+entry.Identifier);
    }
    internal void AssertGeometry()
    {if(UndoInventory.Geometry(Inventory.inventoryShape)!=_geometry)throw new InvalidOperationException("Insertion changed container shape.");}
}

internal sealed class SmartInsertTransaction
{
    internal sealed class Move
    {
        internal readonly SmartInsertItem Request;
        internal readonly GridShape OriginalShape;
        internal readonly int OriginalCount;
        internal SlotMarker? Slot;
        internal int Accepted;
        internal GameItem? SplitInstance;
        internal int SplitAmount;
        internal NativeTransferContent? Content;
        internal Move(SmartInsertItem request,GridShape? capturedShape=null)
        {Request=request;OriginalShape=capturedShape??request.Item.modifiedShape.Clone();OriginalCount=request.Item.unitCount;}
        internal GameItem Actual=>Slot?.item!=null&&!ReferenceEquals(Slot.item,Request.Item)?Slot.item:SplitInstance??Request.Item;
    }
    private readonly InventoryTransaction? _target;
    private readonly InventoryTransaction.LightInsertPage? _light;
    private readonly SmartInsertRequest _request;
    private readonly InsertInventorySnapshot[] _snapshots;
    internal string RollbackStatus {get;private set;}="not-started";
    internal int AcceptedItems {get;private set;}
    internal int AcceptedUnits {get;private set;}
    internal SmartInsertTransaction(InventoryTransaction target,SmartInsertRequest request,InsertInventorySnapshot[] snapshots)
    {_target=target;_request=request;_snapshots=snapshots;}
    internal SmartInsertTransaction(InventoryTransaction.LightInsertPage target,SmartInsertRequest request,InsertInventorySnapshot[] snapshots)
    {_light=target;_request=request;_snapshots=snapshots;}
    internal void AssertOriginal()
    {
        foreach(var snapshot in _snapshots)snapshot.AssertOriginal("insert-before-plan",true);
        _target?.AssertSnapshotCurrent("insert-before-plan");
        _light?.AssertCurrent();
    }
    internal void Commit(InsertPlan plan,Func<bool> eligible)
    {
        if(!StartupCompatibility.Available(CompatFeature.MakeRoom))throw new OperationCanceledException("Room-making compatibility changed before commit.");
        if(!plan.Complete||!Native34Solver.ValidateLayout(plan.Problem,plan.Placements))throw new InvalidOperationException("Insertion requires a complete legal union.");
        if(!eligible())throw new OperationCanceledException("Insertion target no longer eligible.");
        AssertOriginal();
        var selected=new HashSet<string>(plan.IncomingIds,StringComparer.Ordinal);
        var incoming=_request.Items.Where(i=>selected.Contains(i.Id)).ToArray();
        if(incoming.Length!=selected.Count)throw new InvalidOperationException("Insertion plan selected unknown identities.");
        var byId=plan.Placements.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
        var insertedModels=plan.Problem.Items.Where(i=>selected.Contains(i.StableId)).ToArray();
        DefaultOrientationPolicy.Validate(_request.DefaultOrientation,plan.Placements.Where(p=>selected.Contains(p.StableId)).ToArray(),insertedModels);
        var residents=plan.Placements.Where(p=>!selected.Contains(p.StableId)).ToArray();
        if(!plan.Direct&&plan.LocalMoves==0)(_target??throw new InvalidOperationException("Missing full candidate snapshot.")).ValidateOrientationPolicy(residents);
        var moves=new List<Move>();
        bool staged=false;
        NativeTransferContent? content=null;
        try
        {
            // Precheck ALL sources before moving any resident. Actual destination
            // slots are freshly queried after resident staging, never fabricated.
            foreach(var i in incoming)
                if(RepackProtection.Holds(i.Item)||!NativeTransferContent.CanStage(i.Item,i.Source,_request.Target.Inventory)||
                    !ReferenceEquals(i.Item.parentInventory,i.Source)||!i.Item.MayRemove()||i.Item.MaxNumRemove()<i.Amount||
                    !GeneralHelper.MayPlayerInsertInto(_request.Target.Inventory)||!_request.Target.Inventory.MayHaveValidInventorySlot(i.Item))
                    throw new OperationCanceledException("Insertion native transfer rules changed.");
            if(!eligible())throw new OperationCanceledException("Insertion cancelled at commit.");
            AssertOriginal();
            content=NativeTransferContent.Capture(_snapshots);
            if(!plan.Direct)
            {
                staged=true;
                if(plan.LocalMoves>0)
                {
                    if(_light!=null)_light.ApplyLocal(residents,plan.LocalMoves);
                    else _target!.ApplyLocalInsert(residents,plan.LocalMoves);
                }
                else _target!.Apply(residents);
            }
            // Native callbacks during resident staging must not invalidate sources.
            foreach(var snapshot in _snapshots.Where(s=>!ReferenceEquals(s.Inventory,_request.Target.Inventory)))snapshot.AssertOriginal();
            foreach(var i in incoming)
            {
                if(!eligible())throw new OperationCanceledException("Insertion cancelled during commit.");
                var native=InventoryTransaction.InsertTarget(i.Item,byId[i.Id],_request.Target.Inventory);
                var slot=_request.Target.Inventory.TryInventorySlot(i.Item,i.Amount,native,i.Item.modifiedState);
                if(slot==null||slot.numTransfer<1||slot.targetItem!=null)throw new InvalidOperationException("Native insertion slot rejected reserved destination.");
                var move=new Move(i){Slot=slot,Content=content};moves.Add(move);
                // TryAcceptOnce may split/expel before UncheckedAccept returns.
                // Keep the actual SlotMarker: its item changes to the split instance.
                int accepted;
                try{SmartInsertSplitJournal.Active=move;accepted=slot.TryAcceptOnce(i.Amount);}
                finally{SmartInsertSplitJournal.Active=null;}
                move.Accepted=accepted;
                if(accepted<1||!ReferenceEquals(move.Actual.parentInventory,_request.Target.Inventory)||
                    !InventoryTransaction.MatchesInsertTarget(move.Actual,byId[i.Id],_request.Target.Inventory))
                    throw new InvalidOperationException("Native insertion did not produce the verified destination.");
            }
            VerifyFinal(plan,moves,content);
            if(!eligible())throw new OperationCanceledException("Insertion cancelled after native callbacks.");
            AcceptedItems=moves.Count;AcceptedUnits=moves.Sum(m=>m.Accepted);
            RollbackStatus="not-needed";
        }
        catch(Exception primary)
        {
            Exception? recovery=null;
            try{Recover(moves,staged);content?.AssertOriginal();RollbackStatus="restored-verified";}
            catch(Exception error){RollbackStatus="failed";recovery=error;}
            // Exact verified recovery leaves old undo records valid. Only an
            // unverified recovery must retire histories for possibly changed data.
            if(recovery!=null)foreach(var s in _snapshots)ArrangeUndo.Discard(s.Inventory);
            if(recovery!=null)throw new AggregateException("Insertion failed; rollback="+RollbackStatus,primary,recovery);
            throw new InvalidOperationException("Insertion failed; rollback="+RollbackStatus,primary);
        }
        try
        {
            var target=_request.Target.Inventory;
            if(!plan.Direct)foreach(var e in _snapshots.Single(s=>ReferenceEquals(s.Inventory,target)).Entries)
                if(e.Item.modifiedShape.minX!=e.Shape.minX||e.Item.modifiedShape.minY!=e.Shape.minY||e.Item.modifiedShape.orientation!=e.Shape.orientation||e.Item.modifiedShape.flipped!=e.Shape.flipped)
                    _request.Undo.Note(e.Item,new(target,e.Count,e.Shape,e.Geometry),InsertUndo.Pose.Read(e.Item));
            foreach(var move in moves)
            {
                var original=move.Request.Item;var actual=move.Actual;
                _request.Undo.Note(original,InsertUndo.Pose.Original(move.Request.Source,move.OriginalCount,move.OriginalShape),InsertUndo.Pose.Read(original),content:content);
                if(!ReferenceEquals(original,actual))_request.Undo.Note(actual,new(null,0,null,""),InsertUndo.Pose.Read(actual),content:content,peer:move.Request.Source);
            }
        }
        catch(Exception ex){_request.Undo.Invalidate();SortErrorRecord.External("smart-insert-undo-record",ex);}
        _request.Undo.Publish();
    }
    private void VerifyFinal(InsertPlan plan,List<Move> moves,NativeTransferContent? content)
    {
        var target=_request.Target.Inventory;var selected=new HashSet<string>(plan.IncomingIds,StringComparer.Ordinal);
        // Validate the final refreshed state once, not a pre-refresh state that
        // callbacks may immediately invalidate. All native slot checks remain.
        target.Validate();target.ForceRecomputeDynamicBackground();
        foreach(var snapshot in _snapshots)
        {
            snapshot.AssertGeometry();
            var expected=new HashSet<GameItem>(snapshot.Entries.Select(e=>e.Item));
            foreach(var move in moves.Where(m=>ReferenceEquals(m.Request.Source,snapshot.Inventory)&&ReferenceEquals(m.Actual,m.Request.Item)))expected.Remove(move.Request.Item);
            if(ReferenceEquals(snapshot.Inventory,target))foreach(var move in moves)expected.Add(move.Actual);
            if(!expected.SetEquals(snapshot.Inventory.childItems)||snapshot.Inventory.childItems.Count!=expected.Count)throw new InvalidOperationException("Insertion final native membership mismatch.");
            foreach(var e in snapshot.Entries)
            {
                var move=moves.SingleOrDefault(m=>ReferenceEquals(m.Request.Item,e.Item));
                bool whole=move!=null&&ReferenceEquals(move.Actual,e.Item);
                snapshot.AssertContent(e,move!=null&&!whole?e.Count-move.Accepted:e.Count,content,
                    whole?new NativeTransferContent.Landing(target):null);
                if(move==null&&!ReferenceEquals(snapshot.Inventory,target)&&UndoInventory.Geometry(e.Item.modifiedShape)!=e.Geometry)
                    throw new InvalidOperationException("Insertion moved an unrelated source item.");
            }
            foreach(var item in snapshot.Inventory.childItems)
                if(!ReferenceEquals(item.parentInventory,snapshot.Inventory)||(!ExpandedStorageHost.Is(item)&&!snapshot.Inventory.CheckInventorySlotStillValid(item,item.modifiedShape,item.modifiedState)))
                    throw new InvalidOperationException("Insertion final native slot/state rejected.");
        }
        // Verify resident geometry AND fixed items against the immutable plan.
        var residentIds=(_target?.OriginalPlacements??_light!.Originals).Select(p=>p.StableId).ToHashSet(StringComparer.Ordinal);
        var residents=plan.Placements.Where(p=>residentIds.Contains(p.StableId)).ToArray();
        if(_light!=null)_light.AssertResidents(residents);
        else _target!.AssertInsertResidents(residents,plan.LocalMoves>0);
        foreach(var m in moves)
            if(m.Actual.unitCount!=(ReferenceEquals(m.Actual,m.Request.Item)?m.OriginalCount:m.Accepted)||
                m.Request.Item.unitCount+(ReferenceEquals(m.Actual,m.Request.Item)?0:m.Actual.unitCount)!=m.OriginalCount)
                throw new InvalidOperationException("Insertion source/destination quantity conservation failed.");
        foreach(var m in moves)if(!InventoryTransaction.MatchesInsertTarget(m.Actual,plan.Placements.Single(p=>p.StableId==m.Request.Id),target))
            throw new InvalidOperationException("Insertion post-refresh target changed.");
        if(content!=null)
        {
            foreach(var m in moves)if(!ReferenceEquals(m.Actual,m.Request.Item))
                content.AssertSplit(m.Actual,new(target,m.Request.Source));
            content.AssertDependents();
        }
    }
    private void Recover(List<Move> moves,bool staged)
    {
        foreach(var move in moves.AsEnumerable().Reverse())
        {
            var original=move.Request.Item;var actual=move.Actual;
            if(!ReferenceEquals(actual,original))
            {
                if(actual.parentInventory!=null&&!ReferenceEquals(actual.parentInventory,_request.Target.Inventory))throw new InvalidOperationException("Split item moved to an unrelated inventory.");
                if(actual.parentInventory!=null&&!_request.Target.Inventory.Expel(actual))throw new InvalidOperationException("Could not detach inserted split.");
                if(!ReferenceEquals(original.parentInventory,move.Request.Source)||original.unitCount+actual.unitCount!=move.OriginalCount)
                    throw new InvalidOperationException("Split recovery quantity/identity changed.");
                SlotMarker.StackItemUnchecked(actual,original,actual.unitCount);
            }
            else
            {
                if(original.parentInventory!=null&&!ReferenceEquals(original.parentInventory,move.Request.Source))
                {
                    if(!ReferenceEquals(original.parentInventory,_request.Target.Inventory)||!_request.Target.Inventory.Expel(original))throw new InvalidOperationException("Could not restore inserted item.");
                }
                original.modifiedShape=move.OriginalShape.Clone();
                if(original.parentInventory==null&&!move.Request.Source.UncheckedAccept(original))throw new InvalidOperationException("Original source rejected recovery.");
                // If GetSplitItem threw BEFORE returning, SlotMarker still owns the
                // original. Never invent/overwrite a missing amount or hide it.
                if(original.unitCount!=move.OriginalCount)
                {
                    // Exact journaled decrement only, never a stale whole-state
                    // overwrite. A factory failure can precede the clone result.
                    if(move.SplitAmount<1||original.unitCount!=move.OriginalCount-move.SplitAmount||!ReferenceEquals(original.parentInventory,move.Request.Source))
                        throw new InvalidOperationException("Native split quantity delta cannot be verified.");
                    original.unitCount+=move.SplitAmount;
                    original.Validate();
                    original.onChangeAmountItemFunc?.Invoke(original);
                    var sourceSlot=move.Request.Source.GetIncompleteItemInventorySlot(original);
                    original.onSlotChangeAmountItemFunc?.Invoke(original,move.Request.Source,sourceSlot);
                    move.Request.Source.onSlotChangeAmountItemFunc?.Invoke(original,move.Request.Source,sourceSlot);
                }
            }
        }
        if(staged)
        {
            if(_target!=null)_target.RestoreCapturedSnapshot();
            else foreach(var entry in _snapshots.Single(s=>ReferenceEquals(s.Inventory,_request.Target.Inventory)).Entries)
                if(UndoInventory.Geometry(entry.Item.modifiedShape)!=entry.Geometry)entry.Item.modifiedShape=entry.Shape.Clone();
        }
        foreach(var snapshot in _snapshots){snapshot.Inventory.Validate();snapshot.Inventory.ForceRecomputeDynamicBackground();snapshot.AssertOriginal();}
    }
}
