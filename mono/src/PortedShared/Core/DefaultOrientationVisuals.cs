using System.Numerics;

namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // These visual refiners deliberately use Value then ordinal Key, NOT the
    // preference tie-break used by final CompareRank. Scan the same complete
    // set instead of constructing/sorting a temporary ordering each time.
    private bool _incrementalBestEnabled=true;
    private List<LayoutPoolKey>? _bestValuePending;
    private int _bestValueCursor;
    private Ranked? _bestValueCached;
    private bool _bestValuePruned;
    private Ranked BestValueThenKey()
    {
        // Before the first removal, dictionary iteration and new-key append
        // order agree. Keep every first Rank in that original order. Once a
        // prune creates free slots, use the original scan for the rest of this
        // session, including all continuation batches and reinsertions.
        if(!_incrementalBestEnabled||!_defaultVisualActive||_bestValuePruned)return BestValueThenKeyOriginal();
        _bestValuePending??=_pool.Keys.ToList();
        while(_bestValueCursor<_bestValuePending.Count)
        {
            var candidate=Rank(_bestValuePending[_bestValueCursor]);_bestValueCursor++;
            int c=_bestValueCached==null?-1:candidate.Value.CompareTo(_bestValueCached.Value);
            if(_bestValueCached==null||c<0||c==0&&LayoutPoolKey.Ordinal.Compare(candidate.Key,_bestValueCached.Key)<0)_bestValueCached=candidate;
        }
        return _bestValueCached??throw new InvalidOperationException("Sequence contains no elements");
    }
    private void InvalidateBestAfterPrune()
    {
        _bestValuePending=null;_bestValueCursor=0;_bestValueCached=null;_bestValuePruned=true;
    }
    private Ranked BestValueThenKeyOriginal()
    {
        Ranked? best=null;
        foreach(var key in _pool.Keys)
        {
            var candidate=Rank(key);
            int c=best==null?-1:candidate.Value.CompareTo(best.Value);
            if(best==null||c<0||c==0&&LayoutPoolKey.Ordinal.Compare(candidate.Key,best.Key)<0)best=candidate;
        }
        return best??throw new InvalidOperationException("Sequence contains no elements");
    }

    // Explicit captured mode only. Insertion and unrestricted arrangement retain
    // the existing seed and ranking paths.
    private double DefaultVisualValue(Placement[] q, Metrics m)
    {
        int H=_p.Height;var board=ScoreBoard(q);var geometry=board.FreeGeometry();
        double obstacle=_obstacleVisualActive?ObstaclePreference(board,geometry,m.Middle):0;
        int freeCount=geometry.Free,maxSquare=geometry.Square,wideArea=geometry.Wide;
        var guns=FilterKnownGuns(q);
        int locked=CountDefaultInterlocked(guns);
        int n=Math.Max(1,q.Length),groups=Math.Max(1,m.Groups.Length);
        double room=freeCount==0?0:(double)wideArea/freeCount;
        double probes=(maxSquare>=2?1:0)+(maxSquare>=3?1:0)+(maxSquare>=4?1:0);
        // Experimental weights; connectivity guardrails remain dominant. No
        // comparison against the incoming layout is used as an admission veto.
        double value=Value(m)-42.0*m.RowDebt/groups-2.4*m.CohortRows/n-1.5*m.Height/H
            -(guns.Length==0?.2:4.0)*room-(guns.Length==0?.1:1.2)*probes
            + DefaultTailDebt(q)+DefaultUniformMixDebt(q)+(guns.Length==0?DefaultGroupShapeDebt(q):0)
            + (guns.Length==0?0:6.0*(guns.Length-locked)/(double)guns.Length+2.0*guns.Average(a=>(double)a.Y/H));
        return _obstacleVisualActive?value+obstacle:value;
    }

    // A connected region can still be an ugly comb: a full horizontal block
    // followed by a thin right-hand tail. Judge the row grid, not connectivity alone.
    private double DefaultGroupShapeDebt(Placement[] q)
    {
        double debt=0;var board=ScoreBoard(q);var work=_defaultVisualWorkspace??=new(this);work.Prepare(q);
        foreach(var group in work.Groups)
        {
            int count=group.Members.Count;
            if(count<2||group.HasGun||!group.Rectangle)continue;
            var mask=group.Mask;int bad=0;
            for(int r=0;r<group.RowYs.Count;r++)
            {
                var row=group.RowBuffers[group.RowYs[r]]!;
                if(r+1<group.RowYs.Count&&row.Count!=group.PerRow)bad+=group.PerRow-row.Count;
                for(int k=0;k<row.Count;k++)if(row[k].X!=row[0].X+k*mask.Width)bad++;
                board.Ignore(row,true);
                for(int x=0;row.Count>=2&&x<row[0].X;x++)if(board.Fits(row,x-row[0].X,0)){debt+=6.0*(row[0].X-x)/_p.Width;break;}
                board.Ignore(row,false);
                if(r>0&&group.RowYs[r]!=group.RowYs[r-1]+mask.Height)bad++;
            }
            debt+=12.0*bad/count;
            int minimumRows=(count+_p.Width/mask.Width-1)/(_p.Width/mask.Width);
            debt+=12.0*Math.Max(0,group.RowYs.Count-minimumRows)*mask.Height/_p.Height;
        }
        // Keep first-appearance group order and every individual floating-point
        // addition. Only the repeated grouping/probe metadata is reused.
        foreach(var group in work.Groups)
        {
            board.Ignore(group.Members,true);
            for(int x=0;x<group.Left;x++)if(board.Fits(group.Members,x-group.Left,0)){debt+=6.0*(group.Left-x)/_p.Width;break;}
            board.Ignore(group.Members,false);
            if(group.Members.Count==1)continue;
            if(!work.SidePocket(group)&&work.CrossesOtherBand(group))debt+=3.0;
        }
        return work.AddDensityDebt(debt);
    }

    // Keep each ordinary type as a complete left-aligned row template. Branch
    // over group widths instead of greedily squeezing a tail into another column.
    // This is an additional bounded proposal path, never a replacement validator.
    private sealed record RegularPath(RegularPath? Previous,Template T,int X,int Y);
    private sealed record RegularPrefix(List<(BigInteger Bits,RegularPath? Path,int Count,double Cost)> Beam,int Probes);
    private static Placement[] MaterializeRegular(RegularPath? path,int count)
    {
        var q=new Placement[count];int offset=count;
        for(var block=path;block!=null;block=block.Previous)
        {
            var items=block.T.Items;offset-=items.Length;
            for(int k=0;k<items.Length;k++)q[offset+k]=items[k] with{X=items[k].X+block.X,Y=items[k].Y+block.Y};
        }
        return q;
    }
    private void DefaultRegularGroupSeeds()
    {
        if(_p.Items.Count==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)||i.Orientations.Count!=1))return;
        var groups=_p.Items.GroupBy(Type,StringComparer.Ordinal).Select(g=>g.OrderBy(i=>i.StableId,StringComparer.Ordinal).ToArray()).ToArray();
        if(groups.Length>8||groups.Any(g=>g.Any(i=>i.Orientations[0].Mask.Area!=i.Orientations[0].Mask.Width*i.Orientations[0].Mask.Height||i.Orientations[0].Mask.Signature!=g[0].Orientations[0].Mask.Signature)))return;
        BigInteger blocked=0;
        foreach(var c in Cells(_p.Fixed))blocked|=BigInteger.One<<(c.Y*_p.Width+c.X);
        for(int y=0;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)if(!_p.Usable[x,y])blocked|=BigInteger.One<<(y*_p.Width+x);
        var orders=new[]{
            groups.OrderByDescending(g=>g.Sum(i=>i.Area)).ThenBy(g=>g[0].ItemId,StringComparer.Ordinal).ToArray(),
            groups.OrderByDescending(g=>g.Sum(i=>i.Area)).ThenBy(g=>g[0].ItemId,StringComparer.Ordinal).ToArray(),
            groups.OrderByDescending(g=>g[0].Area).ThenByDescending(g=>g.Length).ThenBy(g=>g[0].ItemId,StringComparer.Ordinal).ToArray()};
        // Adjacent total-area ranks are often nearly tied; exchanging them lets
        // a tall magazine block establish the width for the shorter group below.
        var variants=new List<LayoutItem[][]>{orders[0],orders[2]};
        for(int k=0;k+1<groups.Length;k++){var order=(LayoutItem[][])orders[1].Clone();(order[k],order[k+1])=(order[k+1],order[k]);variants.Add(order);}
        var rowProbe=_regularRowProbe??=RegularRowProbe.Create(_p.Width,_p.Height);
        // An identical ordered type prefix has the same immutable beam, costs
        // and original logical probes. Preserve the same logical placement-reference cap;
        // only defer their array/Placement allocation until that same Add.
        var prefixes=new Dictionary<string,RegularPrefix>(StringComparer.Ordinal);int references=0;
        foreach(var order in variants)
        {
            string prefix="";
            var beam=new List<(BigInteger Bits,RegularPath? Path,int Count,double Cost)>{(blocked,null,0,0)};
            foreach(var group in order)
            {
                prefix+=Array.IndexOf(groups,group)+",";
                if(prefixes.TryGetValue(prefix,out var saved))
                {
                    beam=saved.Beam;_lastNodes+=saved.Probes;if(beam.Count==0)break;continue;
                }
                int before=_lastNodes;
                var next=new List<(BigInteger Bits,RegularPath? Path,int Count,double Cost)>();var templates=Templates(group,"portrait");
                var cell=group[0].Orientations[0].Mask;
                bool rows=rowProbe!=null&&beam.Count>=8&&templates.Count>=3;
                foreach(var state in beam)
                {
                    var probe=RefillWords(state.Bits,(_p.Width*_p.Height+63)/64);
                    if(rows)rowProbe!.Prepare(probe,cell.Width,Math.Min(group.Length,_p.Width/cell.Width));
                    foreach(var t in templates)
                    {
                        var packed=Pack(t);
                        if(rows)
                        {
                            bool found=rowProbe!.Find(t,cell.Width,cell.Height,group.Length,out int x,out int y,out int probes);_lastNodes+=probes;
                            if(!found)continue;
                            var bits=packed.Bits<<(y*_p.Width+x);var path=new RegularPath(state.Path,t,x,y);
                            next.Add((state.Bits|bits,path,state.Count+t.Items.Length,state.Cost+t.Height+.03*y+.1*x));continue;
                        }
                        var mask=PlacementProbeMask(t);bool placed=false;
                        for(int y=0;y+t.Height<=_p.Height&&!placed;y++)for(int x=0;x+t.Width<=_p.Width;x++)
                        {
                            _lastNodes++;if(!PlacementProbeFits(probe,mask,x,y))continue;
                            var bits=packed.Bits<<(y*_p.Width+x);var path=new RegularPath(state.Path,t,x,y);
                            next.Add((state.Bits|bits,path,state.Count+t.Items.Length,state.Cost+t.Height+.03*y+.1*x));placed=true;break;
                        }
                    }
                }
                // Deterministic bounded beam; identities remain attached to the
                // template, and every completed proposal goes through Add.
                beam=next.OrderBy(a=>a.Cost).ThenBy(a=>a.Bits).Take(96).ToList();
                int count=0;bool bounded=true;
                foreach(var state in beam){if(state.Count>16384-references-count){bounded=false;break;}count+=state.Count;}
                if(bounded){prefixes.Add(prefix,new(beam,_lastNodes-before));references+=count;}
                if(beam.Count==0)break;
            }
            foreach(var state in beam)if(state.Count==_p.Items.Count)Add(MaterializeRegular(state.Path,state.Count),"default:whole-type-regular-grid");
        }
    }

    // A narrow complete group may occupy the side column next to a tall
    // rectangular family. It need not wait for every row of that family to end.
    // This exception never applies to large interleaved food/card groups.
    private bool DefaultSidePocket(Placement[] all,Placement[] group)=>DefaultSidePocketGrouped(all,group,null);
    private bool DefaultSidePocketGrouped(Placement[] all,Placement[] group,IGrouping<string,Placement>[]? families)
    {
        var mask=group[0].Mask;
        if(mask.Area>2||mask.Area!=mask.Width*mask.Height||group.Any(i=>i.Mask.Signature!=mask.Signature))return false;
        int left=group.Min(i=>i.X),right=group.Max(i=>i.X+i.Mask.Width),top=group.Min(i=>i.Y),bottom=group.Max(i=>i.Y+i.Mask.Height);
        return (families??all.GroupBy(Type,StringComparer.Ordinal).ToArray()).Where(g=>g.Key!=Type(group[0])).Any(g=>
            g.Count()>1&&g.All(i=>i.Mask.Area>=6&&i.Mask.Height>=3&&i.Mask.Area==i.Mask.Width*i.Mask.Height)&&
            g.Min(i=>i.Y)<=top&&g.Max(i=>i.Y+i.Mask.Height)>=bottom&&
            (g.Max(i=>i.X+i.Mask.Width)<=left||g.Min(i=>i.X)>=right));
    }

    private void RefineDefaultUpperPockets()
    {
        if(_pool.Count==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)))return;
        var current=BestValueThenKey();
        int scored=0,checks=0;
        var types=current.Q.GroupBy(Type,StringComparer.Ordinal).OrderByDescending(g=>g.Sum(i=>i.Mask.Area)).ThenBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.Key).ToArray();
        foreach(var type in types)
        {
            var a=current.Q.Where(i=>Type(i)==type).ToArray();var mask=a[0].Mask;int top=a.Min(i=>i.Y);
            if(a.Length<2||mask.Area>2||mask.Area!=mask.Width*mask.Height||top<mask.Height||a.Any(i=>i.Mask.Signature!=mask.Signature))continue;
            var rest=current.Q.Where(i=>Type(i)!=type).ToArray();var used=CellsIncludingFixed(rest);
            int left=a.Min(i=>i.X),right=a.Max(i=>i.X+i.Mask.Width);Ranked best=current;
            for(int y=0;y<top;y++)for(int x=0;x+right-left<=_p.Width;x++)
            {
                if(++checks>4096||scored>=64)goto Finished;
                if(!DefaultFits(a,x-left,y-top,used))continue;
                var moved=Move(a,x-left,y-top);
                var candidate=rest.Concat(moved).ToArray();if(!DefaultSidePocket(candidate,moved))continue;
                var candidateKey=MakeLayoutKey(candidate);var m=Measure(candidate,candidateKey);scored++;
                var r=new Ranked{Key=candidateKey,Q=candidate,M=m,Value=DefaultVisualValue(candidate,m)};
                if(CompareRank(r,best)<0)best=r;
            }
            Finished:
            if(best!=current){Add(best.Q,"default:complete-group-upper-pocket",best.Key);current=best;}
            if(checks>4096||scored>=64)return;
        }
    }

    private void RefineDefaultLeftRows()
    {
        if(_pool.Count==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)))return;
        var current=BestValueThenKey();
        var rows=current.Q.GroupBy(i=>(Type(i),i.Y)).OrderBy(g=>g.Key.Y).ThenBy(g=>g.Key.Item1,StringComparer.Ordinal).Select(g=>g.Key).ToArray();
        foreach(var row in rows)
        {
            var a=current.Q.Where(i=>Type(i)==row.Item1&&i.Y==row.Y).OrderBy(i=>i.X).ToArray();var mask=a[0].Mask;
            if(a.Length<2||mask.Area!=mask.Width*mask.Height||a.Any(i=>i.Mask.Signature!=mask.Signature))continue;
            if(a.Where((i,k)=>i.X!=a[0].X+k*mask.Width).Any())continue;
            var ids=a.Select(i=>i.StableId).ToHashSet(StringComparer.Ordinal);var rest=current.Q.Where(i=>!ids.Contains(i.StableId)).ToArray();var used=CellsIncludingFixed(rest);
            var family=current.Q.Where(i=>Type(i)==row.Item1).ToArray();int regions=InstanceComponents(family);
            for(int x=0;x<a[0].X;x++)
            {
                if(!DefaultFits(a,x-a[0].X,0,used))continue;
                var moved=Move(a,x-a[0].X,0);
                if(InstanceComponents(rest.Where(i=>Type(i)==row.Item1).Concat(moved).ToArray())>regions)continue;
                var candidate=rest.Concat(moved).ToArray();var candidateKey=MakeLayoutKey(candidate);var m=Measure(candidate,candidateKey);var r=new Ranked{Key=candidateKey,Q=candidate,M=m,Value=DefaultVisualValue(candidate,m)};
                if(CompareRank(r,current)<0){Add(candidate,"default:type-row-left-settle",r.Key);current=r;}
                break;
            }
        }
    }

    private static int CountDefaultInterlocked(Placement[] guns)
    {
        var locked=new bool[guns.Length];
        for(int a=0;a<guns.Length;a++)for(int b=a+1;b<guns.Length;b++)
        {
            var x=guns[a];var y=guns[b];
            // Require a repeatable same-height, same-row interlock. Bounding-box
            // overlap between staggered or different-height guns is not enough.
            if(x.Mask.Width<=x.Mask.Height&&y.Mask.Width<=y.Mask.Height&&
               Math.Min(x.X+x.Mask.Width,y.X+y.Mask.Width)>Math.Max(x.X,y.X)&&
               x.Y==y.Y && x.Mask.Height==y.Mask.Height)locked[a]=locked[b]=true;
        }
        return locked.Count(v=>v);
    }

    private bool DefaultFits(Placement[] items,int x,int y,HashSet<Cell> used)
    {
        // Same exact cells and bounds as Fits, without allocating nested closures
        // for each trial position in the additional visual-only search.
        for(int i=0;i<items.Length;i++)
        {
            var item=items[i];var cells=item.Mask.Cells;
            for(int c=0;c<cells.Count;c++)
            {
                int xx=x+item.X+cells[c].X,yy=y+item.Y+cells[c].Y;
                if(xx<0||yy<0||xx>=_p.Width||yy>=_p.Height||!_p.Usable[xx,yy]||used.Contains(new Cell(xx,yy)))return false;
            }
        }
        return true;
    }

    private void DefaultVisualSeeds()
    {
        // Reservation cells are construction hints, not problem constraints.
        int free=_usableCount-_fixedArea-_totalArea;
        foreach(bool merge in new[]{false,true})
        {
            var groups=merge?_p.Items.GroupBy(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)?"gun:"+ShapeKey(i):"type:"+Type(i)+"\u001e"+ShapeKey(i),StringComparer.Ordinal)
                .Select(g=>new Family(g.Key,g.OrderBy(i=>i.ItemId,StringComparer.Ordinal).ThenBy(i=>i.StableId,StringComparer.Ordinal).ToArray())).ToArray():_families.ToArray();
            if(merge && groups.Length==_families.Count)continue;
            foreach(int square in new[]{0,2,3,4})
            {
                if(square>_p.Width||square>_p.Height||square*square>free)continue;
                DefaultVisualShelf(groups,merge,square,_p.Width,false);
                DefaultVisualShelf(groups,merge,square,_p.Width,true);
            }
            foreach(int width in new[]{Math.Max(1,_p.Width/2),Math.Max(1,_p.Width-3)})
                DefaultVisualShelf(groups,merge,0,width,false);
        }
    }

    private void DefaultVisualShelf(Family[] families,bool merge,int reserve,int widthCap,bool denseFirst)
    {
        var probe=PlacementProbeBoard(_p.Fixed);var placed=new List<Placement>();
        for(int y=_p.Height-reserve;y<_p.Height;y++)for(int x=_p.Width-reserve;x<_p.Width;x++)
        {
            int at=y*_p.Width+x;if((probe[at>>6]&(1UL<<(at&63)))!=0)return;
            probe[at>>6]|=1UL<<(at&63);
        }
        bool Gun(Family g)=>g.Items[0].Categories.Contains("FIREARM",StringComparer.Ordinal);
        var groups=families.OrderBy(g=>!Gun(g)).ThenBy(g=>!g.Items.Any(Anchor))
            .ThenByDescending(g=>denseFirst?g.Items.Sum(i=>i.Area):g.Items.Max(i=>i.Area))
            .ThenBy(g=>g.Key,StringComparer.Ordinal);
        foreach(var group in groups)
        {
            Template? best=null;int bx=0,by=0;double bestCost=double.PositiveInfinity;
            foreach(var t in Templates(group.Items,"portrait"))
            {
                if(t.Width>widthCap&&t.Items.Length>1)continue;
                var mask=PlacementProbeMask(t);bool found=false;
                for(int y=0;y+t.Height<=_p.Height&&!found;y++)for(int x=0;x+t.Width<=_p.Width;x++)
                {
                    if(!PlacementProbeFits(probe,mask,x,y))continue;
                    double cost=y+0.4*t.Rows+0.05*x+0.03*t.Height;
                    if(cost<bestCost){best=t;bx=x;by=y;bestCost=cost;}
                    found=true;break;
                }
            }
            if(best==null)return;
            var moved=Move(best.Items,bx,by);placed.AddRange(moved);
            MarkProbeItems(probe,moved);
        }
        Add(placed,$"default:merge={merge}:reserve={reserve}:width={widthCap}:dense={denseFirst}");
    }
    private void RefineDefaultInterlocks()
    {
        if(_pool.Count==0)return;
        int checks=0,scored=0;
        for(int pass=0;pass<2;pass++)
        {
            var current=BestValueThenKey();
            Ranked best=current;
            var currentGuns=current.Q.Where(q=>_docs[q.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
            int currentLocked=CountDefaultInterlocked(currentGuns);
            if(currentLocked==currentGuns.Length)return;
            var groups=_p.Items.Where(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal))
                .GroupBy(i=>ShapeKey(i),StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal);
            foreach(var group in groups)
            {
                var members=group.OrderBy(i=>i.ItemId,StringComparer.Ordinal).ThenBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
                if(members.Length<2||members.Length>12)continue;
                var ids=members.Select(i=>i.StableId).ToHashSet(StringComparer.Ordinal);
                var rest=current.Q.Where(q=>!ids.Contains(q.StableId)).ToArray();var used=CellsIncludingFixed(rest);
                foreach(var template in Templates(members,"portrait"))
                {
                    for(int y=0;y+template.Height<=_p.Height;y++)for(int x=0;x+template.Width<=_p.Width;x++)
                    {
                        if(++checks>6000||scored>=64)goto Finished;
                        if(!DefaultFits(template.Items,x,y,used))continue;
                        var candidate=rest.Concat(Move(template.Items,x,y)).ToArray();var key=MakeLayoutKey(candidate);
                        if(_pool.ContainsKey(key))continue;
                        var candidateGuns=candidate.Where(q=>_docs[q.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
                        if(CountDefaultInterlocked(candidateGuns)<=currentLocked)continue;
                        if(!ValidateLayout(_p,candidate))throw new InvalidOperationException("Default interlock refinement produced invalid geometry.");
                        scored++;var m=Measure(candidate,key);var rank=new Ranked{Key=key,Q=candidate,M=m,Value=DefaultVisualValue(candidate,m)};
                        if(CompareRank(rank,best)<0)best=rank;
                    }
                }
            }
            Finished:
            if(best==current)return;
            Add(best.Q,"default:bounded-interlock-refine",best.Key);
            if(checks>6000||scored>=64)return;
        }
    }

    private double DefaultTailDebt(Placement[] placements)
    {
        if(placements.Length==0)return 0;
        int last=placements.Max(q=>q.Y);
        var tail=placements.Where(q=>q.Y==last).ToArray();
        if(tail.Any(q=>_docs[q.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)))return 0;
        int width=tail.Max(q=>q.X+q.Mask.Width)-tail.Min(q=>q.X);
        double leftDebt=width<=_p.Width/2 ? 4.0*tail.Min(q=>q.X)/_p.Width : 0;
        var board=ScoreBoard(placements);board.Ignore(tail,true);
        int gap=0;
        while(board.Fits(tail,0,-gap-1))gap++;
        board.Ignore(tail,false);
        // Interior-hole metrics can favor a floating last row. A small local
        // gap debt prefers contact without overriding type continuity or guns.
        return leftDebt+.25*gap;
    }

    private void RefineDefaultTail()
    {
        if(_pool.Count==0)return;
        var current=BestValueThenKey();
        if(current.Q.Length==0)return;
        int last=current.Q.Max(q=>q.Y);
        var tail=current.Q.Where(q=>q.Y==last).ToArray();
        if(tail.Any(q=>_docs[q.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)))return;
        int left=tail.Min(q=>q.X);
        var ids=tail.Select(q=>q.StableId).ToHashSet(StringComparer.Ordinal);
        var rest=current.Q.Where(q=>!ids.Contains(q.StableId)).ToArray();var used=CellsIncludingFixed(rest);
        for(int x=0;x<=left;x++)
        {
            if(!DefaultFits(tail,x-left,0,used))continue;
            // Settle the whole terminal band, not individual items: retain its
            // row structure and stop at the first occupied/disabled cell.
            int dy=0;
            while(DefaultFits(tail,x-left,dy-1,used))dy--;
            var q=rest.Concat(Move(tail,x-left,dy)).ToArray();var candidateKey=MakeLayoutKey(q);var m=Measure(q,candidateKey);var r=new Ranked{Key=candidateKey,Q=q,M=m,Value=DefaultVisualValue(q,m)};
            if(CompareRank(r,current)<0)Add(q,"default:left-aligned-settled-terminal-band",r.Key);
            break;
        }
    }

    private void RefineDefaultLeftGroups()
    {
        if(_pool.Count==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)))return;
        var current=BestValueThenKey();
        foreach(var type in current.Q.Select(Type).Distinct(StringComparer.Ordinal).OrderBy(t=>t,StringComparer.Ordinal))
        {
            var members=current.Q.Where(i=>Type(i)==type).ToArray();var rest=current.Q.Where(i=>Type(i)!=type).ToArray();var used=CellsIncludingFixed(rest);int left=members.Min(i=>i.X);
            for(int x=0;x<left;x++)
            {
                if(!DefaultFits(members,x-left,0,used))continue;
                var candidate=rest.Concat(Move(members,x-left,0)).ToArray();var candidateKey=MakeLayoutKey(candidate);var m=Measure(candidate,candidateKey);var r=new Ranked{Key=candidateKey,Q=candidate,M=m,Value=DefaultVisualValue(candidate,m)};
                if(CompareRank(r,current)<0){Add(candidate,"default:whole-type-left-settle",r.Key);current=r;}
                break;
            }
        }
    }

    private void RefineDefaultBandOrder()
    {
        if(_pool.Count==0||_p.Fixed.Count!=0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)))return;
        var current=BestValueThenKey();
        if(current.Q.Length<2)return;
        // A cut may not cross an item or split a type. Swapping these complete
        // bands retains every within-type row, pose, and relative position.
        int bottom=current.Q.Max(q=>q.Y+q.Mask.Height);
        var cuts=new List<int>{0};
        for(int y=1;y<bottom;y++)
        {
            if(current.Q.Any(q=>q.Y<y&&q.Y+q.Mask.Height>y))continue;
            if(current.Q.GroupBy(Type,StringComparer.Ordinal).Any(g=>g.Any(q=>q.Y<y)&&g.Any(q=>q.Y>=y)))continue;
            cuts.Add(y);
        }
        cuts.Add(bottom);
        for(int n=0;n+2<cuts.Count;n++)
        {
            int top=cuts[n],middle=cuts[n+1],end=cuts[n+2];
            var upper=current.Q.Where(q=>q.Y>=top&&q.Y<middle).ToArray();var lower=current.Q.Where(q=>q.Y>=middle&&q.Y<end).ToArray();
            if(upper.Length==0||lower.Length==0)continue;
            double above=upper.Sum(q=>q.Mask.Area)/(double)(middle-top),below=lower.Sum(q=>q.Mask.Area)/(double)(end-middle);
            if(below<=above)continue;
            var moved=Move(upper,0,end-middle).Concat(Move(lower,0,top-middle)).ToArray();
            var rest=current.Q.Where(q=>q.Y<top||q.Y>=end).ToArray();
            if(DefaultFits(moved,0,0,Cells(rest)))Add(rest.Concat(moved),"default:complete-dense-band-first");
        }
    }

    private void DefaultGunRepairSeeds()=>DefaultGunRepairSeeds(default);
    private void DefaultGunRepairSeeds(CancellationToken cancellation)
    {
        if(_pool.Count==0)return;
        var current=BestValueThenKey();
        var guns=_p.Items.Where(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
        if(guns.Length<2)return;
        var currentGuns=current.Q.Where(q=>_docs[q.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
        if(CountDefaultInterlocked(currentGuns)==guns.Length)return;
        var others=_p.Items.Where(i=>!i.Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
        // Pair membership and legal masks do not depend on the 24 placement
        // order/reservation variants. Build the exact same chosen blocks once.
        var blocks=new List<Template>();bool failed=false;
        foreach(var group in guns.GroupBy(ShapeKey,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            var chunks=new List<LayoutItem[]>();var leftovers=new List<LayoutItem>();
            foreach(var type in group.GroupBy(i=>i.ItemId,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
            {
                var sorted=type.OrderBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
                int paired=sorted.Length-sorted.Length%2;
                for(int off=0;off<paired;off+=2)chunks.Add(sorted.Skip(off).Take(2).ToArray());
                if(paired<sorted.Length)leftovers.Add(sorted[^1]);
            }
            for(int off=0;off<leftovers.Count;off+=2)chunks.Add(leftovers.Skip(off).Take(2).ToArray());
            foreach(var chunk in chunks)
            {
                cancellation.ThrowIfCancellationRequested();
                var patterns=InterlockRows(chunk);
                if(patterns.Count==0){failed=true;break;}
                // A key is requested only after the two original numeric fields tie.
                Template? best=null;string? bestText=null;
                foreach(var t in patterns)
                {
                    int cmp=best==null?-1:(t.Width*t.Height).CompareTo(best.Width*best.Height);string? text=null;
                    if(cmp==0)cmp=t.Width.CompareTo(best!.Width);
                    if(cmp==0)cmp=StringComparer.Ordinal.Compare(text=PoolKey(t.Items),bestText??=PoolKey(best!.Items));
                    if(cmp<0){best=t;bestText=text;}
                }
                blocks.Add(best!);
            }
            if(failed)break;
        }
        if(failed)return;
        var incomingIds=others.Select(i=>i.StableId).ToArray();
        // Some variants produce identical fixed gun poses. Reuse only a full
        // stable-ID/position/orientation/mask key within this one immutable call.
        // Preserve fixed-array order too, including floating-point tie evaluation.
        // Keep every variant and Add call, including its original generator tag.
        var refills=new Dictionary<string,LayoutResult>(StringComparer.Ordinal);
        // Within this call only the gun arrangement changes. The child items,
        // dimensions, usable mask, original fixed cells and 200000/64 generation
        // budget stay constant. Equal occupied cells generate the same prefix,
        // but every hit is revalidated and reranked under its OWN fixed metadata.
        var prefixes=new Dictionary<BigInteger,RefillPrefix>();int references=0;Native34Solver? previous=null;
        // LINQ eagerly computes ThenBy key selectors; a comparison-key
        // wrapper delays spelling until there really is a primary-key tie.
        var orderKeys=new Dictionary<Template,Lazy<string>>(SmartInventoryArrange.Migration.Compatibility.ManagedReferenceComparer<Template>.Instance);
        Lazy<string> BlockKey(Template t)
        {
            if(!orderKeys.TryGetValue(t,out var k))orderKeys[t]=k=new(()=>PoolKey(t.Items));
            return k;
        }
        var ordinalKey=Comparer<Lazy<string>>.Create((a,b)=>StringComparer.Ordinal.Compare(a.Value,b.Value));
        int variant=0;
        foreach(bool shortFirst in new[]{false,true})foreach(bool singlesLast in new[]{false,true})foreach(bool typeCountFirst in new[]{false,true})foreach(int reserveWidth in new[]{0,1,3})
        {
            cancellation.ThrowIfCancellationRequested();
            if(_startupLimits is {} limits&&limits.Nodes(false)==0)return;
            variant++;
            failed=false;
            var placed=new List<Placement>();var probe=PlacementProbeBoard(_p.Fixed);
            foreach(var block in blocks.OrderBy(t=>singlesLast&&t.Items.Length==1).ThenBy(t=>shortFirst?t.Height:-t.Height).ThenByDescending(t=>typeCountFirst?guns.Count(i=>i.ItemId==Type(t.Items[0])):0).ThenBy(t=>Type(t.Items[0]),StringComparer.Ordinal).ThenBy(BlockKey,ordinalKey))
            {
                var mask=PlacementProbeMask(block);bool found=false;
                for(int y=0;y+block.Height<=_p.Height&&!found;y++)for(int x=0;x+block.Width<=_p.Width-reserveWidth;x++)
                {
                    if(!PlacementProbeFits(probe,mask,x,y))continue;
                    var moved=Move(block.Items,x,y);placed.AddRange(moved);MarkProbeItems(probe,moved);found=true;break;
                }
                if(!found){failed=true;break;}
            }
            if(failed)continue;
            if(CountDefaultInterlocked(placed.ToArray())<CountDefaultInterlocked(currentGuns))continue;
            if(others.Length==0){Add(placed,"default:gun-blocks:"+variant);continue;}
            // Refill around the newly paired guns with the unchanged core, rather
            // than freezing ordinary blockers and declaring the pair impossible.
            string refillKey=PoolKey(placed)+"\u001e"+string.Join("\u001f",placed.Select(q=>q.StableId));
            if(!refills.TryGetValue(refillKey,out var result))
            {
                var fill=new LayoutProblem{Width=_p.Width,Height=_p.Height,Usable=_p.Usable,Fixed=_p.Fixed.Concat(placed).ToArray(),Items=others,CategoryOrder=_p.CategoryOrder};
                var child=new Native34Solver{_runtimeTarget=_runtimeTarget,_wordRefill=true,_startupLimits=_startupLimits,_borrowOwnedSnapshot=_reuseOwnedChildSnapshots,_deferMaterializationEnabled=_deferMaterializationEnabled,_resultOnlyChild=_resultOnlyRefillsEnabled,_reuseWordComparer=_reuseWordComparer};
                using var session=child.CreateInsertionSession(fill,Array.Empty<Placement>(),incomingIds);
                child.ReuseRefillTemplates(previous);
                var cells=new byte[(_p.Width*_p.Height+7)/8];
                foreach(var item in placed)foreach(var cell in item.Mask.Cells){int at=(item.Y+cell.Y)*_p.Width+item.X+cell.X;cells[at>>3]|=(byte)(1<<(at&7));}
                var occupied=new BigInteger(cells,isUnsigned:true);
                if(prefixes.TryGetValue(occupied,out var prefix))result=child.ReplayRefillPrefix(prefix);
                else
                {
                    var progress=AdvanceRefill(session,200000,false,cancellation);_lastNodes+=(int)progress.NewNodes;result=progress.Result;
                    var saved=child.CaptureRefillPrefix(progress,32768-references);
                    if(saved!=null){prefixes.Add(occupied,saved);references+=saved.References;}
                }
                previous=child;refills.Add(refillKey,result);
            }
            if(result.Complete)Add(placed.Concat(result.Placements),"default:gun-blocks-refill:"+variant);
        }
    }

    private void DefaultRectangularRecovery()=>DefaultRectangularRecovery(default);
    private void DefaultRectangularRecovery(CancellationToken cancellation)
    {
        if(_pool.Count!=0)return;
        // Odd-height large blocks aligned across the top can strand too many
        // one-cell strips. Try vertical groupings before accepting no new layout.
        var anchorGroups=_p.Items.Where(i=>!i.Categories.Contains("FIREARM",StringComparer.Ordinal)&&Anchor(i)&&i.Orientations.Count==1)
            .Where(i=>i.Orientations[0].Mask.Area==i.Orientations[0].Mask.Width*i.Orientations[0].Mask.Height && i.Orientations[0].Mask.Height%2==1)
            .GroupBy(i=>i.Orientations[0].Mask.Signature,StringComparer.Ordinal).Where(g=>g.Count()>1&&g.Count()<=8).OrderBy(g=>g.Key,StringComparer.Ordinal);
        foreach(var group in anchorGroups.Take(2))
        {
            var items=group.OrderBy(i=>i.ItemId,StringComparer.Ordinal).ThenBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
            var ids=items.Select(i=>i.StableId).ToHashSet(StringComparer.Ordinal);var others=_p.Items.Where(i=>!ids.Contains(i.StableId)).ToArray();
            foreach(int per in Enumerable.Range(1,items.Length))
            {
                var mask=items[0].Orientations[0].Mask;
                foreach(int left in new[]{0,_p.Width-Math.Min(per,items.Length)*mask.Width}.Distinct())
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(_startupLimits is {} limits&&limits.Nodes(true)==0)return;
                    var anchors=items.Select((i,k)=>At(i,left+k%per*mask.Width,k/per*mask.Height,i.Orientations[0])).ToArray();
                    if(!DefaultFits(anchors,0,0,Cells(_p.Fixed)))continue;
                    if(others.Length==0){Add(anchors,"default:vertical-anchors");continue;}
                    var fill=new LayoutProblem{Width=_p.Width,Height=_p.Height,Usable=_p.Usable,Fixed=_p.Fixed.Concat(anchors).ToArray(),Items=others,CategoryOrder=_p.CategoryOrder};
                    using var session=new Native34Solver{_runtimeTarget=_runtimeTarget,_wordRefill=true,_startupLimits=_startupLimits,_borrowOwnedSnapshot=_reuseOwnedChildSnapshots,_deferMaterializationEnabled=_deferMaterializationEnabled,_resultOnlyChild=_resultOnlyRefillsEnabled,_reuseWordComparer=_reuseWordComparer}.CreateInsertionSession(fill,Array.Empty<Placement>(),others.Select(i=>i.StableId).ToArray());
                    var progress=AdvanceRefill(session,250000,true,cancellation);_lastNodes+=(int)progress.NewNodes;var result=progress.Result;
                    if(result.Complete)Add(anchors.Concat(result.Placements),"default:vertical-anchors-refill:"+per+":"+left);
                }
            }
        }
    }

    private void DefaultUniformRows()
    {
        if(_p.Fixed.Count!=0||_usableCount!=_p.Width*_p.Height||_p.Items.Count==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)||i.Orientations.Count!=1))return;
        var shape=_p.Items[0].Orientations[0].Mask;
        if(shape.Area!=shape.Width*shape.Height||_p.Items.Any(i=>i.Orientations[0].Mask.Signature!=shape.Signature))return;
        var groups=_p.Items.GroupBy(Type,StringComparer.Ordinal).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).ToArray();
        int per=_p.Width/shape.Width;if(per==0)return;
        int required=groups.Sum(g=>(g.Count()+per-1)/per)*shape.Height;
        if(required>_p.Height)return;
        int top=0;var q=new List<Placement>();
        foreach(var group in groups)
        {
            var items=group.OrderBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
            for(int k=0;k<items.Length;k++)q.Add(At(items[k],k%per*shape.Width,top+k/per*shape.Height,items[k].Orientations[0]));
            top+=(items.Length+per-1)/per*shape.Height;
        }
        if(DefaultFits(q.ToArray(),0,0,new HashSet<Cell>()))Add(q,"default:separate-uniform-type-rows");
    }

    private bool? _uniformMixEligible;
    private double DefaultUniformMixDebt(Placement[] q)
    {
        if(_p.Fixed.Count!=0||_usableCount!=_p.Width*_p.Height||q.Length==0)return 0;
        _uniformMixEligible??=!_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)||i.Orientations.Count!=1);
        if(!_uniformMixEligible.Value)return 0;
        // Search and refiners provide complete legal proposals by construction;
        // retained proposals still pass Add. Keep the original diagnostic path.
        if(q.Length!=_p.Items.Count)return DefaultUniformMixDebtOriginal(q);
        var work=_defaultVisualWorkspace??=new(this);work.Prepare(q);return work.UniformMixDebt();
    }
    // Original formula retained intact as the exact test oracle.
    private double DefaultUniformMixDebtOriginal(Placement[] q)
    {
        if(_p.Fixed.Count!=0||_usableCount!=_p.Width*_p.Height||q.Length==0||_p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)||i.Orientations.Count!=1))return 0;
        var shape=q[0].Mask;
        if(shape.Area!=shape.Width*shape.Height||q.Any(i=>i.Mask.Signature!=shape.Signature))return 0;
        int per=_p.Width/shape.Width;
        int needed=q.GroupBy(Type,StringComparer.Ordinal).Sum(g=>(g.Count()+per-1)/per)*shape.Height;
        if(needed>_p.Height)return 0;
        return 5.0*q.GroupBy(a=>a.Y).Sum(g=>Math.Max(0,g.Select(Type).Distinct(StringComparer.Ordinal).Count()-1));
    }

}
