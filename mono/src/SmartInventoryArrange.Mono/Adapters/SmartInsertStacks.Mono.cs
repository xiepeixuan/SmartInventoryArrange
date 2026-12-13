using SmartInventoryArrange.Core;
namespace SmartInventoryArrange;

// Native stack-only fast path. No layouts, fake items or fresh game factories.
internal static class SmartInsertStacks
{
    private sealed record Change(SmartInsertItem Request,GameItem Receiver,int SourceBefore,int ReceiverBefore,GridShape SourceShape);
    internal static int Try(SmartInsertRequest request,InsertInventorySnapshot[] snapshots,Func<bool> eligible)
    {
        var changes=new List<Change>();var expected=snapshots.SelectMany(s=>s.Entries).ToDictionary(e=>e.Item,e=>e.Count);
        int units=0;
        foreach(var i in request.Items)
            if(!NativeTransferContent.CanStage(i.Item,i.Source,request.Target.Inventory))return 0;
        var content=NativeTransferContent.Capture(snapshots);
        void Verify()
        {
            foreach(var snapshot in snapshots)
            {
                snapshot.AssertGeometry();
                if(!new HashSet<GameItem>(snapshot.Entries.Where(e=>expected[e.Item]>0).Select(e=>e.Item)).SetEquals(snapshot.Inventory.childItems))
                    throw new InvalidOperationException("Native stacking changed unrelated membership.");
                foreach(var entry in snapshot.Entries)
                {
                    int count=expected[entry.Item];
                    if(count==0&&entry.Item.parentInventory!=null)
                        throw new InvalidOperationException("Native stacking did not detach the consumed source.");
                    snapshot.AssertContent(entry,count,content,count==0?new NativeTransferContent.Landing(null,request.Target.Inventory):null);
                    if(UndoInventory.Geometry(entry.Item.modifiedShape)!=entry.Geometry)throw new InvalidOperationException("Native stacking changed shape.");
                    if(expected[entry.Item]>0&&(!ReferenceEquals(entry.Item.parentInventory,snapshot.Inventory)||
                        (!ExpandedStorageHost.Is(entry.Item)&&!snapshot.Inventory.CheckInventorySlotStillValid(entry.Item,entry.Item.modifiedShape,entry.Item.modifiedState))))
                        throw new InvalidOperationException("Native stacking final source/destination slot invalid.");
                }
            }
            content?.AssertDependents();
        }
        try
        {
            foreach(var i in request.Items)
            {
                int remaining=i.Amount;
                foreach(var receiver in request.Target.Inventory.childItems.ToArray())
                {
                    if(remaining<=0||i.Item.unitCount<=0)break;
                    if(receiver.identifier!=i.Item.identifier||RepackProtection.Holds(i.Item)||RepackProtection.Holds(receiver)||!receiver.MayStack(i.Item))continue;
                    var slot=receiver.GetStackSlot(i.Item);
                    if(slot==null||!ReferenceEquals(slot.targetItem,receiver)||slot.numTransfer<1)continue;
                    if(!eligible())throw new OperationCanceledException("Stacking request expired.");
                    var change=new Change(i,receiver,i.Item.unitCount,receiver.unitCount,i.Item.modifiedShape.Clone());changes.Add(change);
                    int accepted=slot.TryAcceptOnce(remaining);
                    int delta=change.SourceBefore-i.Item.unitCount;
                    if(accepted<1||delta!=accepted||receiver.unitCount-change.ReceiverBefore!=accepted)
                        throw new InvalidOperationException("Native stacking quantity conservation failed.");
                    expected[i.Item]-=accepted;expected[receiver]+=accepted;remaining-=accepted;units+=accepted;
                    Verify();
                    if(!eligible())throw new OperationCanceledException("Stacking cancelled during native callback.");
                }
            }
            if(units>0)
            {
                try
                {
                    var before=new Dictionary<GameItem,InsertUndo.Pose>();
                    foreach(var c in changes)
                    {
                        if(!before.ContainsKey(c.Request.Item))
                            before.Add(c.Request.Item,InsertUndo.Pose.Original(c.Request.Source,c.SourceBefore,c.SourceShape));
                        if(!before.ContainsKey(c.Receiver))
                            before.Add(c.Receiver,InsertUndo.Pose.Read(c.Receiver) with{Count=c.ReceiverBefore});
                    }
                    foreach(var p in before)request.Undo.Note(p.Key,p.Value,InsertUndo.Pose.Read(p.Key),
                        content:content,peer:p.Key.unitCount==0?request.Target.Inventory:null);
                }
                catch(Exception ex){request.Undo.Invalidate();SortErrorRecord.External("smart-insert-stack-undo-record",ex);}
            }
            return units;
        }
        catch(Exception primary)
        {
            Exception? recovery=null;
            try
            {
                foreach(var change in changes.AsEnumerable().Reverse())
                {
                    int delta=change.SourceBefore-change.Request.Item.unitCount;
                    if(delta==0&&change.Receiver.unitCount==change.ReceiverBefore)continue;
                    if(delta<0||change.Receiver.unitCount-change.ReceiverBefore!=delta)throw new InvalidOperationException("Native stacking rollback quantity is not journaled.");
                    SlotMarker.StackItemUnchecked(change.Receiver,change.Request.Item,delta);
                    if(change.Request.Item.parentInventory==null)
                    {
                        change.Request.Item.modifiedShape=change.SourceShape.Clone();
                        if(!change.Request.Source.UncheckedAccept(change.Request.Item))throw new InvalidOperationException("Native stacking source recovery failed.");
                    }
                }
                foreach(var snapshot in snapshots)snapshot.AssertOriginal();
                content?.AssertOriginal();
            }
            catch(Exception ex){recovery=ex;}
            if(recovery!=null)foreach(var snapshot in snapshots)ArrangeUndo.Discard(snapshot.Inventory);
            if(recovery!=null)throw new AggregateException("Native stacking rollback=failed",primary,recovery);
            throw new InvalidOperationException("Native stacking rollback=restored-verified",primary);
        }
    }
}
