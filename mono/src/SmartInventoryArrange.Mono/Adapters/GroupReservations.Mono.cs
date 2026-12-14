using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    private const long GroupPlanLimit=50_000_000L;
    private Landing[]? _reservedFirst;
    private Action? _confirmMixedReservation;

    // The trial board is disposable. Failed passes cannot leak reservations,
    // transfers or receipts to the next pass or to the game.
    private IEnumerable<int> PlanGroup(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Func<bool> eligible,
        Action<Task<InsertPlan>?> track,ContentTab[] tabs,List<(Landing Landing,char Layer)> direct,InsertWork paid,
        List<(Landing Landing,char Layer)>? prepared=null,bool reserveOnly=false,
        IReadOnlyDictionary<int,NamedTabCatalog.Name>? names=null,Action? confirm=null)
    {
        var route=_request.ContentRoute!;
        // Above the repair limit, with no preferred landing and no room
        // search, the entire operation is native N. A second 256-item
        // prediction cannot add a preferred landing. Do not probe it twice.
        if(_request.Items.Length>32&&direct.Count==0&&!route.MakeRoom)yield break;
        var prior=direct.ToDictionary(x=>x.Landing.Incoming.Item.Item);
        var trial=new InsertWork(GroupPlanLimit-route.PlanningSpent,paid.Proof,paid.FastShelf);
        var order=_request.Items;
        var conflicts=names==null?null:new HashSet<GameItem>();
        // A collision retry only needs a tab-order hint, never a cached
        // slot or permission. Actual acceptance and the final lookup stay live.
        var suggestedTabs=names==null?null:new Dictionary<GameItem,int>();
        var proposed=prepared??new List<(Landing Landing,char Layer)>(order.Length);
        try
        {
            if(prepared==null||reserveOnly)
                foreach(var step in Attempt(false))yield return step;
            if(reserveOnly)yield break;
            if(proposed.Count==order.Length){direct.Clear();direct.AddRange(proposed);yield break;}
            if(conflicts!=null)
            {
                // Only the occupants of an actual colliding native footprint
                // may change their reservation. Never move a resident for a title.
                if(conflicts.Count!=0&&order.Length<=32&&trial.Remaining>0)
                {
                    foreach(var step in Attempt(true))yield return step;
                    if(proposed.Count==order.Length){direct.Clear();direct.AddRange(proposed);yield break;}
                }
            }
            // Preserve successful legacy make-room layouts. The original
            // reservations now participate in the very same commit/rollback.
            if(route.MakeRoom&&(names==null||!trial.BudgetStopped))
            {
                var changes=new List<(int Tab,char Layer)>();
                foreach(var (land,layer) in names==null?direct:proposed)
                {
                    if(layer=='N')continue;
                    var slot=GroupPlacementGuard.Predict(_scope.Owner,land.Incoming.Item.Item);
                    var dest=slot?.numTransfer>0?slot.targetItem?.parentInventory??slot.inventory:null;
                    if(!ReferenceEquals(dest,land.Page.Target.Grid)&&!changes.Contains((land.Page.Target.Tab,layer)))
                        changes.Add((land.Page.Target.Tab,layer));
                }
                var room=new ClosedInsertOperation(_request with{Work=paid}){
                    _reservedFirst=proposed.Select(x=>x.Landing).ToArray(),
                    _confirmMixedReservation=confirm
                };
                foreach(var step in room.Run(collect,check,eligible,track))yield return step;
                _paidRemainder=room._paidRemainder;
                if(room.Success)
                {
                    Plan=room.Plan;Success=true;
                    route.ChangedPages.AddRange(changes);
                    yield break;
                }
            }
            if(conflicts!=null||order.Length>32||trial.Remaining<=0)yield break;
            foreach(var step in Attempt(true))yield return step;
            if(proposed.Count==order.Length){direct.Clear();direct.AddRange(proposed);}
        }
        finally{route.PlanningSpent+=trial.Used;}

        IEnumerable<int> Attempt(bool repair)
        {
            proposed.Clear();
            var boards=new Dictionary<int,Page>();
            var stacks=new Dictionary<GameItem,int>();
            var known=tabs.Select(t=>(t.Target.Tab,t.Index)).ToArray();
            var sequence=repair?order.OrderByDescending(i=>Area(i.Item)).ThenBy(i=>i.Item.uniqueId).AsEnumerable():
                direct.Select(x=>x.Landing.Incoming.Item).Concat(order.Where(i=>!prior.ContainsKey(i.Item)));
            if(repair&&conflicts!=null)
                sequence=direct.Where(x=>!conflicts.Contains(x.Landing.Incoming.Item.Item))
                    .Select(x=>x.Landing.Incoming.Item).Concat(sequence.Where(i=>!prior.ContainsKey(i.Item)||conflicts.Contains(i.Item)));
            // In a mixed drop, keep the page-specific reservations. C and N compete on the
            // original resident profile, not on the tentative arrivals of the first pass.
            bool mixed=!repair&&names!=null;
            bool Strong(GameItem item)=>prior.TryGetValue(item,out var entry)&&entry.Layer is 'T' or 'S';
            if(mixed)
                sequence=direct.Where(x=>Strong(x.Landing.Incoming.Item.Item)).Select(x=>x.Landing.Incoming.Item)
                    .Concat(order.Where(i=>!Strong(i.Item)).GroupBy(i=>i.Item.identifier,StringComparer.Ordinal)
                        .OrderByDescending(g=>g.Sum(i=>(long)Area(i.Item))).ThenBy(g=>g.Key,StringComparer.Ordinal)
                        .SelectMany(g=>g.OrderBy(i=>i.Item.uniqueId)));
            foreach(var source in sequence)
            {
                check();
                var item=source.Item;
                bool preferred=prior.TryGetValue(item,out var original)&&(!mixed||Strong(item));
                var incoming=new Incoming(source,InventoryTransaction.CaptureInsertGeometryModel(item,source.Id,_request.DefaultOrientation),source.Amount);
                // Preserve the game's preferred page and orientation for N. The lookup
                // sees the untouched inventories; earlier reservations only remove cells.
                int hint=0;
                bool reuseOrder=repair&&suggestedTabs!=null&&suggestedTabs.TryGetValue(item,out hint);
                var suggested=preferred||reuseOrder?null:GroupPlacementGuard.Predict(_scope.Owner,item);
                // No recommendation is neither a veto nor a slot witness. In the
                // mixed pass, probe real stacks and cells on every eligible page.
                if(!preferred&&suggested==null&&!repair&&!mixed)continue;
                var preferredGrid=suggested?.targetItem?.parentInventory??suggested?.inventory;
                if(!preferred&&!reuseOrder&&suggestedTabs!=null)
                    suggestedTabs[item]=_scope.NativeOrder.FirstOrDefault(t=>ReferenceEquals(t.Grid,preferredGrid))?.Tab??0;
                var targets=new List<(int Tab,char Layer)>();
                // Historically a mixed, unmatched batch went back to same-item
                // priority. Keep that preference against a broad category, but
                // never override a specific product name on either page.
                if(mixed&&preferred&&original.Layer=='T'&&
                    direct.All(x=>x.Landing.Incoming.Item.Item.identifier==item.identifier)&&
                    original.Landing.Page.Target.Grid.childItems.All(r=>r.identifier!=item.identifier))
                {
                    var tags=InstanceOrderNative.ReadTypeArray(item);
                    var title=names![original.Landing.Page.Target.Tab];
                    if(title.Match(item.identifier,tags)==1&&
                        !title.Tags.Any(tag=>tags.Contains(tag)&&PageContentIndex.Weight(tag)==PageContentIndex.SpecificWeight))
                        foreach(var tab in PageContentIndex.Rank(item.identifier,tags,known).Same)
                        {
                            var label=names[tab.Tab];
                            if(label.Items.Length==0&&label.Tags.Length>0&&!label.Fallback&&label.Match(item.identifier,tags)==0)
                                targets.Add((tab.Tab,'S'));
                        }
                }
                if(preferred)targets.Add((original.Landing.Page.Target.Tab,original.Layer));
                bool pinned=preferred&&(!repair||conflicts!=null&&!conflicts.Contains(item));
                if((repair&&preferred&&!pinned)||(mixed&&!preferred))
                    foreach(var (match,layer) in NamedTabPreference.Rank(item.identifier,InstanceOrderNative.ReadTypeArray(item),known,names))
                        if(!targets.Any(t=>t.Tab==match.Tab))targets.Add((match.Tab,layer));
                if(repair||!preferred)
                    foreach(var tab in _scope.NativeOrder.OrderByDescending(t=>reuseOrder?t.Tab==hint:ReferenceEquals(t.Grid,preferredGrid)))
                        if(!targets.Any(t=>t.Tab==tab.Tab))targets.Add((tab.Tab,'N'));
                bool found=false;
                foreach(var (tab,layer) in targets)
                {
                    var target=_scope.NativeOrder.First(t=>t.Tab==tab);
                    if(!target.Grid.MayHaveValidInventorySlot(item))continue;
                    if(!boards.TryGetValue(tab,out var page))
                    {
                        boards.Add(tab,page=new(target,trial,order.Length));
                        foreach(var step in collect(page.ReadRoutingGeometry()))yield return step;
                    }
                    var charge=trial.For((long)page.W*page.H,page.Residents.Length+order.Length);
                    if(!charge.Try(InsertWork.Stage.PagePrelude,1))yield break;
                    Landing? chosen=null;
                    if(pinned&&tab==original.Landing.Page.Target.Tab)
                    {
                        chosen=original.Landing with{Page=page};
                        if(chosen.Pose is {} pose)
                            foreach(var c in pose.Mask.Cells)
                            {
                                if(!page.Free[pose.X+c.X,pose.Y+c.Y])yield break;
                                page.Free[pose.X+c.X,pose.Y+c.Y]=false;
                            }
                        if(chosen.Receiver is {} receiver)stacks[receiver]=stacks.GetValueOrDefault(receiver)+chosen.Units;
                    }
                    else
                    {
                        // A full arriving stack can itself receive later stacks.
                        // Recheck the actual receiver again after it has landed.
                        foreach(var placed in proposed)
                        {
                            if(placed.Landing.Page!=page||placed.Landing.Pose==null)continue;
                            var receiver=placed.Landing.Incoming.Item.Item;
                            if(!charge.Try(InsertWork.Stage.LandingProbe))yield break;
                            if(receiver.identifier!=item.identifier||RepackProtection.Holds(receiver)||!receiver.MayStack(item))continue;
                            var slot=receiver.GetStackSlot(item);
                            if(slot==null||!ReferenceEquals(slot.targetItem,receiver)||slot.numTransfer-stacks.GetValueOrDefault(receiver)<source.Amount)continue;
                            stacks[receiver]=stacks.GetValueOrDefault(receiver)+source.Amount;
                            chosen=new(page,incoming,source.Amount,null,receiver);break;
                        }
                        if(chosen==null&&layer=='N'&&!repair)
                        {
                            foreach(var stock in page.ByType.GetValueOrDefault(item.identifier)??Array.Empty<GameItem>())
                            {
                                if(!charge.Try(InsertWork.Stage.LandingProbe))yield break;
                                if(RepackProtection.Holds(stock)||!stock.MayStack(item)||stock.GetStackSlot(item) is not {} stack||
                                    !ReferenceEquals(stack.targetItem,stock)||stack.numTransfer-stacks.GetValueOrDefault(stock)<source.Amount)continue;
                                stacks[stock]=stacks.GetValueOrDefault(stock)+source.Amount;
                                chosen=new(page,incoming,source.Amount,null,stock);break;
                            }
                            if(chosen==null)
                            {
                                var shape=suggested?.itemGridShape??item.modifiedShape;
                                foreach(var step in collect(ReserveNative(page,incoming,shape,ReferenceEquals(target.Grid,preferredGrid),charge,x=>chosen=x)))yield return step;
                            }
                        }
                        else if(chosen==null)
                            foreach(var step in collect(FindDirect(page,new[]{incoming},charge,x=>chosen=x?[0],stacks)))yield return step;
                    }
                    if(chosen==null){if(charge.Stopped)yield break;continue;}
                    proposed.Add((chosen,layer));found=true;break;
                }
                if(!found&&repair)yield break;
                if(!found&&conflicts!=null&&order.Length<=32&&suggested?.itemGridShape is {} blocked)
                    foreach(var (land,_) in direct)
                    {
                        if(!ReferenceEquals(land.Page.Target.Grid,preferredGrid)||land.Pose is not {} p)continue;
                        if(!trial.For((long)land.Page.W*land.Page.H,order.Length+land.Page.Residents.Length)
                            .Try(InsertWork.Stage.LandingProbe,p.Mask.Area))yield break;
                        foreach(var cell in p.Mask.Cells)
                        {
                            int x=land.Page.X+p.X+cell.X,y=land.Page.Y+p.Y+cell.Y;
                            if(x<blocked.minX||x>=blocked.minX+blocked.globalWidth||
                               y<blocked.minY||y>=blocked.minY+blocked.globalHeight||blocked.Get(x,y)==0)continue;
                            conflicts.Add(land.Incoming.Item.Item);
                            break;
                        }
                    }
            }
        }
    }

    private static IEnumerable<int> ReserveNative(Page page,Incoming incoming,GridShape shape,bool first,InsertWork.Page charge,Action<Landing> accept)
    {
        var item=incoming.Item.Item;
        var cells=new List<Cell>();
        for(int y=0;y<shape.globalHeight;y++)for(int x=0;x<shape.globalWidth;x++)
            if(shape.Get(x+shape.minX,y+shape.minY)!=0)cells.Add(new(x,y));
        if(cells.Count==0||shape.flipped!=item.modifiedShape.flipped)yield break;
        var mask=new ShapeMask(cells);
        // Try the actual reported origin first (including priority facilities).
        int start=first?shape.minX-page.X+(shape.minY-page.Y)*page.W:-1;
        for(int k=-1;k<page.W*page.H;k++)
        {
            int index=k<0?start:k;
            if(index<0||index>=page.W*page.H||k>=0&&index==start)continue;
            int x=index%page.W,y=index/page.W;
            if(!charge.Try(InsertWork.Stage.LandingProbe,mask.Area))yield break;
            if(x+mask.Width<=page.W&&y+mask.Height<=page.H&&mask.Cells.All(c=>page.Free[x+c.X,y+c.Y]))
            {
                var pose=new Placement(incoming.Item.Id,x,y,shape.orientation,mask,incoming.Model.PrimaryCategory,false);
                var grid=page.Target.Grid;
                var slot=grid.TryInventorySlot(item,incoming.Units,InventoryTransaction.InsertTarget(item,pose,grid),item.modifiedState);
                if(slot!=null&&slot.targetItem==null&&slot.numTransfer>=incoming.Units)
                {
                    foreach(var c in mask.Cells)page.Free[x+c.X,y+c.Y]=false;
                    accept(new(page,incoming,incoming.Units,pose,null));yield break;
                }
            }
            yield return 0;
        }
    }

    private Choice? _paidRemainder;

    // A speculative reflow may have spent the last search node finding a
    // subset. Reuse its geometry only on the *actual*, recaptured native board.
    private IEnumerable<int> RebindRemainder(Choice hint,Page[] pages,List<Incoming> remaining,
        Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Action<Choice> take)
    {
        var page=pages.SingleOrDefault(p=>ReferenceEquals(p.Target.Grid,hint.Page.Target.Grid));
        if(page==null||page.Direct.Count!=0||!InventorySortHelper.CanSort(page.Target.Grid))yield break;
        var expected=hint.Page.Residents.Concat(hint.Page.Direct.Where(d=>d.Pose!=null).Select(d=>d.Incoming.Item.Item));
        if(!expected.ToHashSet().SetEquals(page.Residents))yield break;
        var inputs=remaining.Where(i=>hint.Accepted.Any(q=>ReferenceEquals(q.Item.Item,i.Item.Item)&&q.Item.Id==i.Item.Id&&q.Units==i.Units)).ToArray();
        if(inputs.Length!=hint.Accepted.Length||inputs.Any(i=>!page.Target.Grid.MayHaveValidInventorySlot(i.Item.Item)))yield break;
        if(page.Light==null)
            foreach(var step in collect(InventoryTransaction.LightInsertPage.Steps(page.Target.Grid,_request.KeepContainers,v=>page.Light=v)))yield return step;
        InventoryTransaction? full=null;
        if(hint.Full!=null)
            foreach(var step in collect(InventoryTransaction.CaptureSteps(page.Target.Grid,_request.KeepContainers,v=>full=v)))yield return step;
        check();page.AssertCurrent();
        var board=full?.Problem??page.Light!.Problem;
        var extra=inputs.Select(i=>full==null?i.Model:InventoryTransaction.CaptureInsertModel(i.Item.Item,i.Item.Id,_request.DefaultOrientation));
        var union=new LayoutProblem{Width=board.Width,Height=board.Height,Fixed=board.Fixed,Usable=board.Usable,
            Items=board.Items.Concat(extra).ToArray(),CategoryOrder=board.CategoryOrder};
        if(!Native34Solver.ValidateLayout(union,hint.Plan.Placements))yield break;
        take(new(page,hint.Plan with{Problem=union},inputs,hint.Rank,full));
    }

    // One bounded translation-only fit on an independent page. Identical
    // footprints retain their slots whenever the packing still contains them.
    // All cells, including holes and anchors, come from the light model.
    private static InsertPlan PackRemainder(LayoutProblem board,Placement[] originals,LayoutItem incoming,
        InsertWork.Page work,CancellationToken cancellation)
    {
        InsertPlan Miss()=>new(board,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0);
        if(!work.Try(InsertWork.Stage.LocalSetup)||originals.Length>256)return Miss();
        var free=(bool[,])board.Usable.Clone();
        foreach(var p in board.Fixed)foreach(var c in p.Mask.Cells)free[p.X+c.X,p.Y+c.Y]=false;
        if(free.Cast<bool>().Count(x=>x)<originals.Sum(p=>p.Mask.Area)+incoming.Area)return Miss();
        foreach(var orientation in incoming.Orientations)
        {
            var landing=new Placement(incoming.StableId,0,0,orientation.GameOrientation,orientation.Mask,incoming.PrimaryCategory,orientation.Rotated);
            var all=originals.Append(landing);
            foreach(var vertical in new[]{false,true})
            {
                var space=(bool[,])free.Clone();
                var result=new List<Placement>(originals.Length+1);
                // Long sides first; the alternate sweep keeps even-sized
                // blocks together to avoid breaking pairs on odd-width pages.
                var order=vertical?all.OrderByDescending(p=>(p.Mask.Width|p.Mask.Height)%2==0).ThenByDescending(p=>p.Mask.Width):
                    all.OrderByDescending(p=>p.Mask.Width+p.Mask.Height).ThenByDescending(p=>Math.Min(p.Mask.Width,p.Mask.Height));
                foreach(var p in order)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(!work.Try(InsertWork.Stage.TemplateOrder,1))return Miss();
                    int width=board.Width-p.Mask.Width+1,height=board.Height-p.Mask.Height+1;
                    if(width<=0||height<=0)break;
                    for(int cell=0;cell<width*height;cell++)
                    {
                        if(!work.Try(InsertWork.Stage.LandingProbe,p.Mask.Area))return Miss();
                        int x=vertical?cell/height:cell%width,y=vertical?cell%height:cell/width;
                        bool fits=true;
                        foreach(var c in p.Mask.Cells)if(!space[x+c.X,y+c.Y]){fits=false;break;}
                        if(!fits)continue;
                        foreach(var c in p.Mask.Cells)space[x+c.X,y+c.Y]=false;
                        result.Add(p with{X=x,Y=y});break;
                    }
                }
                if(result.Count!=originals.Length+1)continue;
                // Reassign only equal footprints, never game objects or states.
                // Place as many residents back on their exact old cells as possible.
                var slots=result.Select((p,i)=>(p,i)).ToDictionary(t=>(t.p.X,t.p.Y,t.p.Mask.Signature),t=>t.i);
                var positions=result.Select((p,i)=>(p,i)).ToDictionary(t=>t.p.StableId,t=>t.i,StringComparer.Ordinal);
                foreach(var p in originals)
                {
                    if(!slots.TryGetValue((p.X,p.Y,p.Mask.Signature),out int prior))continue;
                    int current=positions[p.StableId];
                    if(current==prior)continue;
                    var occupant=result[prior];
                    result[current]=occupant with{X=result[current].X,Y=result[current].Y};
                    result[prior]=p;
                    positions[p.StableId]=prior;
                    positions[occupant.StableId]=current;
                }
                var union=new LayoutProblem{Width=board.Width,Height=board.Height,Fixed=board.Fixed,Usable=board.Usable,
                    Items=board.Items.Append(incoming).ToArray(),CategoryOrder=board.CategoryOrder};
                if(work.Try(InsertWork.Stage.Output,result.Count)&&Native34Solver.ValidateLayout(union,result))
                    return new(union,result,new[]{incoming.StableId},true,false,0,1,0){SearchStop="group-remainder"};
            }
        }
        return Miss();
    }
}
