using System.Threading.Tasks;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    // Capture only direct children. Item properties are reread for every
    // operation and never stored in an ItemId catalogue.
    private sealed class ContentTab
    {
        internal readonly ClosedInsertScope.Page Target;
        internal PageContentIndex Index {get;private set;}=new();
        private readonly List<(GameItem Item,string Id,int Units,int Area,string[] Tags)> _items=new();
        internal ContentTab(ClosedInsertScope.Page target)=>Target=target;
        internal IEnumerable<int> Read()
        {
            _items.Clear();Index=new();
            var grid=Target.Grid;
            foreach(var i in grid.childItems)
            {
                if(!ReferenceEquals(i.parentInventory,grid))throw new OperationCanceledException("Storage membership changed.");
                int area=Area(i);var tags=InstanceOrderNative.ReadTypeArray(i);
                Index.Add(i.identifier,i.unitCount,area,tags);
                _items.Add((i,i.identifier,i.unitCount,area,tags));
                yield return 0;
            }
        }
        internal void AssertCurrent()
        {
            var grid=Target.Grid;
            var residents=grid.childItems;
            if(residents.Count!=_items.Count)throw new OperationCanceledException("Storage content changed.");
            for(int i=0;i<_items.Count;i++)
            {
                var old=_items[i];var now=residents[i];
                var tags=now.itemTypes;
                if(!ReferenceEquals(old.Item,now)||!ReferenceEquals(now.parentInventory,grid)||old.Id!=now.identifier||old.Units!=now.unitCount||
                    old.Area!=Area(now)||old.Tags.Length!=(tags?.Count??0))
                    throw new OperationCanceledException("Storage content changed.");
                for(int t=0;t<old.Tags.Length;t++)
                    if(old.Tags[t]!=tags![t])throw new OperationCanceledException("Storage categories changed.");
            }
        }
    }

    private static int Area(GameItem item)=>item.GetModifiedItemSize();

    // S/C may only reserve vacant native slots or complete stack merges. The
    // fixed per-group entitlement cannot be consumed by an earlier group.
    private const int ContentDirectLookupMs=25;

    internal IEnumerable<int> RunByContents(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Func<bool> eligible,
        Action<Task<InsertPlan>?> track,Action<SmartInsertRequest> activate)
    {
        var route=_request.ContentRoute!;
        var tabs=_scope.NativeOrder.Select(p=>new ContentTab(p)).ToArray();
        var byTab=tabs.ToDictionary(p=>p.Target.Tab);
        var groups=_request.Items.GroupBy(x=>x.Item.identifier,StringComparer.Ordinal)
            .Select(g=>(Id:g.Key,Area:g.Sum(x=>(long)Area(x.Item)),Items:g.OrderBy(x=>x.Item.uniqueId).ThenBy(x=>x.QueuedGeometry,StringComparer.Ordinal).ToArray()))
            .OrderByDescending(g=>g.Area).ThenBy(g=>g.Id,StringComparer.Ordinal).ToArray();
        route.Timing.GroupCount=groups.Length;
        _request.Work.ExtendTo(InsertBudgetTable.MinimumEquivalentMs);
        long perGroup=ContentDirectLookupMs*1_000_000L/groups.Length;
        long start=PageRouteTiming.Start();
        foreach(var step in collect(ReadIndexes()))yield return step;
        route.Timing.Phase("index",start);
        var geometry=new Dictionary<int,Page>();
        var direct=new List<(Landing Landing,char Layer)>();
        var reserved=new HashSet<GameItem>();
        start=PageRouteTiming.Start();
        foreach(var group in groups)
        {
            check();
            long directCeiling=_request.Work.Used+perGroup;
            var tags=group.Items.SelectMany(i=>InstanceOrderNative.ReadTypeArray(i.Item)).Distinct(StringComparer.Ordinal).OrderBy(t=>t,StringComparer.Ordinal).ToArray();
            var (same,similar)=PageContentIndex.Rank(group.Id,tags,tabs.Select(t=>(t.Target.Tab,t.Index)).ToArray());
            if(same.Length==0&&similar.Length==0)continue;
            var items=group.Items.Select(i=>new Incoming(i,InventoryTransaction.CaptureInsertGeometryModel(i.Item,i.Id,_request.DefaultOrientation),i.Amount)).ToArray();
            foreach(var (match,layer) in same.Select(x=>(x,'S')).Concat(similar.Select(x=>(x,'C'))))
            {
                var tab=byTab[match.Tab];var grid=tab.Target.Grid;
                if(!items.All(i=>grid.MayHaveValidInventorySlot(i.Item.Item)))continue;
                if(!geometry.TryGetValue(match.Tab,out var page))
                    geometry.Add(match.Tab,page=new(tab.Target,_request.KeepContainers,_request.Work,_request.Items.Length));
                var charge=_request.Work.For((long)page.W*page.H,page.Residents.Length+items.Length,_request.Work.Limit-directCeiling);
                Landing[]? chosen=null;
                foreach(var step in collect(FindDirect(page,items,charge,a=>chosen=a)))yield return step;
                if(chosen==null)
                {
                    if(charge.Stopped)break;
                    continue;
                }
                foreach(var action in chosen)
                {
                    var item=action.Incoming.Item.Item;
                    direct.Add((action,layer));reserved.Add(item);
                    if(action.Pose is {} pose)
                        tab.Index.Add(item.identifier,action.Units,pose.Mask.Area,InstanceOrderNative.ReadTypeArray(item));
                }
                break;
            }
        }
        route.Timing.Phase("content-direct",start);
        route.DirectWorkNs=_request.Work.Used;

        if(direct.Count!=0)
        {
            // Prediction is advisory only. All physical slot and source state
            // is checked again by the existing atomic commit.
            var original=new Dictionary<GameItem,int?>();
            start=PageRouteTiming.Start();
            foreach(var step in collect(ReadNativeDestinations()))yield return step;
            route.Timing.Phase("native-prediction",start);
            var actions=direct.Select(x=>x.Landing).ToArray();
            var pages=actions.Select(x=>x.Page).Distinct().ToArray();
            var snapshots=actions.Select(l=>l.Incoming.Item.Source).Concat(pages.Select(p=>p.Target.Grid))
                .Distinct().Select(g=>new InsertInventorySnapshot(g)).ToArray();
            start=PageRouteTiming.Start();
            foreach(var snapshot in snapshots)
                foreach(var step in collect(snapshot.Capture()))yield return step;
            route.Timing.Phase("transaction-capture",start);
            check();
            foreach(var tab in tabs)tab.AssertCurrent();
            foreach(var page in pages)page.AssertCurrent();
            SmartInsertFeedback.Advance(_request.Feedback,InsertPhase.Commit);
            start=PageRouteTiming.Start();
            Commit(actions,null,snapshots,eligible);
            route.Timing.Phase("commit",start);route.Timing.Slice(start);
            foreach(var group in direct.GroupBy(x=>(x.Landing.Page.Target,x.Layer)))
            {
                route.Received(group.Key.Target.Grid,false);
                route.Timing.Selected.Add(group.Key.Layer+":"+group.Key.Target.Tab+":direct");
                route.AcceptedUnits+=group.Sum(x=>(long)x.Landing.Units);
                if(group.Any(x=>original[x.Landing.Incoming.Item.Item]!=group.Key.Target.Tab))
                    route.ChangedPages.Add((group.Key.Target.Tab,group.Key.Layer));
            }

            IEnumerable<int> ReadNativeDestinations()
            {
                foreach(var (landing,_) in direct)
                {
                    var item=landing.Incoming.Item.Item;
                    var slot=_scope.Owner.TryFindOneValidInventorySlot(item);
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
        var nativeRequest=_request with{Items=pending};
        activate(nativeRequest);
        var remaining=new List<SmartInsertItem>(pending.Length);
        start=PageRouteTiming.Start();
        foreach(var step in collect(ReceiveNative()))yield return step;
        route.Timing.Phase("native",start);
        if(_request.Undo.Invalid||pending.Any(i=>!_request.Undo.MatchesNativeRemainder(i)))
            throw new OperationCanceledException("Native page transfers could not be verified.");
        var fallback=_request with{Items=remaining.ToArray()};
        activate(fallback);
        if(route.MakeRoom&&remaining.Count!=0)
        {
            var legacy=new ClosedInsertOperation(fallback);
            start=PageRouteTiming.Start();
            foreach(var step in legacy.Run(collect,check,eligible,track))yield return step;
            route.Timing.Phase("native-fallback",start);
            Plan=legacy.Plan;
        }

        if(route.AcceptedUnits>0&&!_request.Undo.Invalid&&_request.Undo.Count!=0)
        {
            activate(_request with{Items=Array.Empty<SmartInsertItem>()});
            start=PageRouteTiming.Start();
            foreach(var step in collect(_request.Undo.SealClosedSteps(_scope,_request.Undo.Inventories.ToArray())))yield return step;
            route.UndoSealed=true;
            route.Timing.Phase("undo-capture",start);
        }
        CompleteRouting(route,_request,true);
        Success=route.AcceptedUnits>0;

        IEnumerable<int> ReadIndexes()
        {
            foreach(var tab in tabs)
                foreach(var step in tab.Read())yield return step;
        }
        IEnumerable<int> ReceiveNative()
        {
            for(int k=0;k<pending.Length;k++)
            {
                var source=pending[k];
                int left;
                NativeInsertUndoCapture.Active=nativeRequest;
                try{left=GraphUtils.TryAcceptAll(_scope.Owner,source.Item,source.Amount);}
                finally{NativeInsertUndoCapture.Active=null;}
                if(left>0&&ReferenceEquals(source.Item.parentInventory,source.Source)&&source.Item.unitCount>0)
                    remaining.Add(source with{Amount=left,ObservedCount=source.Item.unitCount,QueuedGeometry=UndoInventory.Geometry(source.Item.modifiedShape)});
                if(_request.Undo.Invalid||!_request.Undo.MatchesNativeRemainder(source))
                    throw new OperationCanceledException("Native page transfer could not be verified.");
                activate(nativeRequest with{Items=remaining.Concat(pending.Skip(k+1)).ToArray()});
                yield return 0;
            }
        }
    }

    private static IEnumerable<int> FindDirect(Page page,Incoming[] items,InsertWork.Page charge,Action<Landing[]?> done)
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
                    if(receiver.MayStack(item.Item.Item)&&receiver.GetStackSlot(item.Item.Item) is {} slot&&
                        ReferenceEquals(slot.targetItem,receiver)&&slot.numTransfer-stackReservations.GetValueOrDefault(receiver)>=item.Units)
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
            if(!request.Undo.Invalid&&request.Undo.Count!=0)
            {
                if(!route.UndoSealed)request.Undo.SealClosed(request.ClosedScope!,request.Undo.Inventories.ToArray());
                ArrangeUndo.RememberInsertion(request.Undo,throwOnFailure:true);
            }
            foreach(var receipt in route.Receiving)
            {
                if(receipt.Value)PostInsertArrange.RoomMakingQueued(receipt.Key);
                else PostInsertArrange.RoutedReceipt(receipt.Key,request.Lifecycle);
            }
            if(!completed)return;
            if(route.ChangedPages.Count==0){SmartInsertFeedback.Cancel(request.Feedback);return;}
            var tabs=string.Join("/",route.ChangedPages.Select(x=>x.Tab).Distinct().OrderBy(x=>x));
            char layer=route.ChangedPages.Select(p=>p.Layer).Distinct().Count()==1?route.ChangedPages[0].Layer:'N';
            SmartInsertFeedback.RoutedSuccess(request.Feedback,tabs,layer,route.AcceptedUnits<route.Request.Items.Sum(x=>(long)x.Amount));
            route.Timing.Prompt=SettingsRuntime.ShowSmartInsertStatus?"routed":"none";
            return;
        }
        if(!completed)return;
        SmartInsertFeedback.Cancel(request.Feedback);
        if(FacilityDropNotice.For(route.Request.Items[0].Item,request.ClosedScope!.Owner).ShowFailure())
            route.Timing.Prompt="native-failure";
    }
}