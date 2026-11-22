namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private sealed record CompactPick(Placement[] Q,int H,int Min,int C,double Value,int Rank,int Ordinal,
        SpaceGateCounts Counts,LayoutPoolKey? GeometryKey=null,int LocalRefs=0)
    {
        internal (int,int,double,int,int) Key=>(C,Counts.A+Counts.B,Value,Rank,Ordinal);
    }

    private (int Height,int Minimum) CompactDimensions(Placement[] q)
    {
        int height=0,filled=0;
        foreach(var p in q)
        foreach(var c in p.Mask.RawCells)
        {
            int x=p.X+c.X,y=p.Y+c.Y;
            if((uint)x>=(uint)_p.Width||(uint)y>=(uint)_p.Height)
                throw new InvalidOperationException("Compact candidate outside the board.");
            height=Math.Max(height,y+1);filled++;
        }
        int min=0,capacity=0;
        while(min<_p.Height&&capacity<filled)
        {
            for(int x=0;x<_p.Width;x++)if(_p.Usable[x,min])capacity++;
            min++;
        }
        return(height,min);
    }

    // Hard gates always use this click's original engine #1; a continuation
    // also compares the candidate to the previous actual output.
    private static bool CompactHardPass(SpaceGateCounts a,SpaceGateCounts b)
    {
        if(b.Unlock>a.Unlock||b.Floating>a.Floating)return false;
        for(int i=0;i<a.Components.Length;i++)
            if(b.Components[i]>a.Components[i]||b.Largest[i]<a.Largest[i])return false;
        return true;
    }

    private Placement[] SelectFinalCompact(List<Ranked> ranks,Ranked first,Placement[] finished,Placement[]? previous,
        Placement[] firstReference,CancellationToken token,out bool heldReference)
    {
        var board=_spaceGateBoard!;
        int w=0;
        for(int y=0;y<_p.Height;y++)
        {
            int width=0;
            for(int x=0;x<_p.Width;x++)if(_p.Usable[x,y])width++;
            w=Math.Max(w,width);
        }
        bool exactRankText=UseMonoFastPaths&&UnsignedRankText(_p);
        var anchor=MeasureSpaceGate(board,first.Q);
        var cache=new Dictionary<LayoutPoolKey,CompactPick?>();
        var columns=new Dictionary<string,Placement[]?>(StringComparer.Ordinal);
        CompactPick? best=null,eligibleBest=null;
        int ordinal=0;
        int initialRank=ExistingRankText(finished,ranks,exactRankText);
        var p0=PickUnrestricted(finished,initialRank);
        var basis=previous!=null&&ValidateLayout(_p,previous)?PickUnrestricted(previous,0):p0;
        int lowestH=basis.H;
        var firstCounts=ReferenceEquals(finished,firstReference)?p0.Counts:MeasureSpaceGate(board,firstReference);
        var firstKey=MakeLayoutKey(firstReference);
        var priorKey=previous!=null?MakeLayoutKey(previous):null;

        int Provenance(Placement[] seed)
        {
            var key=MakeLayoutKey(seed);
            return (key.Equals(firstKey)?1:0)|(key.Equals(priorKey)?2:0);
        }
        bool Qualifies(CompactPick p)
        {
            if(p.H<basis!.H&&p.C<basis.C)return true;
            return p.H==basis.H&&(p.LocalRefs&(previous==null?1:2))!=0&&
                (p.Counts.B<basis.Counts.B||p.Counts.Enclosed<basis.Counts.Enclosed);
        }
        (bool First,bool Prior) PassesReferences(CompactPick p)
        {
            bool firstPass=firstKey.Equals(p.GeometryKey)||CompactReferencePass(firstCounts!,p.Counts,w,(p.LocalRefs&1)!=0);
            bool priorPass=previous==null||(p.GeometryKey?.Equals(priorKey)??false)||CompactReferencePass(basis!.Counts,p.Counts,w,(p.LocalRefs&2)!=0);
            return (firstPass,priorPass);
        }
        void Consider(CompactPick p)
        {
            // The unrestricted winner and the admissible winner are separate.
            // The former supplies the original secondary postprocessing seed.
            if(best==null||p.Key.CompareTo(best.Key)<0)best=p;
            if(previous!=null&&!CompactHardPass(basis.Counts,p.Counts))return;
            var passes=PassesReferences(p);
            if(Qualifies(p)&&passes==(true,true)&&
                 (eligibleBest==null||p.Key.CompareTo(eligibleBest.Key)<0))eligibleBest=p;
        }
        CompactPick? Add(Placement[] q,int rank,double? knownValue=null,int localRefs=0,LayoutPoolKey? knownKey=null)
        {
            token.ThrowIfCancellationRequested();
            int order=++ordinal;
            int candidateH=LayoutHeight(q);
            var key=knownKey??MakeLayoutKey(q);
            if(cache.TryGetValue(key,out var cached))
            {
                if(cached==null)return null;
                var duplicate=cached with {Rank=rank,Ordinal=order,LocalRefs=localRefs};
                if(previous==null||CompactHardPass(basis.Counts,duplicate.Counts))
                    lowestH=Math.Min(lowestH,duplicate.H);
                Consider(duplicate);
                return duplicate;
            }
            if(!CompactLayoutValid(q))throw new InvalidOperationException("Invalid compact candidate.");
            var m=MeasureSpaceGate(board,q,false);
            if(!CompactHardPass(anchor,m)){cache[key]=null;return null;}
            if(previous==null||CompactHardPass(basis.Counts,m))lowestH=Math.Min(lowestH,candidateH);
            m=MeasureSpaceGate(board,q);
            var (h,min)=CompactDimensions(q);
            double value=knownValue??DefaultVisualValue(q,Measure(q));
            var pick=new CompactPick(q,h,min,checked(w*h+m.Enclosed+m.Edge),value,rank,order,m,key,localRefs);
            cache[key]=pick;
            Consider(pick);
            return pick;
        }
        CompactPick PickUnrestricted(Placement[] q,int rank)
        {
            var m=MeasureSpaceGate(board,q);
            var (h,min)=CompactDimensions(q);
            double value=DefaultVisualValue(q,Measure(q));
            return new(q,h,min,checked(w*h+m.Enclosed+m.Edge),value,rank,0,m);
        }

        Add(finished,initialRank);
        bool reuseRankKey=UseBoundedCopyFastPaths&&UnsignedRankText(_p);
        for(int i=0;i<ranks.Count;i++)
            Add(ranks[i].Q,i+1,ranks[i].Value,knownKey:reuseRankKey?ranks[i].Key:null);
        if(best==null)throw new InvalidOperationException("No admissible raw compact candidate.");
        var rankedSeed=best.Q;
        Postprocess(finished,false);
        if(!SameLayout(finished,rankedSeed))Postprocess(rankedSeed,false);

        int upper=lowestH-1;  // Snapshot the original candidate table's bound.
        int unlock=previous==null?anchor.Unlock:Math.Min(anchor.Unlock,basis.Counts.Unlock);
        int virtualCount=Math.Max(0,Math.Min(4,lowestH-p0.Min));
        for(int i=0;i<virtualCount;i++)
        {
            var q=SolveVirtualHeight(p0.Min+i,unlock,token);
            if(q==null)continue;
            // Preserve the original metric and board-cache population for
            // the immutable raw candidate. Do not compute replay provenance.
            MeasureSpaceGate(board,q);
            Measure(q);
            Add(q,int.MaxValue);
            Postprocess(q,true);
        }

        // Complete the height-band searches before adding their witnesses
        // and postprocessed candidates, keeping their original order.
        var ready=new List<RowLayout?>();
        for(int h=p0.Min;h<=upper;h++)
        {
            token.ThrowIfCancellationRequested();
            ready.Add(GetRowLayout(board,h,unlock,token));
        }
        foreach(var trial in ready)
        {
            if(trial?.Q is not {} q)continue;
            MeasureSpaceGate(board,q,false);
            Add(q,int.MaxValue);
            Postprocess(q,true);
        }

        var chosen=eligibleBest??basis;
        if(chosen.GeometryKey==null)chosen=chosen with {GeometryKey=MakeLayoutKey(chosen.Q)};
        heldReference=eligibleBest==null&&previous!=null&&!PassesReferences(chosen).First;
        return chosen.Q;

        void Postprocess(Placement[] seed,bool fromVirtual)
        {
            // A local move reached through a virtual, band, or unrelated
            // ranked draft is not a local change to the reference layout.
            int localRefs=fromVirtual?0:Provenance(seed);
            var local=PickUnrestricted(seed,int.MaxValue);
            bool localAdmissible=CompactHardPass(anchor,local.Counts);
            MeasureSpaceGate(board,seed);
            foreach(var plan in PlanWholeColumns(board,seed,token).Take(WholeColumnTrialLimit))
            {
                token.ThrowIfCancellationRequested();
                string overlay=ColumnOverlay(plan.Pins);
                string childKey=plan.ItemId+"@"+overlay;
                if(!columns.TryGetValue(childKey,out var remainder))
                {
                    var remaining=_p.Items.Where(i=>Type(i)!=plan.ItemId).ToArray();
                    remainder=Array.Empty<Placement>();
                    if(remaining.Length>0)
                    {
                        var result=SolveColumnRemainder(plan,overlay,remaining,token);
                        if(result==null)continue; // Not a negative cache entry.
                        remainder=result.Q;
                    }
                    columns[childKey]=remainder;
                }
                if(remainder==null)continue;
                var q=remainder.Concat(plan.Pins).OrderBy(z=>z.StableId,StringComparer.Ordinal).ToArray();
                var added=Add(q,int.MaxValue,localRefs:localRefs);
                if(added!=null&&(!localAdmissible||added.Key.CompareTo(local.Key)<0))
                    {local=added;localAdmissible=true;}
            }

            MeasureSpaceGate(board,local.Q,restoreBoard:true);
            var holes=board.EnclosedComponents();
            foreach(var hole in holes)
            {
                var current=local.Q;
                MeasureSpaceGate(board,current,restoreBoard:true);
                var still=board.EnclosedComponents().SelectMany(h=>h).ToHashSet();
                var available=hole.Where(still.Contains).ToHashSet();
                if(available.Count==0)continue;
                var byId=current.ToDictionary(z=>z.StableId,StringComparer.Ordinal);
                foreach(var plan in EnclosedPlans(current,byId))
                {
                    if(plan.Relative.Sum(z=>z.Mask.Area)>available.Count)continue;
                    int maxX=hole.Max(c=>c.X)-plan.Relative.Max(z=>z.X+z.Mask.Width-1);
                    int maxY=hole.Max(c=>c.Y)-plan.Relative.Max(z=>z.Y+z.Mask.Height-1);
                    for(int y=hole.Min(c=>c.Y);y<=maxY;y++)for(int x=hole.Min(c=>c.X);x<=maxX;x++)
                    {
                        if(plan.Relative.Any(z=>z.Mask.RawCells.Any(c=>!available.Contains(new(x+z.X+c.X,y+z.Y+c.Y)))))continue;
                        var moved=plan.Relative.ToDictionary(z=>z.StableId,z=>z with {X=z.X+x,Y=z.Y+y},StringComparer.Ordinal);
                        var q=current.Select(z=>moved.TryGetValue(z.StableId,out var a)?a:z).ToArray();
                        var added=Add(q,int.MaxValue,localRefs:localRefs);
                        if(added!=null&&(!localAdmissible||added.Key.CompareTo(local.Key)<0))
                            {local=added;localAdmissible=true;}
                    }
                }
            }
        }
    }
}
