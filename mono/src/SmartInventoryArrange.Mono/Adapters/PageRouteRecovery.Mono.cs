namespace SmartInventoryArrange;

// A receipt of the native lookup we interrupted, not a new drag. It is
// consumed once, on the main thread, after the mod transaction is unwound.
internal sealed partial class PageRouteGesture
{
    private readonly GameInventory _ownerParent;
    private readonly string _ownerId;
    private readonly int _ownerInstance;
    private readonly long _world;
    private readonly bool _group;
    private bool _ended;
    private HashSet<GameItem>? _superseded;
    internal bool WorldCurrent=>_world==SmartInsertController.RoutingWorld;
    internal bool RecoveryQueued,RollbackUnsafe,NativeTransferFailed;
    internal InsertUndo? WriteJournal;
    internal void Supersede(IEnumerable<SmartInsertItem> replacements)
    {
        foreach(var replacement in replacements)
            if(Intercepted.Contains(replacement.Item))(_superseded??=new()).Add(replacement.Item);
    }

    internal bool Untouched(SmartInsertItem i)=>ReferenceEquals(i.Item.parentInventory,i.Source)&&
        i.Item.identifier==i.QueuedIdentifier&&i.Item.uniqueId==i.QueuedUniqueId&&i.Item.unitCount==i.ObservedCount&&
        i.Source.childItems.Contains(i.Item)&&UndoInventory.Geometry(i.Item.modifiedShape)==i.QueuedGeometry;

    internal void Recover(SmartInsertRequest attempt,string reason)
    {
        if(Posted)return;
        Posted=true;
        if(attempt.Feedback!=null)SmartInsertFeedback.Cancel(attempt.Feedback);
        bool handback=reason=="external-group";
        int sent=0,remainingAtSource=0,unknown=handback?Intercepted.Count:0;
        string result="abandoned";long accepted=0;
        try
        {
            if(!WorldCurrent||!GameWork.Running)return;
            if(reason=="external-lookup-mutated-source"){result="external";return;}
            if(!RollbackUnsafe&&AcceptedUnits>0&&Request.Undo.Forwarded(Request.Items))
            {result="forwarded";return;}
            if(RollbackUnsafe||WriteJournal is {} journal&&!journal.RevertUnfinishedRoute())
            {result="rollback-not-verified";return;}

            var owner=Request.ClosedScope!.Owner;
            if(!ReferenceEquals(owner.parentInventory,_ownerParent)||_ownerParent is GameGridInventory ownerGrid&&!ownerGrid.childItems.Contains(owner)||
                owner.uniqueId!=_ownerInstance||owner.identifier!=_ownerId||!ReferenceEquals(owner.contentWindow,Request.ClosedScope.Window)||
                owner is GameItemElement ownerElement&&ownerElement.IsDestroyed()||!GeneralHelper.MayPlayerInsertInto(owner))
            {result="target-unavailable";return;}

            result="native-no-fit";
            foreach(var i in Request.Items)
            {
                if(!WorldCurrent||!GameWork.Running)break;
                if(!Intercepted.Contains(i.Item)||_superseded?.Contains(i.Item)==true)continue;
                if(handback&&(!Untouched(i)||i.Item.MaxNumRemove()<i.Amount))continue;
                var item=i.Item;
                if(!ReferenceEquals(item.parentInventory,i.Source)||!i.Source.childItems.Contains(item)||item.uniqueId!=i.QueuedUniqueId||
                    item.identifier!=i.QueuedIdentifier||item is GameItemElement element&&element.IsDestroyed()||
                    !GeneralHelper.IsItemOwned(item)||!item.MayRemove()||!owner.MayHaveValidInventorySlot(item))continue;
                int amount=Math.Min(i.Amount,item.unitCount);
                if(amount<1||item.MaxNumRemove()<1)continue;
                if(handback)
                {
                    // Posted was claimed before entering the native loop. Only
                    // withheld, still intact requests may be offered once.
                    if(!Intercepted.Remove(item))continue;
                    using var held=new GroupPlacementGuard.Probe(owner,item);
                    int remaining=GraphUtils.TryAcceptAll(owner,item,amount);
                    if(remaining<0||remaining>amount){GroupPlacementGuard.Caution("RECEIPT");break;}
                    sent++;unknown--;accepted+=amount-remaining;
                    if(remaining>0)remainingAtSource++;
                    continue;
                }
                using var probe=new GroupPlacementGuard.Probe(owner,item);
                try{AcceptLikeNative(i,owner,amount,ref accepted);}
                finally{if(probe.Skipped){probe.Late("recovery");result="external";}}
                if(probe.Skipped)return;
            }
            if(accepted>0)result="native-inserted";
        }
        catch(Exception ex)
        {
            if(result!="external")result="native-error";
            SortErrorRecord.External("storage-routing-native-recovery",ex,true);
        }
        finally
        {
            if(handback&&(unknown!=0||remainingAtSource!=0))
                GroupPlacementGuard.PartialReturn(sent,remainingAtSource,unknown);
            if(result!="abandoned")
            {
                if(result=="rollback-not-verified")GroupPlacementGuard.Caution(AcceptedUnits>0?"RECEIPT":"UNVERIFIED");
                else if(result=="native-error")GroupPlacementGuard.Caution("RECEIPT");
                else if(!handback&&result is not ("forwarded" or "external"))SmartInsertFeedback.RouteFallback(accepted>0);
                MonoLog.Msg($"SIA_ROUTE_FALLBACK reason={SmartInsertController.OneLine(reason)} result={result} units={accepted}");
            }
            Timing.CancelReason=reason;
            Timing.Done(result,attempt.Work);
        }
    }

    private void AcceptLikeNative(SmartInsertItem incoming,GameItem owner,int left,ref long accepted)
    {
        // Native EndDrag and GraphUtils.TryAcceptAll share this 40-slot loop.
        // The group version stops when TryAcceptOnce takes zero; single drag retries.
        var item=incoming.Item;
        for(int k=0;k<40&&left>0&&WorldCurrent&&GameWork.Running;k++)
        {
            var slot=owner.TryFindOneValidInventorySlot(item);
            if(slot==null||slot.numTransfer<1)break;
            var target=slot.targetItem?.parentInventory??slot.inventory;
            var receiver=slot.targetItem;
            var from=InsertUndo.Pose.Read(item);
            int receiverBefore=receiver?.unitCount??0;
            var move=new SmartInsertTransaction.Move(incoming,from.Shape){Slot=slot};
            int took;
            var priorMove=SmartInsertSplitJournal.Active;
            try
            {
                SmartInsertSplitJournal.Active=move;
                took=slot.TryAcceptOnce(left);
                if(took<0||took>left||took==0&&Changed())
                    throw new InvalidOperationException("Native fallback slot gave an inconsistent transfer receipt.");
            }
            catch(Exception primary)
            {
                if(Changed()&&target!=null)
                {
                    try
                    {
                        ClosedInsertOperation.RestoreNativeTransfer(target,receiver,move,receiverBefore);
                        incoming.Source.Validate();incoming.Source.ForceRecomputeDynamicBackground();
                        if(target is GameGridInventory grid&&!ReferenceEquals(grid,incoming.Source))
                        {grid.Validate();grid.ForceRecomputeDynamicBackground();}
                        if(Changed())throw new InvalidOperationException("Native fallback slot restoration did not verify.");
                    }
                    catch(Exception recovery){throw new AggregateException("Native fallback slot rollback=failed",primary,recovery);}
                }
                throw;
            }
            finally{SmartInsertSplitJournal.Active=priorMove;}
            accepted+=took;left-=took;
            if(took==0&&_group)break;
            bool Changed()=>!from.Matches(item)||receiver!=null&&(receiver.unitCount!=receiverBefore||!ReferenceEquals(receiver.parentInventory,target));
        }
    }
}
