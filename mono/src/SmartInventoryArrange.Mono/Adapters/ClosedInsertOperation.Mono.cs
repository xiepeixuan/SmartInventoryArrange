using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;
namespace SmartInventoryArrange;

internal static class ClosedInsertDrop
{
    private static readonly System.Reflection.MethodInfo? FindTab=AccessTools.Method(typeof(MachineryTabs),"FindDropInventoryAt",
        new[]{typeof(Vector2),typeof(TreeNodeRender),typeof(PixelElement)});
    // Same argument/branch order as the native EndDrag/EndGroupDrag. No tab
    // history. If the helper is absent, only explicit storage icons can qualify.
    internal static SmartInsertRequest? Resolve(GameItem? owner,GameItemElement? dragged,IReadOnlyList<(GameItem Item,int Amount)> requests,FacilityDropNotice? facilityNotice=null)
    {
        if(!StartupCompatibility.Available(CompatFeature.Undo)||requests.Count==0||requests.Count>256)return null;
        GameGridInventory? exact=null;
        if(owner==null)
        {
            if(FindTab==null)return null;
            exact=FindTab.Invoke(null,new object?[]{(Vector2)Input.mousePosition,dragged?.fakeBackground,(dragged as object) as PixelElement}) as GameGridInventory;
            owner=exact?.GetParentItem();
        }
        else if(requests.Any(r=>ReferenceEquals(r.Item,owner)||r.Item.identifier==owner.identifier&&owner.MayStack(r.Item)))return null;
        bool facility=exact==null&&owner!=null&&ClosedInsertScope.IsFacilityCandidate(owner);
        if(facility&&(!StartupCompatibility.Available(CompatFeature.FacilityDrop)||requests.Any(r=>
            r.Item.slotPriorityFunc!=null||r.Item.MayTarget(owner!))||
            !requests.Any(r=>owner!.MayHaveValidInventorySlot(r.Item))))return null;
        if(owner==null||ClosedInsertScope.Capture(owner,exact,facility) is not {} scope||
            SmartInsertController.Capture(scope.NativeOrder[0].Grid,requests,scope) is not {} request)return null;
        return facility?request with{FacilityNotice=facilityNotice??FacilityDropNotice.For(request.Items[0].Item,owner)}:request;
    }
}

internal sealed partial class ClosedInsertOperation
{
    private sealed class Page
    {
        internal readonly ClosedInsertScope.Page Target;
        internal readonly GameItem[] Residents;
        internal readonly Dictionary<string,GameItem[]> ByType;
        internal readonly InsertWork.Page Prelude;
        internal readonly string Signature,FailureInputs;
        internal readonly bool[,] Free,CanMove;
        internal readonly int X,Y,W,H,Usable;
        private readonly Dictionary<GameItem,string>? _routingPoses;
        internal InventoryTransaction.LightInsertPage? Light;
        internal readonly List<Landing> Direct=new();
        internal Page(ClosedInsertScope.Page page,bool keep,InsertWork work,int incoming)
        {
            Target=page;
            var grid=page.Grid;var shape=grid.inventoryShape;
            X=shape.minX;Y=shape.minY;W=shape.width;H=shape.height;
            Residents=grid.childItems.ToArray();
            ByType=Residents.GroupBy(x=>x.identifier,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
            Prelude=work.For((long)W*H,Residents.Length+incoming);
            Free=new bool[W,H];CanMove=new bool[W,H];
            for(int y=0;y<H;y++)for(int x=0;x<W;x++)Free[x,y]=CanMove[x,y]=shape.Get(x+X,y+Y)==0;
            Usable=InsertBudgetTable.Usable(Free);
            var cacheInputs=new InsertFailureFingerprint();
            foreach(var item in Residents)
            {
                var pose=item.modifiedShape;
                bool stays=Stays(item,keep);
                AddFailureInput(cacheInputs,item,stays);
                int xx=pose.minX-X,yy=pose.minY-Y,w=pose.globalWidth,h=pose.globalHeight;
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                {
                    if(pose.Get(x+xx+X,y+yy+Y)==0)continue;
                    if(x+xx<0||y+yy<0||x+xx>=W||y+yy>=H||!Free[x+xx,y+yy])
                        throw new InvalidOperationException("Invalid native occupancy during closed-page filtering.");
                    Free[x+xx,y+yy]=false;
                    if(stays)CanMove[x+xx,y+yy]=false;
                }
            }
            Signature=Fingerprint();FailureInputs=cacheInputs.Finish();
        }
        // The S/C phase cannot move residents. It only needs geometry and
        // type buckets, not immovability, full solver or failure-memo inputs.
        internal Page(ClosedInsertScope.Page page,InsertWork work,int incoming,bool[,]? rentedFree=null)
        {
            Target=page;
            var shape=page.Grid.inventoryShape;
            X=shape.minX;Y=shape.minY;W=shape.width;H=shape.height;
            Signature=UndoInventory.Geometry(shape);FailureInputs="";
            Residents=page.Grid.childItems.ToArray();
            ByType=Residents.GroupBy(x=>x.identifier,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            Prelude=work.For((long)W*H,Residents.Length+incoming);
            Free=rentedFree??new bool[W,H];CanMove=Free;
            for(int y=0;y<H;y++)for(int x=0;x<W;x++)Free[x,y]=shape.Get(x+X,y+Y)==0;
            Usable=InsertBudgetTable.Usable(Free);
            _routingPoses=new(Residents.Length);
        }
        internal IEnumerable<int> ReadRoutingGeometry()
        {
            foreach(var item in Residents)
            {
                var pose=item.modifiedShape;
                var geometry=UndoInventory.Geometry(pose);
                _routingPoses!.Add(item,geometry);
                int xx=pose.minX-X,yy=pose.minY-Y,w=pose.globalWidth,h=pose.globalHeight;
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                {
                    if(pose.Get(x+xx+X,y+yy+Y)==0)continue;
                    if(x+xx<0||y+yy<0||x+xx>=W||y+yy>=H||!Free[x+xx,y+yy])
                        throw new PageRouteGesture.Conflict(Target.Tab,"occupancy","non-overlapping native geometry",geometry);
                    Free[x+xx,y+yy]=false;
                }
                yield return 0;
            }
        }
        private string Fingerprint()
        {
            var grid=Target.Grid;
            // No item names, traits or scores in the cheap preflight; content
            // checking of native callbacks is done by the transaction journal.
            return UndoInventory.Geometry(grid.inventoryShape)+"|"+string.Join("|",grid.childItems.Select(i=>
                $"{NativeIdentity.Of(i)}:{i.unitCount}:{UndoInventory.Geometry(i.modifiedShape)}"));
        }
        private static bool Stays(GameItem item,bool keep)=>NativeRules.IsAnchored(item)||RepackProtection.Holds(item)||!item.MayRemove()||keep&&FixedRules.PreserveGeometry(item);
        private static void AddFailureInput(InsertFailureFingerprint content,GameItem item,bool stays)
        {
            content.Add(NativeIdentity.Of(item).ToInt64());content.Add(stays);
            content.AddStrings(InstanceOrderNative.ReadTypeArray(item));
        }
        internal string FailureGeometry(bool keep)
        {
            var context=new InsertFailureFingerprint();
            foreach(var item in Target.Grid.childItems)AddFailureInput(context,item,Stays(item,keep));
            return context.Finish();
        }
        internal void AssertCurrent()
        {
            if(_routingPoses==null)
            {
                if(Fingerprint()!=Signature)throw new OperationCanceledException("Closed-page fingerprint changed before commit.");
                Light?.AssertCurrent();return;
            }
            var grid=Target.Grid;
            string now=UndoInventory.Geometry(grid.inventoryShape);
            if(now!=Signature)throw new PageRouteGesture.Conflict(Target.Tab,"grid-geometry",Signature,now);
            var members=grid.childItems;
            if(members.Count!=_routingPoses.Count)throw new PageRouteGesture.Conflict(Target.Tab,"geometry-membership-count",_routingPoses.Count,members.Count);
            foreach(var item in members)
            {
                var pose=UndoInventory.Geometry(item.modifiedShape);
                if(!_routingPoses.TryGetValue(item,out var before)||pose!=before)
                    throw new PageRouteGesture.Conflict(Target.Tab,"pose ("+item.uniqueId+")",before??"not a resident",pose);
            }
        }
    }
    private sealed record Incoming(SmartInsertItem Item,LayoutItem Model,int Units);
    private sealed record Landing(Page Page,Incoming Incoming,int Units,Placement? Pose,GameItem? Receiver);
    private sealed record Choice(Page Page,InsertPlan Plan,Incoming[] Accepted,int Rank,InventoryTransaction? Full,string? ExpandedKey=null)
    {
        internal int Units=>Accepted.Sum(i=>i.Units);
        internal int ActualMoved
        {
            get
            {
                var byId=Plan.Placements.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
                return Page.Light!.Originals.Count(o=>byId.TryGetValue(o.StableId,out var p)&&
                    (p.X!=o.X||p.Y!=o.Y||p.GameOrientation!=o.GameOrientation||p.Mask.Signature!=o.Mask.Signature));
            }
        }
    }
    private readonly SmartInsertRequest _request;
    private readonly ClosedInsertScope _scope;
    internal bool Success {get;private set;}
    internal InsertPlan? Plan {get;private set;}
    internal ClosedInsertOperation(SmartInsertRequest request)
    {_request=request;_scope=request.ClosedScope!;}

    internal IEnumerable<int> Run(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Func<bool> eligible,
        Action<Task<InsertPlan>?> track)
    {
        check();
        // Selection depends on the first eligible reflow page. Charge
        // discovery against the guaranteed floor, then extend the SAME ledger.
        // Reserve the same 3.17.67 discovery window after the throttled S/C
        // direct phase. The eventual total cap is still the published row.
        int paidDirect=(int)(((_request.ContentRoute?.DirectWorkNs??0)+999_999L)/1_000_000L);
        if(_request.Work.Limit<(InsertBudgetTable.MinimumEquivalentMs+paidDirect)*1_000_000L)
            _request.Work.ExtendTo(InsertBudgetTable.MinimumEquivalentMs+paidDirect);
        var profile=_request.ContentRoute?.Timing;
        long phase=profile==null?0:PageRouteTiming.Start();
        var incoming=_request.Items.Select(i=>new Incoming(i,InventoryTransaction.CaptureInsertGeometryModel(i.Item,i.Id,_request.DefaultOrientation),i.Amount)).ToList();
        var pageList=new List<Page>();
        // Filter reads occupancy/bounds/movability only. It avoids building a
        // solver model for tabs that won't be searched.
        foreach(var tab in _scope.NativeOrder)
        {
            if(_scope.Owns(tab.Grid))pageList.Add(new Page(tab,_request.KeepContainers,_request.Work,incoming.Count));
        }
        var pages=pageList.ToArray();
        var remaining=new List<Incoming>(incoming);
        if(_reservedFirst!=null)
            foreach(var first in _reservedFirst)
            {
                var page=pages.FirstOrDefault(p=>p.Target.Tab==first.Page.Target.Tab);
                if(page==null)yield break;
                if(first.Pose is {} pose)
                    foreach(var c in pose.Mask.Cells)
                    {
                        if(!page.Free[pose.X+c.X,pose.Y+c.Y])yield break;
                        page.Free[pose.X+c.X,pose.Y+c.Y]=false;
                    }
                var native=first.Incoming.Item.Item;
                var key=first.Incoming.Item.Id;
                // Match the stable resident order used by 81 after native N.
                // Keep a disambiguated arrival ID for zero/duplicate identities.
                if(first.Pose!=null&&native.uniqueId!=0&&
                    !page.Residents.Any(x=>x.uniqueId==native.uniqueId&&x.identifier==native.identifier)&&
                    _reservedFirst.Count(x=>x.Incoming.Item.Item.uniqueId==native.uniqueId&&x.Incoming.Item.Item.identifier==native.identifier)==1)
                    key=InstanceIdentity.From(native.identifier,native.uniqueId,0,1);
                var source=first.Incoming.Item with{Id=key};
                var shadow=first.Incoming with{Item=source,Model=InventoryTransaction.CaptureInsertGeometryModel(native,key,_request.DefaultOrientation)};
                page.Direct.Add(first with{Page=page,Incoming=shadow,Pose=first.Pose==null?null:first.Pose with{StableId=key}});
                remaining.RemoveAll(i=>ReferenceEquals(i.Item.Item,first.Incoming.Item.Item));
            }
        if(!_scope.Specified)
        {
            var reservedStack=new Dictionary<GameItem,int>();
            if(_reservedFirst!=null)
                foreach(var first in _reservedFirst)
                    if(first.Receiver is {} rec)reservedStack[rec]=reservedStack.GetValueOrDefault(rec)+first.Units;
            foreach(var page in pages)
            {
                check();
                foreach(var i in remaining.ToArray())
                {
                    var grid=page.Target.Grid;
                    if(!page.Prelude.Try(InsertWork.Stage.PagePrelude,1))break;
                    if(!grid.MayHaveValidInventorySlot(i.Item.Item))continue;
                    int left=i.Units;
                    foreach(var receiver in page.ByType.GetValueOrDefault(i.Item.Item.identifier)??Array.Empty<GameItem>())
                    {
                        if(left==0||!page.Prelude.Try(InsertWork.Stage.LandingProbe))break;
                        if(RepackProtection.Holds(receiver)||!receiver.MayStack(i.Item.Item))continue;
                        var slot=receiver.GetStackSlot(i.Item.Item);
                        if(slot==null||!ReferenceEquals(slot.targetItem,receiver))continue;
                        int bound=Math.Min(left,Math.Max(0,slot.numTransfer-reservedStack.GetValueOrDefault(receiver)));
                        if(bound==0)continue;
                        reservedStack[receiver]=reservedStack.GetValueOrDefault(receiver)+bound;
                        page.Direct.Add(new(page,i,bound,null,receiver));left-=bound;
                    }
                    if(left>0&&TryDirect(page,i,left) is {} at)
                    {page.Direct.Add(new(page,i,left,at,null));foreach(var c in at.Mask.Cells)page.Free[at.X+c.X,at.Y+c.Y]=false;left=0;}
                    int atIndex=remaining.IndexOf(i);
                    if(left==0)remaining.RemoveAt(atIndex);
                    else if(left!=i.Units)remaining[atIndex]=i with{Units=left};
                }
            }
        }
        // This dry run is useful only if one page can take the entire suffix.
        // Do not spend the remainder's search budget proving an area deficit.
        if(_reservedFirst!=null&&remaining.Count>0)
        {
            long need=remaining.Sum(i=>(long)i.Model.Orientations.Min(o=>o.Mask.Area));
            if(!pages.Any(p=>p.Free.Cast<bool>().LongCount(free=>free)>=need))yield break;
        }
        var rankable=new List<(Page Page,Incoming[] Items,int Same)>();
        if(remaining.Count>0)foreach(var page in pages)
        {
            check();
            if(!page.Prelude.Try(InsertWork.Stage.PagePrelude,remaining.Count+page.Residents.Length))continue;
            var compatible=remaining.Where(i=>page.Target.Grid.MayHaveValidInventorySlot(i.Item.Item)).ToArray();
            if(compatible.Length==0||!InventorySortHelper.CanSort(page.Target.Grid)||
                !compatible.Any(i=>i.Model.Orientations.Any(o=>AnyFit(page.CanMove,o.Mask,page.Prelude))))continue;
            // A speculative reflow has one destination. Don't spend the real
            // remainder's search on pages which can only receive a subset.
            if(_confirmMixedReservation!=null&&(compatible.Length!=remaining.Count||
                page.Free.Cast<bool>().LongCount(cell=>cell)<remaining.Sum(i=>(long)i.Model.Orientations.Min(o=>o.Mask.Area))||
                !compatible.All(i=>i.Model.Orientations.Any(o=>AnyFit(page.CanMove,o.Mask,page.Prelude)))))continue;
            var ids=compatible.Select(i=>i.Model.ItemId).ToHashSet(StringComparer.Ordinal);
            rankable.Add((page,compatible,page.Residents.Count(item=>ids.Contains(item.identifier))));
        }
        var ranked=rankable.OrderByDescending(p=>p.Same).Select(p=>(p.Page,p.Items)).ToArray();
        FinishPhase("fallback-filter-and-direct",phase,main:true);
        int usable=ranked.Length>0?ranked[0].Page.Usable:pages.FirstOrDefault()?.Usable??0;
        var rule=_request.SelectBudget(usable,_scope.NativeOrder.Length);
        // Facility B uses the same tier/work pool, but at most five local pages
        // and one full reflow. Do not alter the established A/B runtime table.
        if(_scope.Facility)rule=rule with{LocalPages=ClosedInsertSelection.LocalPages,Extra=false};

        string? failureRoute=null;
        InsertFailureKey? failureKey=null;
        Func<bool>? confirmFailureContent=null;
        void MemoContent(InsertFailureKey? key,Func<bool>? confirm){failureKey=key;confirmFailureContent=confirm;}
        var linkedGrids=pages.Select(p=>p.Target.Grid).Concat(incoming.Select(i=>i.Item.Source));
        long prelude=_request.Work.Used;
        bool memoizable=pages.Length==_scope.NativeOrder.Length&&pages.All(p=>p.Direct.Count==0)&&InsertFailureMemo.Applicable(_request);
        string MakeFailureRoute()
        {
            var filter=ranked.ToDictionary(p=>p.Page,p=>p.Items);
            return InsertFailureMemo.Route(_request,incoming.Select(i=>i.Model).ToArray(),pages.Select(p=>
            {
                var context=new InsertFailureFingerprint();
                context.Add(p.Target.Tab);context.Add(p.Signature);context.Add(p.FailureInputs);context.Add(prelude);
                context.AddStrings(filter.GetValueOrDefault(p,Array.Empty<Incoming>()).Select(i=>i.Item.Id));
                return context.Finish();
            }));
        }
        bool StillExact()
        {
            try
            {
                foreach(var p in pages)
                {
                    p.AssertCurrent();
                    if(p.FailureGeometry(_request.KeepContainers)!=p.FailureInputs)return false;
                }
                return true;
            }
            catch(OperationCanceledException){return false;}
        }
        if(memoizable&&InsertFailureMemo.Cache.Count!=0)
        {
            failureRoute=MakeFailureRoute();
            if(InsertFailureMemo.Cache.HasRoute(failureRoute))
            {
                foreach(var step in collect(InsertFailureMemo.HiddenContent(failureRoute,linkedGrids,MemoContent)))yield return step;
                check();
                if(failureKey is {} candidate&&InsertFailureMemo.Cache.Contains(candidate)&&StillExact()&&confirmFailureContent?.Invoke()==true)
                {if(_request.ContentRoute==null)SmartInsertFeedback.NoLayout(_request.Feedback);yield break;}
                failureKey=null;
            }
        }
        // A failed speculative layout still owes the game a native pass and
        // a remainder attempt. Hold back one third of the existing budget;
        // all attempts debit the same ledger, with no extra allowance.
        long fallbackReserve=_confirmMixedReservation!=null?_request.Work.Remaining/3:0;
        Choice? best=null;
        for(int rank=0;rank<Math.Min(rule.LocalPages,ranked.Length);rank++)
        {
            var (page,items)=ranked[rank];check();
            phase=profile==null?0:PageRouteTiming.Start();
            foreach(var step in collect(InventoryTransaction.LightInsertPage.Steps(page.Target.Grid,_request.KeepContainers,v=>page.Light=v)))yield return step;
            FinishPhase("fallback-light-capture",phase);
            page.AssertCurrent();
            var (board,originals)=Union(page,page.Light!.Problem,page.Light.Originals,false);
            foreach(var step in Search(board,originals,items,page,rank,InsertPlanner.Pass.LocalOnly,null))yield return step;
            if(best?.Accepted.Length==remaining.Count)break;
        }
        if(ranked.Length>0&&best?.Accepted.Length!=remaining.Count&&_request.Work.Remaining>0)
        {
            bool second=rule.Extra&&ranked.Length>1&&InsertBudgetTable.Tier(ranked[1].Page.Usable)==InsertBudgetTable.Tier(usable);
            foreach(var step in TryGlobal(0,250000,second?_request.Work.Remaining/3:0,second))yield return step;
            if(second&&best?.Accepted.Length!=remaining.Count&&_request.Work.Remaining>0)
                foreach(var step in TryGlobal(1,125000,0,true))yield return step;
        }
        if(best?.ExpandedKey is {} expanded)
        {
            var selected=best.Page;check();
            InventoryTransaction? tx=null;
            foreach(var step in collect(InventoryTransaction.CaptureSteps(selected.Target.Grid,_request.KeepContainers,v=>tx=v)))yield return step;
            selected.AssertCurrent();
            var (board,before)=Union(selected,tx!.Problem,tx.OriginalPlacements,true);
            string fingerprint=InsertGeometryKey.Of(board,before);
            if(expanded!=fingerprint)throw new OperationCanceledException("Closed page full geometry no longer matches planned geometry.");
            best=best with{Full=tx};
        }

        Choice? supplement=null;
        if(_request.IsGroup&&_reservedFirst==null&&_request.ContentRoute!=null&&remaining.Count!=0)
        {
            if(_paidRemainder is {} hint&&(best==null||hint.Accepted.Length>best.Accepted.Length))
                foreach(var step in RebindRemainder(hint,pages,remaining,collect,check,value=>best=value))yield return step;
            if(best?.Accepted.Length!=remaining.Count&&_request.Work.Remaining>0)
            {
                foreach(var (page,items) in ranked.Take(rule.LocalPages))
                {
                    if(page.Light==null||page.Direct.Count!=0||page==best?.Page)continue;
                    check();
                    var tail=items.Where(i=>best==null||!best.Accepted.Any(done=>done.Item.Id==i.Item.Id))
                        .OrderBy(i=>i.Model.Area).ThenByDescending(i=>i.Units).FirstOrDefault();
                    if(tail==null)continue;
                    var board=page.Light.Problem;
                    var original=page.Light.Originals;
                    var model=tail.Model;
                    var credit=_request.Work.For(board,1);
                    var task=GameWork.Run(token=>PackRemainder(board,original,model,credit,token));
                    track(task);
                    while(!task.IsCompleted){check();yield return 0;}
                    var result=task.GetAwaiter().GetResult();track(null);check();
                    if(!result.Complete)continue;
                    var extra=new Choice(page,result,new[]{tail},0,null);
                    if(best==null)best=extra;else supplement=extra;
                    break;
                }
            }
        }
        var actions=pages.SelectMany(p=>p.Direct).ToList();
        if(best is {} choice)
        {
            Plan=choice.Plan;
            var newIds=choice.Accepted.Select(i=>i.Item.Id).ToHashSet(StringComparer.Ordinal);
            if(choice.Full!=null)
            {
                var ids=newIds.Concat(choice.Page.Direct.Where(l=>l.Pose!=null).Select(l=>l.Incoming.Item.Id)).Distinct().ToArray();
                var order=choice.Accepted.Concat(choice.Page.Direct.Where(l=>l.Pose!=null).Select(l=>l.Incoming))
                    .Select(i=>InstanceOrderNative.ReadRaw(i.Item.Item,i.Item.Id).Materialize()).ToArray();
                Plan=choice.Full.OrderInsertPlan(Plan with{IncomingIds=ids},order);
            }
            var poses=Plan.Placements.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
            for(int j=0;j<actions.Count;j++)
                if(ReferenceEquals(actions[j].Page,choice.Page)&&actions[j].Pose!=null)
                    actions[j]=actions[j] with{Pose=poses[actions[j].Incoming.Item.Id]};
            foreach(var i in choice.Accepted)actions.Add(new(choice.Page,i,i.Units,poses[i.Item.Id],null));
        }
        if(supplement!=null)
        {
            var extra=supplement.Accepted.Single();
            var pose=supplement.Plan.Placements.Single(p=>p.StableId==extra.Item.Id);
            actions.Add(new(supplement.Page,extra,extra.Units,pose,null));
        }
        // A speculative content route must cover the original group. Once the
        // game has had its turn, commit the best verified remainder in one go.
        if(_reservedFirst!=null)
        {
            var totals=actions.GroupBy(l=>l.Incoming.Item.Item).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Units));
            if(_request.Items.Any(i=>totals.GetValueOrDefault(i.Item)!=i.Amount))
            {
                // Keep only a geometry hint. No snapshot or permission from this
                // dry run authorizes even a single write after native receipt.
                _paidRemainder=best;
                yield break;
            }
        }
        if(actions.Count==0)
        {
            if(memoizable)
            {
                foreach(var step in collect(InsertFailureMemo.HiddenContent(failureRoute??MakeFailureRoute(),linkedGrids,MemoContent)))yield return step;
                check();
                if(failureKey is {} key&&StillExact()&&confirmFailureContent?.Invoke()==true)InsertFailureMemo.Cache.RememberNoLayout(key);
            }
            if(_request.ContentRoute==null)SmartInsertFeedback.NoLayout(_request.Feedback);yield break;
        }
        var affected=actions.Select(x=>x.Page).Distinct().ToArray();
        // Native pushes from the original gesture already accepted their
        // portion. Their receipts remain in the same undo group.
        var scopes=actions.Select(l=>l.Incoming.Item.Source).Concat(affected.Select(p=>p.Target.Grid)).Concat(_request.Undo.Inventories).Distinct()
            .Select(g=>new InsertInventorySnapshot(g)).ToArray();

        phase=profile==null?0:PageRouteTiming.Start();
        foreach(var snapshot in scopes)foreach(var step in collect(snapshot.Capture()))yield return step;
        FinishPhase("fallback-transaction-capture",phase);

        check();
        if(affected.Any(p=>!_scope.Owns(p.Target.Grid)))throw new OperationCanceledException("Closed page not ready.");
        foreach(var p in affected)p.AssertCurrent();
        _confirmMixedReservation?.Invoke();

        SmartInsertFeedback.Advance(_request.Feedback,InsertPhase.Commit);
        phase=profile==null?0:PageRouteTiming.Start();
        try{Commit(actions,best,scopes,eligible,supplement:supplement);}
        finally{FinishPhase("fallback-commit",phase,main:true);}
        int units=actions.Sum(l=>l.Units);
        if(_request.ContentRoute is {} route)
        {
            foreach(var page in affected)
            {
                bool reflow=ReferenceEquals(best?.Page,page)&&best?.Full!=null;
                route.Received(page.Target.Grid,reflow);
                route.Timing.Selected.Add("N:"+page.Target.Tab+(reflow?":full":best?.Page==page||supplement?.Page==page?":local":":direct"));
            }
            route.AcceptedUnits+=units;Success=true;yield break;
        }
        foreach(var page in affected)PostInsertArrange.RoomMakingQueued(page.Target.Grid);

        SmartInsertFeedback.Stacked(_request.Feedback,units);
        SmartInsertFeedback.ClosedSuccess(_request.Feedback,_scope.Owner.GetDisplayName(false)??_scope.Owner.identifier,
            string.Join("/",affected.Select(p=>p.Target.Tab).OrderBy(x=>x)),best!=null,units<incoming.Sum(i=>i.Units));
        Success=true;

        void FinishPhase(string name,long start,bool main=false)
        {
            if(profile==null)return;
            profile.Phase(name,start);
            if(main)profile.Slice(start);
        }
        IEnumerable<int> TryGlobal(int rank,int nodes,long reserve,bool expand)
        {
            var (page,items)=ranked[rank];
            check();
            if(page.Light==null)
            {

                foreach(var step in collect(InventoryTransaction.LightInsertPage.Steps(page.Target.Grid,_request.KeepContainers,v=>page.Light=v)))yield return step;
                page.AssertCurrent();
            }
            var (geometry,existing)=Union(page,page.Light!.Problem,page.Light.Originals,false);

            var preflight=_request.Work.For(geometry,items.Length,Math.Max(reserve,fallbackReserve));
            bool possible=InsertPlanner.MightImproveCore(geometry,existing,items.Select(i=>i.Model).ToArray(),0,preflight);

            if(!possible)yield break;
            if(_request.ContentRoute is {} routed)routed.Timing.GlobalPasses++;

            InventoryTransaction? full=null;LayoutProblem? residents=null;Placement[]? original=null;
            long begin=profile==null?0:PageRouteTiming.Start();
            if(expand)
            {
                foreach(var step in collect(page.Light.Expand(_request.DefaultOrientation,(p,q)=>{residents=p;original=q;})))yield return step;

            }
            else
            {
                foreach(var step in collect(InventoryTransaction.CaptureSteps(page.Target.Grid,_request.KeepContainers,v=>full=v)))yield return step;
                residents=full!.Problem;original=full.OriginalPlacements.ToArray();

            }
            FinishPhase("fallback-full-capture",begin);
            page.AssertCurrent();
            var (board,poses)=Union(page,residents!,original!,true);
            string? fingerprint=expand?InsertGeometryKey.Of(board,poses):null;
            foreach(var step in Search(board,poses,items,page,rank,InsertPlanner.Pass.GlobalOnly,full,nodes,reserve,fingerprint))yield return step;
        }
        IEnumerable<int> Search(LayoutProblem board,IReadOnlyList<Placement> original,Incoming[] items,Page page,int rank,InsertPlanner.Pass pass,
            InventoryTransaction? full,int nodeLimit=250000,long reserve=0,string? fingerprint=null)
        {
            var models=pass==InsertPlanner.Pass.GlobalOnly?items.Select(i=>InventoryTransaction.CaptureInsertModel(i.Item.Item,i.Item.Id,_request.DefaultOrientation)).ToArray():
                items.Select(i=>i.Model).ToArray();
            if(_request.ContentRoute is {} routed&&pass==InsertPlanner.Pass.LocalOnly)routed.Timing.LocalPasses++;
            var work=_request.Work.For(board,models.Length,Math.Max(reserve,fallbackReserve));
            SmartInsertFeedback.Advance(_request.Feedback,InsertPhase.Solve);
            long begin=profile==null?0:PageRouteTiming.Start();
            var stop=_request.ContentRoute?.StopToken??default;
            long epoch=_request.Epoch;
            var task=GameWork.Run(token=>InsertPlanner.Plan(board,original,models,
                ()=>token.IsCancellationRequested||stop.IsCancellationRequested||!SmartInsertController.RequestCurrent(epoch),nodeLimit,null,pass,work));
            track(task);
            while(!task.IsCompleted){check();yield return 0;}
            var result=task.GetAwaiter().GetResult();track(null);check();
            FinishPhase(pass==InsertPlanner.Pass.GlobalOnly?"fallback-global-search":"fallback-local-search",begin);

            if(!result.Complete)yield break;
            var selected=result.IncomingIds.ToHashSet(StringComparer.Ordinal);
            var candidate=new Choice(page,result,items.Where(i=>selected.Contains(i.Item.Id)).ToArray(),rank,full,fingerprint);
            if(best==null||candidate.Accepted.Length>best.Accepted.Length||
                candidate.Accepted.Length==best.Accepted.Length&&(candidate.Units>best.Units||
                candidate.Units==best.Units&&(candidate.ActualMoved<best.ActualMoved||
                candidate.ActualMoved==best.ActualMoved&&candidate.Rank<best.Rank)))best=candidate;
        }
    }

    private (LayoutProblem Board,Placement[] Originals) Union(Page page,LayoutProblem board,IReadOnlyList<Placement> originals,bool full)
    {
        var docs=board.Items.ToList();
        var q=originals.ToList();
        var order=new Dictionary<string,int>(board.CategoryOrder,StringComparer.Ordinal);
        foreach(var landing in page.Direct.Where(l=>l.Pose!=null))
        {
            var item=full?InventoryTransaction.CaptureInsertModel(landing.Incoming.Item.Item,landing.Incoming.Item.Id,_request.DefaultOrientation):
                landing.Incoming.Model;
            var p=landing.Pose! with{Category=item.PrimaryCategory};
            // A native-layer reservation can be rotated differently from
            // the solver's preferred orientation. Represent the exact occupied
            // pose, never a fictitious orientation or a new resident freedom.
            if(_reservedFirst!=null)
                item=new LayoutItem{StableId=item.StableId,ItemId=item.ItemId,PrimaryCategory=item.PrimaryCategory,
                    VisualPriority=item.VisualPriority,Categories=item.Categories,OriginalMask=p.Mask,OriginalOrientation=p.GameOrientation,
                    OriginalX=p.X,OriginalY=p.Y,Orientations=item.Orientations};
            docs.Add(item);q.Add(p);
            if(!order.ContainsKey(p.Category))order[p.Category]=order.Count;
        }
        return (new(){Width=board.Width,Height=board.Height,Fixed=board.Fixed,Usable=board.Usable,Items=docs,CategoryOrder=order},q.ToArray());
    }

    private static bool AnyFit(bool[,] free,ShapeMask m,InsertWork.Page work)
    {
        for(int y=0;y+m.Height<=free.GetLength(1);y++)for(int x=0;x+m.Width<=free.GetLength(0);x++)
        {
            if(!work.Try(InsertWork.Stage.LandingProbe,m.Area))return false;
            if(m.Cells.All(c=>free[x+c.X,y+c.Y]))return true;
        }
        return false;
    }
    private Placement? TryDirect(Page page,Incoming i,int left)
    {
        var target=page.Target.Grid;
        foreach(var o in i.Model.Orientations)
            for(int y=0;y+o.Mask.Height<=page.H;y++)for(int x=0;x+o.Mask.Width<=page.W;x++)
            {
                if(!page.Prelude.Try(InsertWork.Stage.LandingProbe,o.Mask.Area))return null;
                if(!o.Mask.Cells.All(c=>page.Free[x+c.X,y+c.Y]))continue;
                if(!page.Prelude.Try(InsertWork.Stage.PagePrelude,o.Mask.Area))return null;
                var p=new Placement(i.Item.Id,x,y,o.GameOrientation,o.Mask,i.Model.PrimaryCategory,o.Rotated);
                var native=InventoryTransaction.InsertTarget(i.Item.Item,p,target);
                var slot=target.TryInventorySlot(i.Item.Item,left,native,i.Item.Item.modifiedState);
                if(slot!=null&&slot.targetItem==null&&slot.numTransfer>=left)return p;
            }
        return null;
    }
    private void Commit(IReadOnlyList<Landing> actions,Choice? choice,InsertInventorySnapshot[] scopes,Func<bool> eligible,
        bool routeDirect=false,bool reuseUndo=false,long experimentalBytes=0,
        HashSet<GameItem>? crossing=null,Choice? supplement=null)
    {
        NativeIdentity.AssertMainThread();
        bool experimental=experimentalBytes>0;
        long allocatedStart=experimental?GC.GetAllocatedBytesForCurrentThread():0;
        var profile=routeDirect?_request.ContentRoute?.Timing:null;
        long stage=profile==null?0:PageRouteTiming.Start();
        var expected=new Dictionary<GameItem,(GameGridInventory? Grid,int Count)>();
        var origins=new Dictionary<GameItem,InsertUndo.Pose>();
        var changedShape=new HashSet<GameItem>();
        var exactAfter=reuseUndo?new Dictionary<GameItem,CapturedNativeState>():null;
        var observedAfter=reuseUndo?new Dictionary<GameGridInventory,List<GameItem>>():null;
        var undoEntries=reuseUndo?scopes.SelectMany(x=>x.Entries).ToDictionary(e=>e.Item):null;
        foreach(var snapshot in scopes)
        {
            snapshot.AssertOriginal("closed-before-plan",true);
            foreach(var entry in snapshot.Entries)
            {
                expected.Add(entry.Item,(snapshot.Inventory,entry.Count));
                origins.Add(entry.Item,new(snapshot.Inventory,entry.Count,entry.Shape,entry.Geometry));
            }
        }
        foreach(var l in actions)
            if(RepackProtection.Holds(l.Incoming.Item.Item)||l.Receiver!=null&&RepackProtection.Holds(l.Receiver)||
                !expected.TryGetValue(l.Incoming.Item.Item,out var before)||!ReferenceEquals(before.Grid,l.Incoming.Item.Source)||
                !NativeTransferContent.CanStage(l.Incoming.Item.Item,l.Incoming.Item.Source,l.Page.Target.Grid)||
                !GeneralHelper.MayPlayerInsertInto(l.Page.Target.Grid)||!l.Page.Target.Grid.MayHaveValidInventorySlot(l.Incoming.Item.Item))
                throw new OperationCanceledException("Closed insertion native rules changed before commit.");
        if(actions.GroupBy(l=>l.Incoming.Item.Item).Any(g=>g.Sum(l=>l.Units)>expected[g.Key].Count||
            g.Key.MaxNumRemove()<g.Sum(l=>l.Units)||!g.Key.MayRemove()))
            throw new OperationCanceledException("Closed insertion source counts or permissions changed.");
        if(!eligible())throw new OperationCanceledException("Closed insertion scope changed.");
        Boundary("commit-precheck");
        var content=NativeTransferContent.Capture(scopes);
        var moves=new List<(Landing Action,SmartInsertTransaction.Move Native,int ReceiverBefore)>();
        bool residentStaged=false,recording=false;
        var route=_request.ContentRoute;
        Action? restoreJournal=null;
        try
        {
            if(choice!=null)StageResidents(choice,Plan!);
            if(supplement!=null)StageResidents(supplement,supplement.Plan);
            void StageResidents(Choice selected,InsertPlan plan)
            {
                var page=selected.Page;
                var full=selected.Full;
                var light=page.Light!;
                var originals=light.Originals.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
                var residents=plan.Placements.Where(p=>originals.ContainsKey(p.StableId)).ToArray();
                if(!Native34Solver.ValidateLayout(plan.Problem,plan.Placements))throw new InvalidOperationException("Invalid closed union.");
                int translations=residents.Count(p=>p.X!=originals[p.StableId].X||p.Y!=originals[p.StableId].Y);
                bool moving=full!=null||translations>0;
                if(moving)
                {
                    residentStaged=true;
                    if(full!=null)
                    {
                        full.ValidateOrientationPolicy(residents);
                        full.Apply(residents);
                    }
                    else light.ApplyLocal(residents,translations);
                }
                if(full!=null)full.AssertInsertResidents(residents);
                else light.AssertResidents(residents);
                foreach(var actual in page.Residents)
                    if(UndoInventory.Geometry(actual.modifiedShape)!=origins[actual].Geometry)changedShape.Add(actual);
            }
            foreach(var l in actions)
            {
                if(!routeDirect&&!eligible())throw new OperationCanceledException("Closed insertion expired during commit.");
                var request=l.Incoming.Item;var item=request.Item;var grid=l.Page.Target.Grid;
                if(RepackProtection.Holds(item)||!ReferenceEquals(item.parentInventory,request.Source)||!item.MayRemove()||item.MaxNumRemove()<l.Units||
                    !grid.MayHaveValidInventorySlot(item))throw new InvalidOperationException("Closed insertion source or target changed.");
                SlotMarker? slot;
                int receiverBefore=l.Receiver?.unitCount??0;
                if(crossing?.Contains(item)==true)
                {
                    var shape=l.Pose==null?null:InventoryTransaction.InsertTarget(item,l.Pose,grid);
                    slot=CrossPageNativeAdmission.ExactSlot(item,request.Source,grid,shape,l.Receiver,l.Units);
                }
                else if(l.Receiver is {} receiver)
                {
                    if(RepackProtection.Holds(receiver)||!ReferenceEquals(receiver.parentInventory,grid)||!receiver.MayStack(item))throw new InvalidOperationException("Closed insertion stack target changed.");
                    receiverBefore=receiver.unitCount;slot=receiver.GetStackSlot(item);
                }
                else
                {
                    var shape=InventoryTransaction.InsertTarget(item,l.Pose!,grid);
                    slot=grid.TryInventorySlot(item,l.Units,shape,item.modifiedState);
                }
                if(slot==null||slot.numTransfer<l.Units||!ReferenceEquals(slot.targetItem,l.Receiver))
                    throw new InvalidOperationException("Native slot rejected a closed insertion reservation.");
                var move=new SmartInsertTransaction.Move(request){Slot=slot,Content=content};
                moves.Add((l,move,receiverBefore));
                try{SmartInsertSplitJournal.Active=move;move.Accepted=slot.TryAcceptOnce(l.Units);}
                finally{SmartInsertSplitJournal.Active=null;}
                if(move.Accepted!=l.Units)throw new InvalidOperationException("Native slot did not accept its reserved quantity.");
                if(l.Receiver!=null)
                {
                    if(move.OriginalCount-item.unitCount!=l.Units||l.Receiver.unitCount-receiverBefore!=l.Units)
                        throw new InvalidOperationException("Closed transfer stack quantities did not balance.");
                    expected[l.Receiver]=(grid,receiverBefore+l.Units);
                    expected[item]=(item.unitCount>0?request.Source:null,move.OriginalCount-l.Units);
                }
                else
                {
                    var actual=move.Actual;
                    if(!ReferenceEquals(actual.parentInventory,grid)||!InventoryTransaction.MatchesInsertTarget(actual,l.Pose!,grid))
                        throw new InvalidOperationException("Closed transfer did not land in its verified pose.");
                    if(!ReferenceEquals(actual,item))expected[item]=(request.Source,move.OriginalCount-l.Units);
                    expected[actual]=(grid,l.Units);
                }
            }
            Boundary("commit-native-transfer");
            // Native transfers already run the add/remove callbacks. Validate
            // the grids once for geometry/UI; the extra forced background
            // rebuild is needed only when the planner changed resident poses.
            if(routeDirect)foreach(var s in scopes)s.Inventory.Validate();
            Boundary("commit-refresh");
            var arrived=routeDirect?moves.Where(x=>x.Action.Receiver==null).Select(x=>x.Native.Actual).ToHashSet():null;
            var expectedCounts=routeDirect?expected.Values.Where(v=>v.Grid!=null).GroupBy(v=>v.Grid!).ToDictionary(g=>g.Key,g=>g.Count()):null;
            foreach(var s in scopes)
            {
                if(!routeDirect){s.Inventory.Validate();s.Inventory.ForceRecomputeDynamicBackground();}
                s.AssertGeometry();
                var members=s.Inventory.childItems;
                if(members.Count!=(expectedCounts?.GetValueOrDefault(s.Inventory)??expected.Count(kv=>ReferenceEquals(kv.Value.Grid,s.Inventory)))||
                    routeDirect&&members.Count!=members.Distinct().Count()||
                    members.Any(item=>!expected.TryGetValue(item,out var at)||!ReferenceEquals(at.Grid,s.Inventory)||
                        !ReferenceEquals(item.parentInventory,s.Inventory)||item.unitCount!=at.Count))
                    throw new InvalidOperationException("Closed transfer changed unexpected native membership/quantity.");
                foreach(var entry in s.Entries)
                {
                    var want=expected[entry.Item];
                    if(want.Grid==null&&entry.Item.parentInventory!=null)
                        throw new InvalidOperationException("Closed transfer did not detach the consumed source.");
                    NativeTransferContent.Landing? landing=null;
                    if(content!=null&&!ReferenceEquals(want.Grid,s.Inventory))
                    {
                        var peer=want.Grid==null?moves.Last(m=>ReferenceEquals(m.Native.Request.Item,entry.Item)).Action.Page.Target.Grid:null;
                        landing=new NativeTransferContent.Landing(want.Grid,peer);
                    }
                    var state=s.AssertContent(entry,want.Count,content,landing);
                    exactAfter?.Add(entry.Item,state);
                    if(!changedShape.Contains(entry.Item)&&!(arrived?.Contains(entry.Item)??moves.Any(x=>x.Action.Receiver==null&&ReferenceEquals(entry.Item,x.Native.Actual)))&&
                        UndoInventory.Geometry(entry.Item.modifiedShape)!=entry.Geometry)
                        throw new InvalidOperationException("Closed transfer moved an unrelated resident.");
                }
                foreach(var item in members)
                    if(!ExpandedStorageHost.Is(item)&&!s.Inventory.CheckInventorySlotStillValid(item,item.modifiedShape,item.modifiedState))
                        throw new InvalidOperationException("Closed transfer final native slot rejected.");
                observedAfter?.Add(s.Inventory,members);
            }
            Boundary("commit-postcheck");
            foreach(var n in moves)
                if(n.Action.Receiver==null&&!InventoryTransaction.MatchesInsertTarget(n.Native.Actual,n.Action.Pose!,n.Action.Page.Target.Grid))
                    throw new InvalidOperationException("Closed transfer pose changed during refresh.");
            if(content!=null)
            {
                foreach(var n in moves)if(n.Action.Receiver==null&&!ReferenceEquals(n.Native.Actual,n.Native.Request.Item))
                    content.AssertSplit(n.Native.Actual,new(n.Action.Page.Target.Grid,n.Native.Request.Source));
                content.AssertDependents();
            }
            if(choice!=null)CheckResidents(choice,Plan!);
            if(supplement!=null)CheckResidents(supplement,supplement.Plan);
            static void CheckResidents(Choice selected,InsertPlan plan)
            {
                var ids=selected.Page.Light!.Originals.Select(p=>p.StableId).ToHashSet(StringComparer.Ordinal);
                var residents=plan.Placements.Where(p=>ids.Contains(p.StableId)).ToArray();
                if(selected.Full!=null)selected.Full.AssertInsertResidents(residents);
                else selected.Page.Light.AssertResidents(residents);
            }
            if(!eligible())throw new OperationCanceledException("Closed insertion expired after native validation.");

            if(route!=null&&ReferenceEquals(route.WriteJournal,_request.Undo))
                restoreJournal=_request.Undo.PreserveRouteJournal();
            recording=true;
            foreach(var entry in expected)
            {
                var item=entry.Key;
                var old=origins.GetValueOrDefault(item,new(null,0,null,""));
                if(routeDirect&&!arrived!.Contains(item)&&old.Count==entry.Value.Count&&ReferenceEquals(old.Inventory,entry.Value.Grid))continue;
                GameGridInventory? peer=null;
                if(content!=null&&(old.Inventory==null||entry.Value.Grid==null))
                {
                    var move=old.Inventory==null?moves.Last(m=>m.Action.Receiver==null&&ReferenceEquals(m.Native.Actual,item)):
                        moves.Last(m=>ReferenceEquals(m.Native.Request.Item,item));
                    peer=old.Inventory==null?move.Native.Request.Source:move.Action.Page.Target.Grid;
                }
                _request.Undo.Note(item,old,InsertUndo.Pose.Read(item),exactAfter?.GetValueOrDefault(item),content,peer);
            }
            if(reuseUndo)
                _request.ContentRoute!.DirectAfter=scopes.Select(s=>s.VerifiedAfter(observedAfter![s.Inventory],undoEntries!,exactAfter!)).ToArray();
            Boundary("commit-undo-journal");
            if(_request.ContentRoute==null||experimental)
            {
                _request.Undo.SealClosed(_scope,scopes.Select(s=>s.Inventory));
                if(experimental)
                {
                    if(GC.GetAllocatedBytesForCurrentThread()-allocatedStart>experimentalBytes)
                        throw new InvalidOperationException("Experimental batch allocation ceiling exceeded.");
                }
                else ArrangeUndo.RememberInsertion(_request.Undo,throwOnFailure:true);
            }
        }
        catch(Exception primary)
        {
            if(recording)
            {
                if(restoreJournal!=null)restoreJournal();
                else _request.Undo.Invalidate();
            }
            try
            {
                foreach(var entry in moves.AsEnumerable().Reverse())RestoreNativeTransfer(entry.Action.Page.Target.Grid,entry.Action.Receiver,entry.Native,entry.ReceiverBefore);
                if(residentStaged&&supplement!=null)RestoreResidents(supplement.Page.Target.Grid);
                if(residentStaged&&choice!=null)RestoreResidents(choice.Page.Target.Grid);
                void RestoreResidents(GameGridInventory grid)
                {
                    foreach(var entry in scopes.Single(s=>ReferenceEquals(s.Inventory,grid)).Entries)
                        if(UndoInventory.Geometry(entry.Item.modifiedShape)!=entry.Geometry)entry.Item.modifiedShape=entry.Shape.Clone();
                }
                foreach(var s in scopes)
                {
                    s.Inventory.Validate();s.Inventory.ForceRecomputeDynamicBackground();
                    s.AssertOriginal("closed-rollback");
                    if(crossing!=null)s.RestoreAndVerifyMemberOrder();
                }
                content?.AssertOriginal();
            }
            catch(Exception recovery)
            {
                if(route!=null)route.RollbackUnsafe=true;
                foreach(var s in scopes)ArrangeUndo.Discard(s.Inventory);
                throw new AggregateException("Closed insertion rollback=failed",primary,recovery);
            }
            if(experimental)throw new BatchRestored(primary);
            throw new InvalidOperationException("Closed insertion rollback=restored-verified",primary);
        }
        if(route!=null)route.WriteJournal=_request.Undo;
        void Boundary(string name)
        {if(profile!=null){profile.Phase(name,stage);stage=PageRouteTiming.Start();}}
    }

    internal static void RestoreNativeTransfer(GameInventory grid,GameItem? receiver,SmartInsertTransaction.Move move,int receiverBefore)
    {
        var item=move.Request.Item;var source=move.Request.Source;
        if(receiver!=null)
        {
            int delta=receiver.unitCount-receiverBefore;
            if(delta!=move.OriginalCount-item.unitCount||delta<0)throw new InvalidOperationException("Unjournaled closed stack delta.");
            if(delta>0)SlotMarker.StackItemUnchecked(receiver,item,delta);
        }
        else if(!ReferenceEquals(move.Actual,item))
        {
            var split=move.Actual;
            if(split.parentInventory!=null&&(!ReferenceEquals(split.parentInventory,grid)||!grid.Expel(split)))
                throw new InvalidOperationException("Could not detach closed-insert split.");
            if(split.unitCount+item.unitCount!=move.OriginalCount)throw new InvalidOperationException("Closed split delta is not journaled.");
            SlotMarker.StackItemUnchecked(split,item,split.unitCount);
        }
        else if(item.parentInventory!=null&&!ReferenceEquals(item.parentInventory,source)&&
                (!ReferenceEquals(item.parentInventory,grid)||!grid.Expel(item)))
            throw new InvalidOperationException("Could not detach closed-insert item.");
        if(item.unitCount!=move.OriginalCount)
        {
            if(move.SplitAmount<=0||item.unitCount!=move.OriginalCount-move.SplitAmount||!ReferenceEquals(item.parentInventory,source))
                throw new InvalidOperationException("Unjournaled source quantity during closed insertion.");
            item.unitCount+=move.SplitAmount;
            item.Validate();item.onChangeAmountItemFunc?.Invoke(item);
            var s=source.GetIncompleteItemInventorySlot(item);item.onSlotChangeAmountItemFunc?.Invoke(item,source,s);
            source.onSlotChangeAmountItemFunc?.Invoke(item,source,s);
        }
        item.modifiedShape=move.OriginalShape.Clone();
        if(item.parentInventory==null&&!source.UncheckedAccept(item))throw new InvalidOperationException("Source refused closed insertion rollback.");
        if(!ReferenceEquals(item.parentInventory,source))throw new InvalidOperationException("Closed insertion rollback source changed.");
    }
}
