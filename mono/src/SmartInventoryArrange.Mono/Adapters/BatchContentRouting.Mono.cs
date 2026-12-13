using System.Threading.Tasks;
using SmartInventoryArrange.Core;
using SmartInventoryArrange.Core.BatchRouting;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    private const int ExperimentalAllocationLimit=2_000_000;
    private const long ExperimentalCommitReserve=4_000_000;
    private sealed class BatchRestored : InvalidOperationException
    {
        internal BatchRestored(Exception cause):base("Experimental batch rollback verified.",cause){}
    }

    private IEnumerable<int> TryWholeBatch(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,
        Func<bool> eligible,Action<Task<InsertPlan>?> track,IReadOnlyList<(Landing Landing,char Layer)> legacy,ExperimentalRoutingScratch scratch,ExperimentalCapture capture,Action<bool> complete)
    {
        var route=_request.ContentRoute!;
        if(!route.BatchRoom||!route.WholeGestureClaimed||!SmartArrangeMonoMod.BatchRoutingReady||_request.Items.Length>BatchPlanner.MaxAtoms||
            _scope.Pages.Length>64||_request.Items.Select(i=>i.Item).Distinct().Count()!=_request.Items.Length)yield break;

        (Landing[] Actions,Choice? Room,InsertInventorySnapshot[] Snapshots,ContentTab[] Tabs,Page[] Pages,
            string[][] Tags,TabFit[][] Fits,int?[] Original,NamedTabCaptions.Snapshot? Captions)? trial=null;

        // Planning has its own ledger. The old path sees the original budget and
        // original request if this path cannot certify the whole batch.
        long workerAllocation=0;
        bool initialized=false;
        long carried=_request.IsGroup?route.PlanningSpent:0;
        IEnumerable<int> Prepare()
        {
            var incoming=new Incoming[_request.Items.Length];
            for(int i=0;i<incoming.Length;i++)
            {
                var item=_request.Items[i];
                incoming[i]=capture.Arrivals[i]??=new(item,
                    InventoryTransaction.CaptureInsertGeometryModel(item.Item,item.Id,_request.DefaultOrientation),item.Amount);
            }
            var geometry=new InsertWork(Math.Max(0,GroupPlanLimit-carried),true,true);
            var tabs=new List<ContentTab>();
            var pages=new List<Page>();
            var receivers=capture.Receivers;
            var offset=new List<int>();
            var captions=route.UseNames?NamedTabCaptions.Read(_scope):null;
            int cells=0;
            foreach(var t in _scope.NativeOrder)
            {
                var g=t.Grid;var area=(long)g.inventoryShape.width*g.inventoryShape.height;
                if(area<=0||area>BatchPlanner.MaxResources-cells||g.childItems.Count>BatchPlanner.MaxResources-cells-area)yield break;
                if(!geometry.For(area,g.childItems.Count).Try(InsertWork.Stage.PagePrelude,g.childItems.Count))yield break;
                offset.Add(cells);cells+=(int)area;
                int index=pages.Count;
                foreach(var step in capture.Read(index,t,false))yield return step;
                tabs.Add(capture.Tabs[index]);pages.Add(capture.Pages[index]);
            }
            foreach(var page in pages)
                foreach(var item in page.Residents)
                {
                    if(cells>=BatchPlanner.MaxResources||!receivers.TryAdd(item,cells))yield break;
                    cells++;
                }
            var planner=scratch.Batch;
            if(!planner.Reset(incoming.Select(i=>i.Units).ToArray(),cells))yield break;
            initialized=true;
            if(carried>0&&!planner.Work.Try(Work.Stage.Input,carried)){route.PlanningSpent=GroupPlanLimit;yield break;}
            var groups=capture.Groups;
            planner.SetGroups(incoming.Select(i=>
            {
                var id=i.Item.QueuedIdentifier;
                if(!groups.TryGetValue(id,out int group))groups.Add(id,group=groups.Count);
                return group;
            }).ToArray());
            var residentGroupPages=new ulong[groups.Count];
            for(int j=0;j<pages.Count;j++)
                foreach(var group in groups)
                    if(tabs[j].Index.Count(group.Key).Instances>0)residentGroupPages[group.Value]|=1UL<<j;
            planner.KeepIncomingGroupTogether(residentGroupPages);
            var fits=new TabFit[incoming.Length][];
            var itemTags=new string[incoming.Length][];
            var lands=capture.Offers;
            var maximum=capture.ReceiverAmounts;
            for(int i=0;i<incoming.Length;i++)
            {
                planner.BeginAtom(i);
                var one=incoming[i];var item=one.Item.Item;var tags=itemTags[i]=capture.Tags[i]??=InstanceOrderNative.ReadTypeArray(item);
                if(!planner.Work.Try(Work.Stage.Rank,3_000+800L*pages.Count,ExperimentalCommitReserve))yield break;
                var ranked=fits[i]=new TabFit[pages.Count];bool hasName=false;
                for(int j=0;j<pages.Count;j++)
                {
                    if(captions!=null&&captions.Names.TryGetValue(tabs[j].Target.Tab,out var name)&&!name.Fallback)
                    {
                        int strength=name.Match(item.identifier,tags);
                        ranked[j]=new('N',strength);hasName|=strength>0;
                    }
                }
                for(int j=0;j<pages.Count;j++)
                {
                    var t=tabs[j];int strength=ranked[j].NameStrength;
                    bool same=t.Index.Count(item.identifier).Instances>0;
                    var score=t.Index.Similarity(tags);
                    bool miscellaneous=captions!=null&&captions.Names.TryGetValue(t.Target.Tab,out var name)&&name.Fallback;
                    ranked[j]=new(strength>0?(same?'B':'T'):same?(hasName?'s':'S'):score.Suitable?'C':miscellaneous?'F':'N',
                        strength,strength>0?score.Ratio:0m);
                }
                for(int j=0;j<pages.Count;j++)
                {
                    var f=ranked[j];
                    if(f.NameStrength!=0)ranked[j]=f with{SimilarityOrder=ranked.Count(x=>x.Layer==f.Layer&&
                        x.NameStrength==f.NameStrength&&x.Ratio<f.Ratio)};
                }
                for(int j=0;j<pages.Count;j++)
                {
                    var page=pages[j];var grid=page.Target.Grid;
                    if(!planner.Work.Try(Work.Stage.NativeProbes,2_000,ExperimentalCommitReserve))yield break;
                    if(!grid.MayHaveValidInventorySlot(item))continue;
                    foreach(var receiver in page.ByType.GetValueOrDefault(item.identifier)??Array.Empty<GameItem>())
                    {
                        if(!planner.Work.Try(Work.Stage.NativeProbes,1_000,ExperimentalCommitReserve))yield break;
                        if(receiver.mayStackItemFunc!=null&&item.mayStackItemFunc!=null)
                        {
                            int resource=receivers[receiver],cap=Math.Max(maximum.GetValueOrDefault(receiver),one.Units);
                            maximum[receiver]=cap;planner.ReceiverCapacity(resource,cap);
                            if(!planner.AddOffer(j,ranked[j],0,0,0,resource,new[]{resource},ExperimentalCommitReserve))yield break;
                            lands.Add(new(page,one,one.Units,null,receiver));
                        }
                        yield return 0;
                    }
                    int offers=0;
                    foreach(var o in one.Model.Orientations)
                    {
                        for(int y=0;y+o.Mask.Height<=page.H&&offers<6;y++)
                        for(int x=0;x+o.Mask.Width<=page.W&&offers<6;x++)
                        {
                            if(!planner.Work.Try(Work.Stage.NativeProbes,360+90L*o.Mask.Area,ExperimentalCommitReserve))yield break;
                            var maskCells=o.Mask.Cells;
                            bool vacant=true;
                            for(int m=0;m<maskCells.Count;m++)
                            {
                                var c=maskCells[m];
                                if(!page.Free[x+c.X,y+c.Y]){vacant=false;break;}
                            }
                            if(vacant)
                            {
                                var pose=new Placement(one.Item.Id,x,y,o.GameOrientation,o.Mask,one.Model.PrimaryCategory,o.Rotated);
                                if(!GeometricOffer(planner,scratch,ranked[j],j,o,offset[j],page.W,x,y))yield break;
                                lands.Add(new(page,one,one.Units,pose,null));offers++;
                            }
                            yield return 0;
                        }
                    }
                }
            }
            if(!planner.Work.Try(Work.Stage.Input,geometry.Used,ExperimentalCommitReserve))yield break;
            planner.Search(default,null,cancelled:()=>route.StopToken.IsCancellationRequested);
            if(planner.Exhausted||planner.Truncated||planner.Work.Stopped)yield break;
            var selected=new Landing?[incoming.Length];
            for(int i=0;i<selected.Length;i++)if(planner.BestActions[i]>=0)selected[i]=lands[planner.BestActions[i]];
            var missing=Enumerable.Range(0,incoming.Length).Where(i=>selected[i]==null).ToArray();
            Choice? room=null;
            if(missing.Length!=0)
            {
                if(!route.MakeRoom)yield break;
                var bestPages=Enumerable.Range(0,pages.Count).Where(j=>missing.All(i=>fits[i][j].Layer is 'B' or 'T' or 'S' or 's' or 'C'))
                    .OrderByDescending(j=>missing.Aggregate(default(Rank),(r,i)=>r.Add(incoming[i].Units,fits[i][j]))).Take(2);
                bool CanKeepTogether(int atom,int page)
                {
                    if(fits[atom][page].ExplicitTitle)return true;
                    var mask=residentGroupPages[planner.GroupOf(atom)];
                    if(mask!=0&&(mask&(1UL<<page))==0)return false;
                    for(int i=0;i<selected.Length;i++)
                        if(selected[i] is {} other&&other.Page!=pages[page]&&planner.GroupOf(i)==planner.GroupOf(atom)&&
                            !fits[i][pages.IndexOf(other.Page)].ExplicitTitle)return false;
                    return true;
                }
                foreach(int j in bestPages)
                {
                    var page=pages[j];var grid=page.Target.Grid;
                    if(!missing.All(i=>CanKeepTogether(i,j)))continue;
                    if(!missing.All(i=>grid.MayHaveValidInventorySlot(incoming[i].Item.Item)))continue;
                    if(!planner.Work.Try(Work.Stage.PageRoom,85_000+9_000L*page.Residents.Length+310L*page.W*page.H,ExperimentalCommitReserve))yield break;
                    // Geometry protection is stricter for this experimental path
                    // than the old Smart-mode resident selection.
                    foreach(var step in InventoryTransaction.LightInsertPage.Steps(grid,true,v=>page.Light=v))yield return step;
                    var light=page.Light!;
                    var source=light.Problem;
                    var reserved=selected.Where(l=>l!=null&&l.Page==page&&l.Pose!=null).Select(l=>l!.Pose!);
                    var board=new LayoutProblem{Width=source.Width,Height=source.Height,Usable=source.Usable,
                        Items=source.Items,Fixed=source.Fixed.Concat(reserved).ToArray()};
                    var wanted=missing.Select(i=>incoming[i]).ToArray();
                    long allowance=Math.Min(planner.Work.Remaining-ExperimentalCommitReserve,
                        InsertBudgetTable.Get(page.Usable,pages.Count).EquivalentMs*1_000_000L);
                    if(allowance<=0)yield break;
                    var meter=new InsertWork(allowance,true,true);
                    var (task,allocation)=BatchLocalPlan(board,light.Originals,wanted.Select(i=>i.Model).ToArray(),route.StopToken,meter);
                    track(task);
                    while(!task.IsCompleted){check();yield return 0;}
                    track(null);
                    long measured=allocation();
                    workerAllocation+=measured;
                    var plan=task.GetAwaiter().GetResult();
                    if(!planner.Work.Try(Work.Stage.PageRoom,meter.Used,ExperimentalCommitReserve)||meter.BudgetStopped)yield break;
                    if(!plan.Complete||plan.IncomingIds.Length!=wanted.Length)continue;
                    var choice=new Choice(page,plan,wanted,j,null);
                    if(choice.ActualMoved>2)continue;
                    var poses=plan.Placements.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
                    if(wanted.Any(i=>!poses.ContainsKey(i.Item.Id)))continue;
                    foreach(int i in missing)selected[i]=new(page,incoming[i],incoming[i].Units,poses[incoming[i].Item.Id],null);
                    room=choice;break;
                }
            }
            if(selected.Any(l=>l==null))yield break;
            var actions=selected.Select(l=>l!).ToArray();
            // An explicit name may bypass the group constraint during search.
            // Do not adopt a new split that the released direct plan would not
            // make. The unmodified legacy request remains available below.
            var baseline=(ulong[])residentGroupPages.Clone();
            var candidate=(ulong[])residentGroupPages.Clone();
            int baselineTitles=0,candidateTitles=0;
            foreach(var (landing,_) in legacy)
            {
                if(!planner.Work.Try(Work.Stage.Verify,9_000,ExperimentalCommitReserve))yield break;
                int atom=Array.FindIndex(incoming,x=>ReferenceEquals(x.Item.Item,landing.Incoming.Item.Item));
                if(atom<0)yield break;
                int page=tabs.FindIndex(x=>x.Target.Tab==landing.Page.Target.Tab);
                if(page<0||!KeepsNameTier(captions,landing.Incoming.Item.Item,itemTags[atom],landing.Page.Target,actions[atom].Page.Target))yield break;
                baseline[planner.GroupOf(atom)]|=1UL<<page;
                if(fits[atom][page].ExplicitTitle)baselineTitles+=landing.Units;
            }
            for(int i=0;i<actions.Length;i++)
            {
                int page=pages.IndexOf(actions[i].Page);
                candidate[planner.GroupOf(i)]|=1UL<<page;
                if(fits[i][page].ExplicitTitle)candidateTitles+=actions[i].Units;
            }
            if(candidateTitles<baselineTitles)yield break;
            for(int i=0;i<candidate.Length;i++)
                if((candidate[i]&(candidate[i]-1))!=0&&
                    (candidate[i]&~baseline[i])!=0&&CountPages(candidate[i])>CountPages(baseline[i]))yield break;

            var snapshots=actions.Select(l=>l.Incoming.Item.Source).Concat(actions.Select(l=>l.Page.Target.Grid))
                .Distinct().Select(g=>new InsertInventorySnapshot(g)).ToArray();
            foreach(var snapshot in snapshots)
            {
                if(!planner.Work.Try(Work.Stage.Verify,50_000+9_000L*snapshot.Inventory.childItems.Count,1_000_000))yield break;
                foreach(var step in snapshot.Capture(confirm:false))yield return step;
            }
            var original=new int?[incoming.Length];
            for(int i=0;i<original.Length;i++)
            {
                if(!planner.Work.Try(Work.Stage.Verify,5_000,1_000_000))yield break;
                var slot=GroupPlacementGuard.Predict(_scope.Owner,incoming[i].Item.Item);
                var grid=slot?.numTransfer>0?slot.targetItem?.parentInventory??slot.inventory:null;
                original[i]=_scope.Pages.FirstOrDefault(p=>ReferenceEquals(p.Grid,grid))?.Tab;
                yield return 0;
            }
            trial=(actions,room,snapshots,tabs.ToArray(),pages.ToArray(),itemTags,fits,original,captions);
        }

        long allocated=0;
        using(var steps=collect(Prepare()).GetEnumerator())
        {
            while(true)
            {
                check();
                bool more;
                long before=GC.GetAllocatedBytesForCurrentThread();
                try{more=steps.MoveNext();}
                catch(OperationCanceledException){throw;}
                catch(Exception ex){MonoLog.Warning("Experimental batch preparation skipped: "+ex.GetType().Name);yield break;}
                finally
                {
                    if(_request.IsGroup&&initialized)route.PlanningSpent=Math.Max(route.PlanningSpent,scratch.Batch.Work.Used);
                }
                allocated+=GC.GetAllocatedBytesForCurrentThread()-before;
                if(route.CrossAllocated+allocated+workerAllocation>ExperimentalAllocationLimit-500_000)yield break;
                if(!more)break;
                yield return steps.Current;
            }
        }
        if(trial is not {} t)yield break;
        check();
        long confirmStart=GC.GetAllocatedBytesForCurrentThread();
        if(t.Captions!=null&&!t.Captions.Current(_scope))yield break;
        if(t.Actions.Any(a=>!GeneralHelper.MayPlayerInsertInto(a.Page.Target.Grid)||
            !a.Page.Target.Grid.MayHaveValidInventorySlot(a.Incoming.Item.Item)))yield break;
        foreach(var tab in t.Tabs)tab.AssertCurrent();
        foreach(var page in t.Actions.Select(a=>a.Page).Distinct())page.AssertCurrent();
        t.Room?.Page.Light?.AssertCurrent();
        for(int i=0;i<t.Actions.Length;i++)
            if(!t.Tags[i].SequenceEqual(t.Actions[i].Incoming.Item.Item.itemTypes as IReadOnlyList<string>??Array.Empty<string>()))yield break;
        var experiment=_request with{Undo=new InsertUndo{SuppressPublication=_request.Undo.SuppressPublication}};
        var operation=new ClosedInsertOperation(experiment){Plan=t.Room?.Plan};
        long remainingBytes=ExperimentalAllocationLimit-route.CrossAllocated-allocated-workerAllocation-
            (GC.GetAllocatedBytesForCurrentThread()-confirmStart);
        if(remainingBytes<=0)yield break;
        try{operation.Commit(t.Actions,t.Room,t.Snapshots,eligible,experimentalBytes:remainingBytes); }
        catch(BatchRestored){check();yield break;}
        for(int i=0;i<t.Actions.Length;i++)
        {
            var action=t.Actions[i];var target=action.Page.Target;
            int rank=Array.IndexOf(t.Pages,action.Page);
            char layer=t.Fits[i][rank].Layer switch{'B'=>'T','s'=>'S',var l=>l};
            route.Received(target.Grid,false);
            route.AcceptedUnits+=action.Units;
            route.Timing.Selected.Add($"{layer}:{target.Tab}:batch");
            if(t.Original[i]!=target.Tab&&!route.ChangedPages.Contains((target.Tab,layer)))route.ChangedPages.Add((target.Tab,layer));
        }
        route.UndoSealed=true;route.UsedCaptions=t.Captions?.Captions;
        CompleteRouting(route,experiment,true);
        complete(true);
    }

    private static bool GeometricOffer(BatchPlanner planner,ExperimentalRoutingScratch scratch,TabFit fit,int page,
        Orientation orientation,int offset,int width,int x,int y)
    {
        var mask=orientation.Mask.Cells;
        var resources=scratch.ClaimStorage(mask.Count);
        for(int k=0;k<mask.Count;k++)
        {
            var cell=mask[k];
            resources[k]=offset+(y+cell.Y)*width+x+cell.X;
        }
        return planner.AddOffer(page,fit,x,y,orientation.GameOrientation,-1,resources.AsSpan(0,mask.Count),ExperimentalCommitReserve);
    }

    private static int CountPages(ulong bits)
    {
        int count=0;
        for(;bits!=0;bits&=bits-1)count++;
        return count;
    }

    private static (Task<InsertPlan> Task,Func<long> Allocation) BatchLocalPlan(LayoutProblem board,Placement[] originals,
        LayoutItem[] items,System.Threading.CancellationToken stop,InsertWork meter)
    {
        long allocation=0;
        var task=GameWork.Run(token=>
        {
            long start=GC.GetAllocatedBytesForCurrentThread();
            try{return InsertPlanner.Plan(board,originals,items,
                ()=>token.IsCancellationRequested||stop.IsCancellationRequested,250000,null,InsertPlanner.Pass.LocalOnly,meter.For(board,items.Length));}
            finally{allocation=GC.GetAllocatedBytesForCurrentThread()-start;}
        });
        return (task,()=>allocation);
    }
}
