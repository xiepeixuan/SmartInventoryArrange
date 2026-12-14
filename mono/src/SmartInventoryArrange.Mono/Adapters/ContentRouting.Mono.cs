using System.Threading.Tasks;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    // Capture only direct children. Item properties are reread for every
    // operation and never stored in an ItemId catalogue.
    private sealed class ContentTab
    {
        internal ClosedInsertScope.Page Target {get;private set;}=null!;
        internal PageContentIndex Index {get;private set;}=new();
        private readonly Dictionary<GameItem,(string Id,int UniqueId,int Units,int Area,string[] Tags)> _items=new();
        internal ContentTab(ClosedInsertScope.Page target)=>Target=target;
        internal void Rebind(ClosedInsertScope.Page target)=>Target=target;
        internal void ClearBorrowed()
        {Target=null!;Index.Clear();_items.Clear();}
        internal IEnumerable<int> Read(bool reset)
        {
            if(reset){Index=new PageContentIndex();_items.Clear();}
            var grid=Target.Grid;
            foreach(var item in grid.childItems)
            {
                if(!ReferenceEquals(item.parentInventory,grid))
                    throw new PageRouteGesture.Conflict(Target.Tab,"parent","this page",NativeIdentity.Of(item.parentInventory));
                int area=Area(item);var tags=InstanceOrderNative.ReadTypeArray(item);
                Index.Add(item.identifier,item.unitCount,area,tags);
                _items.Add(item,(item.identifier,item.uniqueId,item.unitCount,area,tags));
                yield return 0;
            }
        }
        // Drop tentative arrivals without reading every page's game items a
        // second time. AssertCurrent still compares the original snapshot at commit.
        internal IEnumerable<int> RestoreProfile()
        {
            Index.Clear();
            foreach(var row in _items.Values)
            {
                Index.Add(row.Id,row.Units,row.Area,row.Tags);
                yield return 0;
            }
        }
        internal void AssertCurrent()
        {
            var grid=Target.Grid;
            var residents=grid.childItems;
            void Reject(string field,object? expected,object? actual)=>throw new PageRouteGesture.Conflict(Target.Tab,field,expected,actual);
            if(residents.Count!=_items.Count)Reject("membership-count",_items.Count,residents.Count);
            // Vanilla slot search sorts the physical list, even in preview.
            // Membership is an identity set, independent of that list order.
            var seen=new HashSet<GameItem>();
            foreach(var now in residents)
            {
                if(!_items.TryGetValue(now,out var old)||!seen.Add(now))
                    Reject("membership",string.Join("/",_items.Keys.Select(i=>i.uniqueId)),now.uniqueId);
                if(!ReferenceEquals(now.parentInventory,grid))Reject("parent",NativeIdentity.Of(grid),NativeIdentity.Of(now.parentInventory));
                if(old.Id!=now.identifier)Reject("identifier",old.Id,now.identifier);
                if(old.UniqueId!=now.uniqueId)Reject("uniqueId",old.UniqueId,now.uniqueId);
                if(old.Units!=now.unitCount)Reject("quantity ("+old.UniqueId+")",old.Units,now.unitCount);
                int area=Area(now);
                if(old.Area!=area)Reject("area ("+old.UniqueId+")",old.Area,area);
                var tags=now.itemTypes;
                if(old.Tags.Length!=(tags?.Count??0))Reject("category-count ("+old.UniqueId+")",old.Tags.Length,tags?.Count??0);
                for(int t=0;t<old.Tags.Length;t++)
                    if(old.Tags[t]!=tags![t])Reject("category ("+old.UniqueId+")",old.Tags[t],tags[t]);
            }
        }
    }

    private static int Area(GameItem item)=>item.GetModifiedItemSize();

    // Content-ranked layers may only reserve vacant native slots or complete stack merges. The
    // fixed per-group entitlement cannot be consumed by an earlier group.
    private const int ContentDirectLookupMs=25;

    internal IEnumerable<int> RunByContents(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Func<bool> eligible,
        Action<Task<InsertPlan>?> track,Action<SmartInsertRequest> activate)
    {
        var route=_request.ContentRoute!;
        long phase=PageRouteTiming.Start();
        var tabs=_scope.NativeOrder.Select(p=>new ContentTab(p)).ToArray();
        var byTab=tabs.ToDictionary(p=>p.Target.Tab);
        var groups=_request.Items.GroupBy(x=>x.Item.identifier,StringComparer.Ordinal)
            .Select(g=>(Id:g.Key,Area:g.Sum(x=>(long)Area(x.Item)),Items:g.OrderBy(x=>x.Item.uniqueId).ThenBy(x=>x.QueuedGeometry,StringComparer.Ordinal).ToArray()))
            .OrderByDescending(g=>g.Area).ThenBy(g=>g.Id,StringComparer.Ordinal).ToArray();

        route.Timing.GroupCount=groups.Length;
        _request.Work.ExtendTo(InsertBudgetTable.MinimumEquivalentMs);
        var captions=route.UseNames?NamedTabCaptions.Read(_scope):null;
        long perGroup=ContentDirectLookupMs*1_000_000L/groups.Length;

        foreach(var step in collect(ReadIndexes()))yield return step;
        route.Timing.Phase("content-index",phase);phase=PageRouteTiming.Start();

        var direct=new List<(Landing Landing,char Layer)>();
        var reserved=new HashSet<GameItem>();
        var routedTags=new Dictionary<GameItem,string[]>();
        InsertWork work=_request.Work;
        // A group may contain an unmatched item as well as a confirmed
        // preference. Keep the latter tentative until its native suffix fits.
        bool mixedNames=false;
        if(captions!=null&&!captions.Names.Values.Any(n=>n.Fallback||n.Items.Any(id=>groups.Any(g=>g.Id==id))||
            _request.Items.Any(i=>i.Item.itemTypes is {} types&&n.Match(i.Item.identifier,types,i.Item.spritePath)!=0)))captions=null;
        if(captions!=null)
        {
            long namesStart=PageRouteTiming.Start();
            var trial=new InsertWork(work.Remaining,work.Proof,work.FastShelf);
            foreach(var step in PlanDirect(trial,captions.Names))yield return step;
            route.Timing.Phase("named-direct",namesStart);
            if(reserved.Count==_request.Items.Length)work=trial;
            else if(_request.IsGroup&&direct.Any(x=>x.Layer is 'T' or 'S'))
            {
                mixedNames=true;
                work=trial;
                foreach(var key in direct.Where(x=>x.Landing.Pose!=null).Select(x=>x.Landing.Page.Target.Tab).Distinct())
                    foreach(var step in collect(byTab[key].RestoreProfile()))yield return step;
            }
            else
            {
                if(_request.IsGroup)route.PlanningSpent+=trial.Used;
                captions=null;direct.Clear();reserved.Clear();routedTags.Clear();
                foreach(var step in collect(ReadIndexes(reset:true)))yield return step;
            }
        }
        if(captions==null)
            foreach(var step in PlanDirect(work,null))yield return step;

        route.Timing.Phase("content-direct",phase);
        route.DirectWorkNs=work.Used;

        if(_request.IsGroup)
        {
            route.PlanningSpent+=Math.Max(0,work.Used-route.LastPaid);
            route.LastPaid=work.Used;
            if(route.PlanningSpent>GroupPlanLimit){SmartInsertController.AbortRoute(_request,"group-planning-budget");yield break;}
        }

        // Reuse the unchanged 3.17.72 dry run as the comparison receipt.
        // This is not a second legacy transfer and does not touch any inventory.
        List<(Landing Landing,char Layer)>? prepared=null;
        // A whole-batch alternative must not invalidate a name witness to
        // improve one unrelated item. Use the same S/C/N reservation ledger.
        if(!mixedNames&&route.BatchRoom&&SmartArrangeMonoMod.BatchRoutingReady&&!AlreadyRouted()&&ExperimentalHeadroom())
        {
            // The optional experiment may exhaust its search allowance. Keep the
            // native suffix witness first, charging the same gesture exactly once.
            if(_request.IsGroup&&direct.Count<_request.Items.Length)
            {
                prepared=new(_request.Items.Length);
                foreach(var step in PlanGroup(collect,check,eligible,track,tabs,direct,work,prepared,reserveOnly:true))
                    yield return step;
            }
            var scratch=SmartInventoryArrange.Core.BatchRouting.ExperimentalRoutingScratch.Rent();
            try
            {
                using var capture=ExperimentalCapture.Rent(_scope.Pages.Length,_request.Items.Length);
                bool accepted=false;
                foreach(var step in TryCrossPageBatch(collect,check,eligible,direct,scratch,capture,v=>accepted=v))yield return step;
                if(accepted){Success=true;yield break;}
                foreach(var step in TryWholeBatch(collect,check,eligible,track,direct,scratch,capture,v=>accepted=v))yield return step;
                if(accepted){Success=true;yield break;}
            }
            finally{scratch.Return();}
        }

        if(_request.IsGroup&&direct.Count<_request.Items.Length)
        {
            // No S/C write is allowed to precede a native-layer search. Reuse
            // the first witness, including its exact poses and stack quotas.
            void ConfirmMixed()
            {
                if(!captions!.Current(_scope))
                    throw new PageRouteGesture.Conflict(0,"tab-name","unchanged","renamed while planning");
                foreach(var tab in tabs)tab.AssertCurrent();
                foreach(var pair in routedTags)
                    if(!InstanceOrderNative.ReadTypeArray(pair.Key).SequenceEqual(pair.Value))
                        throw new PageRouteGesture.Conflict(0,"incoming-categories","unchanged","changed while planning");
            }
            foreach(var step in PlanGroup(collect,check,eligible,track,tabs,direct,work,prepared,
                names:mixedNames?captions!.Names:null,confirm:mixedNames?ConfirmMixed:null))yield return step;
            if(Success)
            {
                if(mixedNames)route.UsedCaptions=captions!.Captions;
                CompleteRouting(route,_request,true);
                yield break;
            }
            if(direct.Count!=_request.Items.Length)
            {
                // Discard *all* provisional S/C/N landings. ReceiveNative below
                // now sees the original order. Its verified receipts and the
                // single remainder transaction share one undo journal.
                direct.Clear();
                reserved.Clear();
            }
            foreach(var pair in direct)
            {
                var item=pair.Landing.Incoming.Item.Item;
                reserved.Add(item);
                if(!routedTags.ContainsKey(item))routedTags.Add(item,InstanceOrderNative.ReadTypeArray(item));
            }
        }

        if(direct.Count!=0)
        {
            // Prediction is advisory only. All physical slot and source state
            // is checked again by the existing atomic commit.
            var original=new Dictionary<GameItem,int?>();

            phase=PageRouteTiming.Start();
            foreach(var step in collect(ReadNativeDestinations()))yield return step;
            route.Timing.Phase("native-prediction",phase);

            var actions=direct.Select(x=>x.Landing).ToArray();
            var pages=actions.Select(x=>x.Page).Distinct().ToArray();
            var snapshots=actions.Select(l=>l.Incoming.Item.Source).Concat(pages.Select(p=>p.Target.Grid))
                .Distinct().Select(g=>new InsertInventorySnapshot(g)).ToArray();

            phase=PageRouteTiming.Start();
            foreach(var snapshot in snapshots)
                foreach(var step in collect(snapshot.Capture(confirm:false)))yield return step;
            route.Timing.Phase("transaction-capture",phase);

            check();

            phase=PageRouteTiming.Start();
            if(captions!=null&&!captions.Current(_scope))
                throw new PageRouteGesture.Conflict(0,"tab-name","unchanged","renamed while planning");
            foreach(var tab in tabs)tab.AssertCurrent();
            foreach(var page in pages)page.AssertCurrent();
            foreach(var action in actions)
            {
                var item=action.Incoming.Item.Item;
                var tags=item.itemTypes;
                var originalTags=routedTags[item];
                if(!(tags as IReadOnlyList<string>??Array.Empty<string>()).SequenceEqual(originalTags))
                    throw new PageRouteGesture.Conflict(action.Page.Target.Tab,"incoming-categories ("+item.uniqueId+")",
                        string.Join("/",originalTags),tags==null?"":string.Join("/",tags));
            }
            route.Timing.Phase("route-revalidation",phase);route.Timing.Slice(phase);
            SmartInsertFeedback.Advance(_request.Feedback,InsertPhase.Commit);

            phase=PageRouteTiming.Start();
            try{Commit(actions,null,snapshots,eligible,routeDirect:true,reuseUndo:actions.Length==_request.Items.Length);}
            finally{route.Timing.Phase("commit",phase);route.Timing.Slice(phase);}
            route.UsedCaptions=captions?.Captions;
            foreach(var group in direct.GroupBy(x=>(x.Landing.Page.Target,x.Layer)))
            {
                route.Received(group.Key.Target.Grid,false);
                route.Timing.Selected.Add($"{group.Key.Layer}:{group.Key.Target.Tab}:direct");

                route.AcceptedUnits+=group.Sum(x=>(long)x.Landing.Units);
                if(group.Key.Layer!='N'&&group.Any(x=>original[x.Landing.Incoming.Item.Item]!=group.Key.Target.Tab))
                    route.ChangedPages.Add((group.Key.Target.Tab,group.Key.Layer));
            }

            IEnumerable<int> ReadNativeDestinations()
            {
                foreach(var (landing,_) in direct)
                {
                    var item=landing.Incoming.Item.Item;
                    var slot=GroupPlacementGuard.Predict(_scope.Owner,item);
                    var grid=slot?.numTransfer>0?slot.targetItem?.parentInventory??slot.inventory:null;
                    int? tab=_scope.Pages.FirstOrDefault(p=>ReferenceEquals(p.Grid,grid))?.Tab;
                    original.Add(item,tab);
                    route.Timing.Native.Add(tab?.ToString()??"-");

                    yield return 0;
                }
            }
        }
        // Keep the original gesture order for native receipts and hand the
        // entire still-unaccepted batch to 3.17.67, once. No content-ranked
        // page ever enters a local or a global solve.
        var pending=_request.Items.Where(i=>!reserved.Contains(i.Item)).ToArray();
        var nativeRequest=_request with{Items=pending,Work=work};
        activate(nativeRequest);
        var remaining=new List<SmartInsertItem>(pending.Length);
        // A verified zero-result native lookup may sort internal lists, but
        // leaves all transfers untouched and doesn't prohibit a safe reread.

        phase=PageRouteTiming.Start();
        foreach(var step in collect(ReceiveNative()))yield return step;
        route.Timing.Phase("native-transfer",phase);

        if(_request.Undo.Invalid||pending.Any(i=>!_request.Undo.MatchesNativeRemainder(i)))
            throw new OperationCanceledException("Native page transfers could not be verified.");
        var fallback=nativeRequest with{Items=remaining.ToArray()};
        activate(fallback);
        if(route.MakeRoom&&remaining.Count!=0)
        {
            var legacy=new ClosedInsertOperation(fallback){_paidRemainder=_paidRemainder};

            phase=PageRouteTiming.Start();
            foreach(var step in legacy.Run(collect,check,eligible,track))yield return step;
            route.Timing.Phase("native-fallback",phase);

            Plan=legacy.Plan;
        }

        if(route.AcceptedUnits>0&&!_request.Undo.SuppressPublication&&!_request.Undo.Invalid&&_request.Undo.Count!=0)
        {
            activate(nativeRequest with{Items=Array.Empty<SmartInsertItem>()});

            phase=PageRouteTiming.Start();
            if(route.DirectAfter is {} after)_request.Undo.SealVerifiedClosed(_scope,after);
            else foreach(var step in collect(_request.Undo.SealClosedSteps(_scope,_request.Undo.Inventories.ToArray())))yield return step;
            route.Timing.Phase("undo-capture",phase);
            route.UndoSealed=true;

        }
        CompleteRouting(route,_request,true);
        Success=route.AcceptedUnits>0;

        IEnumerable<int> ReadIndexes(bool reset=false)
        {
            foreach(var tab in tabs)
                foreach(var step in tab.Read(reset))yield return step;
        }
        bool AlreadyRouted()
        {
            if(direct.Count!=_request.Items.Length)return false;
            foreach(var (landing,layer) in direct)
            {
                if(layer is not ('S' or 'T'))return false;
                var id=landing.Incoming.Item.QueuedIdentifier;
                var target=landing.Page.Target.Grid;
                if(target.childItems.Any(item=>item.identifier==id))continue;
                if(_scope.Pages.Any(p=>!ReferenceEquals(p.Grid,target)&&p.Grid.childItems.Any(item=>item.identifier==id))||
                    direct.Any(x=>x.Landing.Incoming.Item.QueuedIdentifier==id&&!ReferenceEquals(x.Landing.Page.Target.Grid,target)))
                    return false;
            }
            return true;
        }
        IEnumerable<int> PlanDirect(InsertWork ledger,IReadOnlyDictionary<int,NamedTabCatalog.Name>? names)
        {
            var rankedTabs=tabs.Select(t=>(t.Target.Tab,t.Index)).ToArray();
            var geometry=new Dictionary<int,Page>();
            var reservedStacks=names==null&&!_request.IsGroup?null:new Dictionary<GameItem,int>();
            foreach(var group in groups)
            {
                check();
                long directCeiling=ledger.Used+perGroup;
                // An incoming reservation is not a pre-existing resident. If two
                // instances have no category in common, don't let the first create
                // an artificial S on the second one's category decision.
                bool distinct=names!=null&&group.Items.Length>1&&group.Items.Skip(1)
                    .Any(x=>!x.Item.itemTypes.Any(tag=>group.Items[0].Item.itemTypes.Contains(tag)));
                var deferred=distinct?new List<(PageContentIndex Profile,Landing Step)>():null;
                var batches=names==null?new[]{group.Items}:group.Items.Select(i=>new[]{i});
                foreach(var batch in batches)
                {
                    var itemTags=batch.ToDictionary(i=>i.Item,i=>InstanceOrderNative.ReadTypeArray(i.Item));
                    var tags=itemTags.Values.SelectMany(t=>t).Distinct(StringComparer.Ordinal).ToArray();
                    var options=NamedTabPreference.Rank(group.Id,tags,rankedTabs,names,names==null?null:batch[0].Item.spritePath).ToArray();
                    if(options.Length==0)continue;
                    var incoming=batch.Select(i=>new Incoming(i,InventoryTransaction.CaptureInsertGeometryModel(i.Item,i.Id,_request.DefaultOrientation),i.Amount)).ToArray();
                    foreach(var (match,layer) in options)
                    {
                        var tab=byTab[match.Tab];var grid=tab.Target.Grid;
                        if(!incoming.All(i=>grid.MayHaveValidInventorySlot(i.Item.Item)))continue;
                        if(!geometry.TryGetValue(match.Tab,out var page))
                        {
                            geometry.Add(match.Tab,page=new(tab.Target,ledger,_request.Items.Length));
                            foreach(var step in collect(page.ReadRoutingGeometry()))yield return step;
                        }
                        var charge=ledger.For((long)page.W*page.H,page.Residents.Length+incoming.Length,ledger.Limit-directCeiling);
                        Landing[]? chosen=null;
                        foreach(var step in collect(FindDirect(page,incoming,charge,a=>chosen=a,reservedStacks)))yield return step;
                        if(chosen==null)
                        {
                            if(charge.Stopped)break;
                            continue;
                        }
                        foreach(var action in chosen)
                        {
                            var item=action.Incoming.Item.Item;
                            direct.Add((action,layer));reserved.Add(item);routedTags.Add(item,itemTags[item]);
                            if(action.Pose is {} pose)
                            {
                                if(deferred==null)tab.Index.Add(item.identifier,action.Units,pose.Mask.Area,itemTags[item]);
                                else deferred.Add((tab.Index,action));
                            }
                        }
                        break;
                    }
                }
                if(deferred!=null)
                    foreach(var (profile,step) in deferred)
                        if(step.Pose is {} occupied)
                            profile.Add(group.Id,step.Units,occupied.Mask.Area,routedTags[step.Incoming.Item.Item]);
            }
        }
        IEnumerable<int> ReceiveNative()
        {
            for(int k=0;k<pending.Length;k++)
            {
                var source=pending[k];
                int left;long priorUnits=route.AcceptedUnits;
                NativeInsertUndoCapture.Active=nativeRequest;
                using(var probe=new GroupPlacementGuard.Probe(_scope.Owner,source.Item))
                {
                    try{left=GraphUtils.TryAcceptAll(_scope.Owner,source.Item,source.Amount);}
                    finally
                    {
                        NativeInsertUndoCapture.Active=null;
                        if(probe.Skipped)
                        {
                            probe.Late("native");route.Posted=true;SmartInsertFeedback.Cancel(_request.Feedback);
                        }
                    }
                    if(probe.Skipped)yield break;
                }
                if(route.NativeTransferFailed)throw new InvalidOperationException("Native page transfer failed after selection.");
                if(source.Amount-left!=route.AcceptedUnits-priorUnits)
                {
                    route.RollbackUnsafe=true;
                    throw new OperationCanceledException("Native page transfer has an unverified receipt.");
                }
                if(left!=source.Amount||_request.Undo.Invalid)route.NativeChanged=true;
                if(left>0&&ReferenceEquals(source.Item.parentInventory,source.Source)&&source.Item.unitCount>0)
                    remaining.Add(source with{Amount=left,ObservedCount=source.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(source.Item.modifiedShape)});
                if(_request.Undo.Invalid||!_request.Undo.MatchesNativeRemainder(source))
                    throw new OperationCanceledException("Native page transfer could not be verified.");
                activate(nativeRequest with{Items=remaining.Concat(pending.Skip(k+1)).ToArray()});
                yield return 0;
            }
        }
    }

    // Experimental witnesses can make room, but must not demote an arrival
    // that already has a verified direct landing under the user's name policy.
    private static bool KeepsNameTier(NamedTabCaptions.Snapshot? captions,GameItem item,IReadOnlyList<string> tags,
        ClosedInsertScope.Page original,ClosedInsertScope.Page proposed)
    {
        if(captions==null||original.Tab==proposed.Tab)return true;
        var id=item.identifier;
        var from=NamedTabPreference.Tier(captions.Names[original.Tab],id,tags,original.Grid.childItems.Any(x=>x.identifier==id),item.spritePath);
        var to=NamedTabPreference.Tier(captions.Names[proposed.Tab],id,tags,proposed.Grid.childItems.Any(x=>x.identifier==id),item.spritePath);
        return to>=from;
    }

    private static IEnumerable<int> FindDirect(Page page,Incoming[] items,InsertWork.Page charge,Action<Landing[]?> done,
        Dictionary<GameItem,int>? priorStackReservations=null)
    {
        var slots=new List<Landing>(items.Length);
        var stackReservations=new Dictionary<GameItem,int>();
        bool accepted=false;
        try
        {
            foreach(var item in items)
            {
                if(!charge.Try(InsertWork.Stage.PagePrelude,1))yield break;
                Landing? landing=null;
                foreach(var receiver in page.ByType.GetValueOrDefault(item.Item.Item.identifier)??Array.Empty<GameItem>())
                {
                    if(!charge.Try(InsertWork.Stage.LandingProbe))yield break;
                    if(!RepackProtection.Holds(receiver)&&receiver.MayStack(item.Item.Item)&&receiver.GetStackSlot(item.Item.Item) is {} slot&&
                        ReferenceEquals(slot.targetItem,receiver)&&slot.numTransfer-(priorStackReservations?.GetValueOrDefault(receiver)??0)-stackReservations.GetValueOrDefault(receiver)>=item.Units)
                    {
                        stackReservations[receiver]=stackReservations.GetValueOrDefault(receiver)+item.Units;
                        landing=new(page,item,item.Units,null,receiver);break;
                    }
                    yield return 0;
                }
                if(landing==null)
                {
                    foreach(var probe in DirectSlotProbes(page,item,item.Units,charge))
                    {
                        if(probe!=null){landing=new(page,item,item.Units,probe,null);break;}
                        yield return 0;
                    }
                }
                if(landing==null)yield break;
                slots.Add(landing);
                if(landing.Pose is {} pose)
                    foreach(var c in pose.Mask.Cells)page.Free[pose.X+c.X,pose.Y+c.Y]=false;
                yield return 0;
            }
            if(priorStackReservations!=null)
                foreach(var reservation in stackReservations)
                    priorStackReservations[reservation.Key]=priorStackReservations.GetValueOrDefault(reservation.Key)+reservation.Value;
            accepted=true;done(slots.ToArray());
        }
        finally
        {
            if(!accepted)
                foreach(var slot in slots)
                    if(slot.Pose is {} pose)
                        foreach(var c in pose.Mask.Cells)page.Free[pose.X+c.X,pose.Y+c.Y]=true;
        }
    }

    // Use the same order, native checks and work tariffs as 3.17.67's
    // geometric direct path. Only the routed lookups can yield mid-page.
    private static IEnumerable<Placement?> DirectSlotProbes(Page page,Incoming i,int left,InsertWork.Page charge)
    {
        var target=page.Target.Grid;
        foreach(var o in i.Model.Orientations)
            for(int y=0;y+o.Mask.Height<=page.H;y++)for(int x=0;x+o.Mask.Width<=page.W;x++)
            {
                if(!charge.Try(InsertWork.Stage.LandingProbe,o.Mask.Area))yield break;
                if(o.Mask.Cells.All(c=>page.Free[x+c.X,y+c.Y]))
                {
                    if(!charge.Try(InsertWork.Stage.PagePrelude,o.Mask.Area))yield break;
                    var p=new Placement(i.Item.Id,x,y,o.GameOrientation,o.Mask,i.Model.PrimaryCategory,o.Rotated);
                    var native=InventoryTransaction.InsertTarget(i.Item.Item,p,target);
                    var slot=target.TryInventorySlot(i.Item.Item,left,native,i.Item.Item.modifiedState);
                    if(slot!=null&&slot.targetItem==null&&slot.numTransfer>=left){yield return p;yield break;}
                }
                yield return null;
            }
    }

    internal static void CompleteRouting(PageRouteGesture route,SmartInsertRequest request,bool completed)
    {
        if(route.Posted)return;route.Posted=true;
        if(route.AcceptedUnits>0)
        {
            // Undo publication is independent of already committed receipts.
            // Even if it fails, each physical receiving grid still gets queued.
            InsertUndo? routedUndo=null;
            if(!request.Undo.SuppressPublication&&!request.Undo.Invalid&&request.Undo.Count!=0)
            {
                try
                {
                    if(!route.UndoSealed)request.Undo.SealClosed(request.ClosedScope!,request.Undo.Inventories.ToArray());
                    ArrangeUndo.RememberInsertion(request.Undo,throwOnFailure:true);
                    routedUndo=request.Undo;
                }
                catch(Exception ex){SortErrorRecord.External("storage-routing-undo",ex,true);}
            }
            foreach(var receipt in route.Receiving)
            {
                if(receipt.Value)PostInsertArrange.RoomMakingQueued(receipt.Key);
                else PostInsertArrange.RoutedReceipt(receipt.Key,request.Lifecycle,routedUndo,request.Undo.SuppressPublication);
            }
            if(request.Undo.SuppressPublication)
            {
                SmartInsertFeedback.OutputReceipt(route.AcceptedUnits,request.Feedback?.RequestedUnits??route.Request.Items.Sum(x=>(long)x.Amount));
                return;
            }
            if(!completed)return;
            if(route.CrossPageChanges is {Length:>0} moves)
            {
                SmartInsertFeedback.CrossPageSuccess(request.Feedback,moves);
                return;
            }
            if(route.ChangedPages.Count==0){SmartInsertFeedback.Cancel(request.Feedback);return;}
            route.Timing.Prompt=request.Feedback!=null&&SettingsRuntime.ShowSmartInsertStatus&&SmartInsertFeedback.Visible(request.Feedback)?"routed":"none";
            if(route.UsedCaptions is {} captions)
            {
                SmartInsertFeedback.NamedRoutedSuccess(request.Feedback,route.ChangedPages,captions,route.AcceptedUnits<route.Request.Items.Sum(x=>(long)x.Amount));
                return;
            }
            var tabs=string.Join("/",route.ChangedPages.Select(x=>x.Tab).Distinct().OrderBy(x=>x));
            char layer=route.ChangedPages.Select(p=>p.Layer).Distinct().Count()==1?route.ChangedPages[0].Layer:'N';
            SmartInsertFeedback.RoutedSuccess(request.Feedback,tabs,layer,route.AcceptedUnits<route.Request.Items.Sum(x=>(long)x.Amount));

            return;
        }
        if(!completed)return;
        SmartInsertFeedback.Cancel(request.Feedback);
        route.Timing.Prompt="native-failure";
        if(!FacilityDropNotice.For(route.Request.Items[0].Item,request.ClosedScope!.Owner).ShowFailure())
            SmartInsertFeedback.NativeFacilityFailure(GameLanguage.Chinese?"放不下：没有通过原版检查的可用位置。":
                GameLanguage.Russian?"Нет свободного места, которое допускает игра.":"No valid placement passed the game's checks.");

    }
}