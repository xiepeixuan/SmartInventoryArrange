using SmartInventoryArrange.Core;
using SmartInventoryArrange.Core.BatchRouting;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    private readonly record struct CrossActor(GameItem Item,string[] Tags,string? Category,int Page,int X,int Y,
        Orientation[] Poses,int Units,bool Locked,int Weight);
    private sealed record CrossTrial(CrossPageNativeAdmission Admission,CrossPageLanding[] Moves,CrossPageLanding[] Arrivals,
        InsertInventorySnapshot[] Before,int FixedRevision,NamedTabCaptions.Snapshot? Captions,Page[] Pages,ContentTab[] Tabs,char[] Reasons);

    // Unity's Boehm Mono may return zero for per-thread allocated bytes.
    // Reserve capacity before entering either experiment so the failed P4 +
    // P3 path cannot consume unbounded preparation on large warehouses.
    private bool ExperimentalHeadroom()
    {
        long estimated=360_000;
        foreach(var p in _scope.Pages)
        {
            var shape=p.Grid.inventoryShape;
            estimated+=9_000L*p.Grid.childItems.Count+360L*shape.width*shape.height+
                10_000L*_request.Items.Length;
            if(estimated>1_650_000)return false;
        }
        return true;
    }

    private IEnumerable<int> TryCrossPageBatch(Func<IEnumerable<int>,IEnumerable<int>> collect,Action check,Func<bool> eligible,
        IReadOnlyList<(Landing Landing,char Layer)> legacy,ExperimentalRoutingScratch scratch,ExperimentalCapture capture,Action<bool> complete)
    {
        var route=_request.ContentRoute!;
        int n=_request.Items.Length,np=_scope.Pages.Length;
        if(!route.WholeGestureClaimed||!route.MakeRoom||_scope.Specified||_scope.Facility||
            _scope.Window.childElement is not MachineryPanelRow{searchUsingPriority:false}||
            n is <1 or >CrossPageBoard.MaxRequests||np is <2 or >CrossPageBoard.MaxPages||
            _request.Items.Select(x=>x.Item).Distinct().Count()!=n)yield break;

        var loadedNames=NamedTabCaptions.Read(_scope,includeDefaults:true);
        if(!CanImprove(loadedNames))yield break;
        long setupStart=GC.GetAllocatedBytesForCurrentThread();
        var board=scratch.Board;
        CrossTrial? trial=null;
        // Preserve up to 600ms of P4 across the whole gesture. The remainder
        // includes up to 700ms of released fallback, two batches of 100ms
        // experimental planning and both direct trials on each of two attempts.
        long prior=route.CrossWorkNs;
        if(!board.Reset(np,_scope.Pages.Sum(p=>p.Grid.childItems.Count),n,1_400_000_000+prior))yield break;
        route.CrossAllocated+=GC.GetAllocatedBytesForCurrentThread()-setupStart;
        const long sliceReserve=500_000;
        using(var iterator=collect(Prepare()).GetEnumerator())
        {
            while(true)
            {
                check();
                bool more;
                long start=GC.GetAllocatedBytesForCurrentThread();
                try{more=iterator.MoveNext();}
                catch(OperationCanceledException){throw;}
                catch(Exception ex){MonoLog.Warning("Cross-page plan skipped: "+ex.GetType().Name);yield break;}
                finally
                {
                    route.CrossAllocated+=GC.GetAllocatedBytesForCurrentThread()-start;
                    route.CrossWorkNs=prior+board.Used;
                }
                if(route.CrossAllocated>ExperimentalAllocationLimit-sliceReserve||board.Exhausted)yield break;
                if(!more)break;
                yield return iterator.Current;
            }
        }
        if(trial is not {} selected)yield break;
        check();
        CrossPageReceipt? receipt;
        long commitStart=GC.GetAllocatedBytesForCurrentThread();
        try
        {
            if(selected.Captions!=null&&!selected.Captions.Current(_scope))yield break;
            foreach(var tab in selected.Tabs)tab.AssertCurrent();
            foreach(var page in selected.Pages)page.AssertCurrent();
            long remaining=ExperimentalAllocationLimit-route.CrossAllocated-(GC.GetAllocatedBytesForCurrentThread()-commitStart);
            if(remaining<=0)yield break;
            receipt=TryCommitCrossPageWitnessCore(selected.Admission,selected.Moves,selected.Arrivals,selected.Before,
                selected.FixedRevision,eligible,()=>board.Charge(12_000),remaining,selected.Pages);
        }
        finally
        {
            route.CrossAllocated+=GC.GetAllocatedBytesForCurrentThread()-commitStart;
            route.CrossWorkNs=prior+board.Used;
        }
        if(receipt==null){check();yield break;}
        route.UsedCaptions=selected.Captions?.Captions;
        for(int i=0;i<selected.Arrivals.Length;i++)
        {
            var landing=selected.Arrivals[i];
            int tab=_scope.Pages.Single(p=>ReferenceEquals(p.Grid,landing.To)).Tab;
            char reason=selected.Reasons[i] switch{'B'=>'T','s'=>'S','E'=>'N',var c=>c};
            route.Timing.Selected.Add($"{reason}:{tab}:cross-page");
            // A page selected by both the released and the new content plan
            // does not need a second route receipt; cross-page movement has its own.
            if(!legacy.Any(l=>ReferenceEquals(l.Landing.Incoming.Item.Item,landing.Item)&&
                ReferenceEquals(l.Landing.Page.Target.Grid,landing.To))&&!route.ChangedPages.Contains((tab,reason)))
                route.ChangedPages.Add((tab,reason));
        }
        FinishCrossPageWitness(receipt);
        complete(true);

        IEnumerable<int> Prepare()
        {
            int fixedRevision=FixedRules.Revision;
            var physical=_scope.NativeOrder;
            var names=route.UseNames?loadedNames:null;
            var admission=CrossPageNativeAdmission.Capture(_scope,()=>board.Charge(12_000));
            if(admission==null)yield break;
            var pages=capture.Pages;var indices=capture.Tabs;var trusted=scratch.Trusted;var blank=scratch.Blank;
            var actors=capture.Actors;
            var ids=capture.ActorIds;
            for(int i=0;i<n;i++)
            {
                var q=_request.Items[i];var item=q.Item;
                if(!board.Charge(135_000)||physical.Any(p=>ReferenceEquals(q.Source,p.Grid)))yield break;
                var model=(capture.Arrivals[i]??=new(q,InventoryTransaction.CaptureInsertGeometryModel(item,q.Id,_request.DefaultOrientation),q.Amount)).Model;
                var tags=capture.Tags[i]??=InstanceOrderNative.ReadTypeArray(item);
                ids.Add(item,actors.Count);actors.Add(new(item,tags,Primary(tags),-1,0,0,model.Orientations.ToArray(),q.Amount,false,0));
                if(!board.AddItem(i,-1,q.Amount,model.Orientations[0].Mask,0,0))yield break;
                yield return 0;
            }
            for(int p=0;p<np;p++)
            {
                var page=physical[p];var g=page.Grid;var shape=g.inventoryShape;
                if((long)shape.width*shape.height<=0||(long)shape.width*shape.height>CrossPageBoard.MaxCells||
                    !board.Charge(110_000+2_400L*shape.width*shape.height+26_000L*g.childItems.Count))yield break;
                foreach(var step in capture.Read(p,page,true))yield return step;
                if(!board.AddPage(p,capture.OpenCells[p]!))yield break;
                int matching=0;
                var caption=names?.Names.GetValueOrDefault(page.Tab);
                blank[p]=pages[p].Residents.Length==0&&loadedNames!=null&&
                    NamedTabCatalog.IsDefault(NamedTabCatalog.Normalize(loadedNames.Captions[page.Tab-1]));
                foreach(var item in pages[p].Residents)
                {
                    if(!board.Charge(48_000))yield break;
                    var pose=item.modifiedShape;int x=pose.minX-pages[p].X,y=pose.minY-pages[p].Y;
                    var cells=new List<Cell>();
                    for(int yy=0;yy<pose.globalHeight;yy++)for(int xx=0;xx<pose.globalWidth;xx++)
                        if(pose.Get(pose.minX+xx,pose.minY+yy)!=0)cells.Add(new(xx,yy));
                    if(cells.Count==0)yield break;
                    var mask=new ShapeMask(cells);
                    var tags=InstanceOrderNative.ReadTypeArray(item);
                    if(caption is {Fallback:false}&&caption.Match(item.identifier,tags,item.spritePath)>0)matching++;
                    bool locked=item.contentWindow!=null||item.examineWindow!=null||NativeRules.IsAnchored(item)||
                        RepackProtection.Holds(item)||FixedRules.PreserveGeometry(item)||!admission.AllowsItemMove(item,g,g,()=>board.Charge(12_000));
                    if(!ids.TryAdd(item,actors.Count)||!board.AddItem(actors.Count,p,item.unitCount,mask,x,y))yield break;
                    actors.Add(new(item,tags,Primary(tags),p,x,y,new[]{new Orientation(pose.orientation,mask,false)},
                        item.unitCount,locked,tags.Contains("FIREARM")?3:1));
                    yield return 0;
                }
                trusted[p]=CrossPageBoard.TrustedTitle(matching,pages[p].Residents.Length);
            }
            var room=scratch.Moves;var drop=scratch.Drops;
            var layers=scratch.Layers;
            var taken=capture.Taken;
            var spread=capture.Spread;
            var changedIds=capture.ChangedIds;
            int bestMoveCount=-1;var bestMoves=scratch.BestMoves;var bestDrops=scratch.BestDrops;var bestLayers=scratch.BestLayers;
            CrossPageScore oldScore=default,bestScore=default;
            foreach(var a in actors.Skip(n))
            {
                spread[a.Item.identifier]=spread.GetValueOrDefault(a.Item.identifier)|(1UL<<a.Page);
            }

            for(int i=0;i<n;i++)
            {
                var a=actors[i];
                for(int p=0;p<np;p++)
                {
                    if(!board.Charge(22_000))yield break;
                    var label=names?.Names.GetValueOrDefault(physical[p].Tab);
                    int strength=label is {Fallback:false}?label.Match(a.Item.identifier,a.Tags,a.Item.spritePath):0;
                    scratch.FitAt(i,p)=new('N',strength);
                    yield return 0;
                }
                for(int p=0;p<np;p++)
                {
                    var label=names?.Names.GetValueOrDefault(physical[p].Tab);
                    bool same=indices[p].Index.Count(a.Item.identifier).Instances>0;
                    int exact=scratch.FitAt(i,p).NameStrength;
                    var similar=indices[p].Index.Similarity(a.Tags);
                    scratch.FitAt(i,p)=new(exact==2?(same?'B':'T'):same?'S':exact==1?'T':
                        similar.Suitable?'C':label?.Fallback==true?'F':'N',exact,similar.Ratio);
                }
                for(int p=0;p<np;p++)
                {
                    var f=scratch.FitAt(i,p);
                    if(f.NameStrength==0)continue;
                    int order=0;
                    for(int q=0;q<np;q++)
                        if(scratch.FitAt(i,q).Layer==f.Layer&&scratch.FitAt(i,q).NameStrength==f.NameStrength&&scratch.FitAt(i,q).Ratio<f.Ratio)order++;
                    scratch.FitAt(i,p)=f with{SimilarityOrder=order};
                }
            }
            foreach(var (landing,_) in legacy)
            {
                var id=landing.Incoming.Item.Item.identifier;
                int i=ids[landing.Incoming.Item.Item],p=Array.FindIndex(physical,x=>x.Tab==landing.Page.Target.Tab);
                if(p<0)yield break;
                oldScore=oldScore.Add(scratch.FitAt(i,p),landing.Units,p);
                spread[id]=spread.GetValueOrDefault(id)|(1UL<<p);
            }

            bool BetterRoom(int[] blockers,int count,int p,Orientation o,int x,int y,int i)
            {
                int weight=0,ink=0,moved=0;ulong scope=1UL<<p;
                for(int j=0;j<count;j++)
                {
                    var a=actors[blockers[j]];
                    if(a.Locked||Suitability(a,p)>=3)return false;
                    weight+=a.Weight;ink+=a.Poses[0].Mask.Area;
                }
                if(!board.Capped(scope,weight,ink)||!board.TryTrial())return false;
                try
                {
                    for(int j=0;j<count;j++)
                    {
                        int k=blockers[j];var a=actors[k];var mask=a.Poses[0].Mask;
                        int best=Suitability(a,p),q=-1,u=0,v=0;
                        for(int dst=0;dst<np;dst++)
                        {
                            if(!board.Charge(42_000+2_900L*actors.Count)||dst==p||
                                !board.Capped(scope|(1UL<<dst),weight,ink))continue;
                            int relevance=Suitability(a,dst);
                            if(relevance<=best||!board.Fit(dst,mask,out int u1,out int v1))continue;
                            best=relevance;q=dst;u=u1;v=v1;
                        }
                        if(q<0||!board.Lift(p,mask,a.X,a.Y,k))return false;
                        if(!board.Put(q,mask,u,v,k))
                        {
                            if(!board.Put(p,mask,a.X,a.Y,k))throw new InvalidOperationException("Cross-page scratch restore.");
                            return false;
                        }
                        room[moved++]=new(k,p,q,u,v,0,-1,a.Units);
                        scope|=1UL<<q;
                    }
                    return Evaluate(i,new(i,-1,p,x,y,Array.IndexOf(actors[i].Poses,o),-1,actors[i].Units),moved,scope,weight,ink,0,false);
                }
                finally
                {
                    while(moved>0)
                    {
                        var z=room[--moved];var a=actors[z.Item];var mask=a.Poses[0].Mask;
                        if(!board.Lift(z.To,mask,z.X,z.Y,z.Item)||!board.Put(z.From,mask,a.X,a.Y,z.Item))
                            throw new InvalidOperationException("Cross-page scratch restore.");
                    }
                }
            }

            var blocked=scratch.Blocked;
            for(int i=0;i<n&&board.CanTry;i++)
                for(int p=0;p<np&&board.CanTry;p++)
                {
                    if(!Preferred(scratch.FitAt(i,p).Layer))continue;
                    foreach(var o in actors[i].Poses)
                        for(int y=0;y+o.Mask.Height<=pages[p].H&&board.CanTry;y++)
                            for(int x=0;x+o.Mask.Width<=pages[p].W&&board.CanTry;x++)
                            {
                                int count=board.Obstacles(p,o.Mask,x,y,blocked);
                                if(count>0)
                                {
                                    Array.Sort(blocked,0,count);
                                    BetterRoom(blocked,count,p,o,x,y,i);
                                }
                                yield return 0;
                            }
                }

            for(int k=n;k<actors.Count&&board.CanTry;k++)
            {
                var a=actors[k];int p=a.Page;var mask=a.Poses[0].Mask;
                if(a.Locked||Suitability(a,p)>=3||!_request.Items.Any(i=>i.Item.identifier==a.Item.identifier))continue;
                long source=indices[p].Index.Count(a.Item.identifier).Units;
                long max=source;
                for(int q=0;q<np;q++)max=Math.Max(max,indices[q].Index.Count(a.Item.identifier).Units);
                if(max<=source)continue;
                for(int r=n;r<actors.Count&&board.CanTry;r++)
                {
                    var peer=actors[r];int q=peer.Page;
                    if(!board.Charge(22_000))break;
                    if(q==p||peer.Locked||peer.Item.identifier!=a.Item.identifier||Suitability(a,q)<3||
                        Suitability(a,q)<Suitability(a,p)||indices[q].Index.Count(a.Item.identifier).Units!=max||
                        peer.Item.mayStackItemFunc==null||a.Item.mayStackItemFunc==null)continue;
                    ulong scope=(1UL<<p)|(1UL<<q);
                    if(!board.Capped(scope,a.Weight,mask.Area)||!board.TryTrial()||!board.Lift(p,mask,a.X,a.Y,k))continue;
                    room[0]=new(k,p,q,peer.X,peer.Y,0,r,a.Units);
                    taken.Add(r);taken.Add(k);
                    try{Evaluate(-1,default,1,scope,a.Weight,mask.Area,a.Units,false);}
                    finally
                    {
                        taken.Remove(r);taken.Remove(k);
                        if(!board.Put(p,mask,a.X,a.Y,k))throw new InvalidOperationException("Cross-page scratch restore.");
                    }
                    yield return 0;
                }
            }

            for(int i=0;i<n&&board.CanTry;i++)
            {
                var a=actors[i];
                if(a.Category==null||actors.Skip(n).Any(r=>r.Category==a.Category))continue;
                for(int p=0;p<np&&board.CanTry;p++)
                {
                    if(!blank[p]||Preferred(scratch.FitAt(i,p).Layer)||!board.TryTrial())continue;
                    for(int t=0;t<a.Poses.Length;t++)
                        if(board.Fit(p,a.Poses[t].Mask,out int x,out int y))
                        {
                            Evaluate(i,new(i,-1,p,x,y,t,-1,a.Units),0,1UL<<p,0,0,0,true);
                            break;
                        }
                    yield return 0;
                }
            }
            if(bestMoveCount<0||fixedRevision!=FixedRules.Revision||board.Exhausted)yield break;
            if(names!=null)
                foreach(var (landing,_) in legacy)
                {
                    if(!board.Charge(8_000))yield break;
                    int i=ids[landing.Incoming.Item.Item],j=0;
                    for(;j<n&&bestDrops[j].Item!=i;j++){}
                    if(j==n||!KeepsNameTier(names,actors[i].Item,actors[i].Tags,landing.Page.Target,physical[bestDrops[j].To]))yield break;
                }
            var moves=bestMoves.Take(bestMoveCount).Select(Build).ToArray();var arrivals=bestDrops.Take(n).Select(Build).ToArray();
            var snapshots=moves.Concat(arrivals).SelectMany(m=>new[]{m.From,m.To}).Distinct().Select(g=>new InsertInventorySnapshot(g)).ToArray();
            foreach(var snapshot in snapshots)
            {
                if(!board.Charge(210_000+42_000L*snapshot.Inventory.childItems.Count))yield break;
                foreach(var step in snapshot.Capture(confirm:false))yield return step;
            }
            trial=new(admission,moves,arrivals,snapshots,fixedRevision,loadedNames,pages,indices,bestLayers);

            CrossPageLanding Build(CrossPageMove z)
            {
                var a=actors[z.Item];var o=a.Poses[z.Turn];
                return new(a.Item,z.From<0?_request.Items[z.Item].Source:physical[z.From].Grid,physical[z.To].Grid,z.Units,
                    z.Receiver<0?new Placement(z.From<0?_request.Items[z.Item].Id:"cross:"+a.Item.uniqueId,z.X,z.Y,
                        o.GameOrientation,o.Mask,a.Category??"",o.Rotated):null,z.Receiver>=0?actors[z.Receiver].Item:null);
            }
            int Suitability(CrossActor a,int p)
            {
                var label=names?.Names.GetValueOrDefault(physical[p].Tab);
                if(trusted[p]&&label is {Fallback:false}&&label.Match(a.Item.identifier,a.Tags,a.Item.spritePath)>0)return 5;
                var index=indices[p].Index;
                if(index.Count(a.Item.identifier).Instances>(a.Page==p?1:0))return 4;
                return index.Similarity(a.Tags).Suitable?3:label?.Fallback==true?2:1;
            }
            bool Evaluate(int driver,CrossPageMove forced,int moves,ulong scope,int weight,int ink,int joined,bool empty)
            {
                CrossPageScore score=default;
                int drops=0,area=0;
                try
                {
                    if(driver>=0&&!Place(forced,empty?'E':scratch.FitAt(driver,forced.To).Layer))return false;
                    for(int i=0;i<n;i++)
                    {
                        if(i==driver)continue;
                        bool found=false;CrossPageMove best=default;char layer='N';TabFit rank=default;
                        var a=actors[i];
                        for(int p=0;p<np;p++)
                        {
                            if(!board.Capped(scope|(1UL<<p),weight,ink))continue;
                            var f=scratch.FitAt(i,p);
                            if(empty&&p==forced.To&&a.Category==actors[driver].Category&&!Preferred(f.Layer))f=new('E');
                            if(f.Layer!='E'&&indices[p].Target.Grid.childItems.Count==0&&!blank[p]&&!f.ExplicitTitle)continue;
                            if(found&&Compare(f,rank)<=0)continue;
                            if(!board.Charge(32_000+950L*actors.Count))return false;
                            int receiver=-1;
                            foreach(var peer in pages[p].ByType.GetValueOrDefault(a.Item.identifier)??Array.Empty<GameItem>())
                            {
                                int k=ids[peer];var b=actors[k];
                                if(!board.Charge(12_000))return false;
                                if(b.Locked||taken.Contains(k))continue;
                                bool relocating=false;
                                for(int j=0;j<moves;j++)relocating|=room[j].Item==k;
                                if(relocating||peer.mayStackItemFunc==null||a.Item.mayStackItemFunc==null)continue;
                                receiver=k;break;
                            }
                            if(receiver>=0)
                            {
                                best=new(i,-1,p,0,0,0,receiver,a.Units);found=true;rank=f;layer=f.Layer;continue;
                            }
                            for(int t=0;t<a.Poses.Length;t++)
                                if(board.Fit(p,a.Poses[t].Mask,out int x,out int y))
                                {
                                    best=new(i,-1,p,x,y,t,-1,a.Units);found=true;rank=f;layer=f.Layer;break;
                                }
                        }
                        if(!found||!Place(best,layer))return false;
                    }
                    if(empty&&area*5L<board.Area(forced.To)||!board.Charge(85_000+16_000L*(n+moves)))return false;
                    score=score with{Join=joined};
                    if(score.Both+score.Title<oldScore.Both+oldScore.Title||
                        legacy.Count==n&&(score.CompareTo(oldScore)<=0||!empty&&joined==0&&!score.PrimaryImproves(oldScore))||
                        bestMoveCount>=0&&score.CompareTo(bestScore)<=0)return false;
                    changedIds.Clear();
                    for(int j=0;j<moves;j++)changedIds.Add(actors[room[j].Item].Item.identifier);
                    for(int i=0;i<drops;i++)changedIds.Add(actors[drop[i].Item].Item.identifier);
                    foreach(var key in changedIds)
                    {
                        if(!board.Charge(2_600L*np*(n+moves+1)))return false;
                        ulong now=0;
                        for(int p=0;p<np;p++)
                        {
                            int instances=indices[p].Index.Count(key).Instances;
                            for(int j=0;j<moves;j++)
                            {
                                var m=room[j];
                                if(actors[m.Item].Item.identifier!=key)continue;
                                if(m.From==p)instances--;
                                if(m.To==p&&m.Receiver<0)instances++;
                            }
                            for(int i=0;i<drops;i++)
                                if(drop[i].To==p&&drop[i].Receiver<0&&actors[drop[i].Item].Item.identifier==key)instances++;
                            if(instances>0)now|=1UL<<p;
                        }
                        if(CountPages(now)>Math.Max(1,CountPages(spread.GetValueOrDefault(key))))return false;
                    }
                    bestMoveCount=moves;Array.Copy(room,bestMoves,moves);Array.Copy(drop,bestDrops,drops);Array.Copy(layers,bestLayers,drops);bestScore=score;
                    return true;
                }
                finally
                {
                    while(drops>0)
                    {
                        var z=drop[--drops];
                        if(z.Receiver>=0)taken.Remove(z.Receiver);
                        else if(!board.Lift(z.To,actors[z.Item].Poses[z.Turn].Mask,z.X,z.Y,z.Item))
                            throw new InvalidOperationException("Cross-page scratch restore.");
                    }
                }
                bool Place(CrossPageMove z,char layer)
                {
                    if(z.Receiver>=0)
                    {
                        if(!taken.Add(z.Receiver))return false;
                    }
                    else
                    {
                        var mask=actors[z.Item].Poses[z.Turn].Mask;
                        if(!board.Put(z.To,mask,z.X,z.Y,z.Item))return false;
                        if(layer=='E')area+=mask.Area;
                    }
                    scope|=1UL<<z.To;drop[drops]=z;layers[drops++]=layer;
                    var f=scratch.FitAt(z.Item,z.To);score=score.Add(f with{Layer=layer},z.Units,z.To);
                    return true;
                }
            }
        }
        bool CanImprove(NamedTabCaptions.Snapshot? names)
        {
            var residentCategories=new HashSet<string>(StringComparer.Ordinal);
            bool defaultEmpty=false;
            var votes=new Dictionary<string,long>(StringComparer.Ordinal);
            foreach(var page in _scope.Pages)
            {
                var items=page.Grid.childItems;
                if(items.Count==0)
                {
                    defaultEmpty|=names!=null&&NamedTabCatalog.IsDefault(NamedTabCatalog.Normalize(names.Captions[page.Tab-1]));
                    continue;
                }
                var label=route.UseNames?names?.Names.GetValueOrDefault(page.Tab):null;
                int matching=0;
                votes.Clear();
                foreach(var item in items)
                {
                    var tags=item.itemTypes;
                    if(label is {Fallback:false}&&label.Match(item.identifier,tags,item.spritePath)>0)matching++;
                    if(Primary(tags) is not {} category)continue;
                    residentCategories.Add(category);
                    var shape=item.modifiedShape;
                    // Page image approximate only; final planning uses the exact mask.
                    votes[category]=votes.GetValueOrDefault(category)+(long)shape.globalWidth*shape.globalHeight;
                }
                bool trusted=matching*10L>=items.Count*3L;
                if(votes.Count<2)continue;
                string? dominant=null;long maximum=0;
                foreach(var vote in votes)
                    if(vote.Value>maximum){maximum=vote.Value;dominant=vote.Key;}
                    else if(vote.Value==maximum)dominant=null;
                if(dominant==null)continue;
                foreach(var item in items)
                    if(Primary(item.itemTypes) is {} category&&category!=dominant&&
                        (!trusted||label==null||label.Match(item.identifier,item.itemTypes,item.spritePath)==0))return true;
            }
            return defaultEmpty&&_request.Items.Any(x=>Primary(x.Item.itemTypes) is {} c&&!residentCategories.Contains(c));
        }
        static int Compare(TabFit a,TabFit b)
        {
            static int Rank(TabFit fit)=>fit.NameStrength==2?8:fit.Layer switch{'S'=>7,'T'=>6,'C'=>5,'E'=>4,'s'=>3,'F'=>2,_=>1};
            return (Rank(a),a.NameStrength,a.Ratio).CompareTo((Rank(b),b.NameStrength,b.Ratio));
        }
        static bool Preferred(char layer)=>layer is 'B' or 'T' or 'S' or 'C';
        static string? Primary(IReadOnlyList<string> tags)=>tags.Contains("FIREARM")?"FIREARM":tags.FirstOrDefault();
    }
}
