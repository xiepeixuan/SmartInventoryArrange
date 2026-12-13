namespace SmartInventoryArrange;

internal sealed class AltCrossTransfer
{
    private sealed record Destination(GameGridInventory Grid,GridShape Shape);
    internal AltCrossInput Input {get;}
    private readonly InsertInventorySnapshot[] _snapshots;
    private readonly Dictionary<string,GameItem> _sourceItems,_targetItems;
    private readonly GameItem _dragged;
    private readonly GridShape _anchor;
    internal AltCrossTransfer(AltCrossInput input,InsertInventorySnapshot source,InsertInventorySnapshot target,
        Dictionary<string,GameItem> sourceItems,Dictionary<string,GameItem> targetItems,GameItem dragged,GridShape anchor)
    {Input=input;_snapshots=new[]{source,target};_sourceItems=sourceItems;_targetItems=targetItems;_dragged=dragged;_anchor=anchor;}

    internal void Commit(AltCrossPlan plan,Func<bool> eligible)
    {
        var before=new Dictionary<GameItem,Destination>();
        foreach(var s in _snapshots)
        foreach(var e in s.Entries)before.Add(e.Item,new(s.Inventory,e.Shape));
        var after=new Dictionary<GameItem,Destination>(before);
        var source=_snapshots[0].Inventory;var target=_snapshots[1].Inventory;
        after[_dragged]=new(target,_anchor);
        foreach(var q in plan.Source)
        {
            var i=_sourceItems[q.StableId];
            after[i]=new(source,InventoryTransaction.InsertTarget(i,q,source));
        }
        foreach(var q in plan.Target)
        {
            var i=_targetItems[q.StableId];
            after[i]=new(target,InventoryTransaction.InsertTarget(i,q,target));
        }
        var changed=after.Keys.Where(i=>before[i].Grid!=after[i].Grid||
            UndoInventory.Geometry(before[i].Shape)!=UndoInventory.Geometry(after[i].Shape)).ToList();
        if(changed.Count==0||changed.Count>8192||!eligible())throw new OperationCanceledException();
        var moving=changed.Where(i=>before[i].Grid!=after[i].Grid).ToArray();
        var destinations=moving.ToDictionary(i=>i,i=>after[i].Grid);
        foreach(var i in moving)
            if(!NativeTransferContent.CanStage(i,before[i].Grid,after[i].Grid))
                throw new OperationCanceledException("Alt counter context changed.");
            else if(FixedPlacementController.WouldNest(i,after[i].Grid)||FixedPlacementController.WouldNest(i,after[i].Grid,destinations))
                throw new InvalidOperationException("Alt placement would create a container ownership cycle.");
        foreach(var i in changed)
        {
            var dest=after[i];
            if(RepackProtection.Holds(i)||NativeRules.IsAnchored(i)||!i.MayRemove()||i.MaxNumRemove()<i.unitCount||
               !GeneralHelper.MayPlayerInsertInto(dest.Grid)||!dest.Grid.MayHaveValidInventorySlot(i)||
               !dest.Grid.CheckShapePlacement(i,dest.Shape,changed))
                throw new InvalidOperationException("Native exact placement precheck rejected.");
        }
        foreach(var s in _snapshots)s.AssertOriginal("alt-before-commit");
        if(!eligible())throw new OperationCanceledException();
        var content=NativeTransferContent.Capture(_snapshots);
        try
        {
            Apply(after,true);
            Validate(after,recovering:false);
            content?.AssertDependents();
            var undo=new InsertUndo{AltPlacement=true};
            foreach(var i in changed)undo.Note(i,InsertUndo.Pose.Original(before[i].Grid,i.unitCount,before[i].Shape),InsertUndo.Pose.Read(i),content:content);
            ArrangeUndo.RememberInsertion(undo,throwOnFailure:true);
        }
        catch(Exception primary)
        {
            try
            {
                Apply(before,false);
                Validate(before,recovering:true);
                foreach(var s in _snapshots)s.AssertOriginal("alt-rollback");
                content?.AssertOriginal();
            }
            catch(Exception recovery){throw new AggregateException("Alt placement rollback failed.",primary,recovery);}
            throw new InvalidOperationException("Alt placement failed; rollback=restored-verified.",primary);
        }

        void Apply(Dictionary<GameItem,Destination> poses,bool validateSlots)
        {
            foreach(var i in moving)
            {
                if(i.parentInventory==null||ReferenceEquals(i.parentInventory,poses[i].Grid))continue;
                if((!ReferenceEquals(i.parentInventory,source)&&!ReferenceEquals(i.parentInventory,target))||!i.parentInventory.Expel(i))
                    throw new InvalidOperationException("Alt placement detach rejected.");
            }
            foreach(var i in changed)i.modifiedShape=poses[i].Shape.Clone();
            foreach(var i in moving)
            {
                var dest=poses[i];
                if(ReferenceEquals(i.parentInventory,dest.Grid))continue;
                if(i.parentInventory!=null)throw new InvalidOperationException("Unexpected Alt placement parent.");
                if(validateSlots)
                {
                    var slot=dest.Grid.TryInventorySlot(i,i.unitCount,dest.Shape,i.modifiedState);
                    if(slot==null||slot.targetItem!=null||slot.numTransfer<i.unitCount||
                        FixedPlacementController.WouldNest(i,dest.Grid))
                        throw new InvalidOperationException("Native Alt placement slot rejected.");
                }
                if(!dest.Grid.UncheckedAccept(i))throw new InvalidOperationException("Alt placement attach rejected.");
            }
            foreach(var s in _snapshots){s.Inventory.Validate();s.Inventory.ForceRecomputeDynamicBackground();}
        }
        void Validate(Dictionary<GameItem,Destination> poses,bool recovering)
        {
            foreach(var s in _snapshots)
            {
                s.AssertGeometry();
                var grid=s.Inventory;
                var members=poses.Where(p=>ReferenceEquals(p.Value.Grid,grid)).Select(p=>p.Key).ToHashSet();
                if(grid.childItems.Count!=members.Count||!members.SetEquals(grid.childItems))
                    throw new InvalidOperationException("Alt placement membership changed.");
                foreach(var i in grid.childItems)
                    if(!ReferenceEquals(i.parentInventory,grid)||UndoInventory.Geometry(i.modifiedShape)!=UndoInventory.Geometry(poses[i].Shape)||
                        (!ExpandedStorageHost.Is(i)&&!grid.CheckInventorySlotStillValid(i,i.modifiedShape,i.modifiedState)))
                        throw new InvalidOperationException("Alt placement final slot or pose rejected.");
            }
            foreach(var s in _snapshots)foreach(var e in s.Entries)
            {
                var landing=poses[e.Item].Grid;
                s.AssertContent(e,e.Count,content,!recovering&&!ReferenceEquals(s.Inventory,landing)?new NativeTransferContent.Landing(landing):null);
                if(!ReferenceEquals(e.Item.parentInventory,poses[e.Item].Grid)||
                   UndoInventory.Geometry(e.Item.modifiedShape)!=UndoInventory.Geometry(poses[e.Item].Shape))
                    throw new InvalidOperationException("Alt placement was changed by a native callback.");
            }
        }
    }
}
