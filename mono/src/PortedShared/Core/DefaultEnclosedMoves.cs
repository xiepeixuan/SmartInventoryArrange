namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private sealed record EnclosedPlan(string Kind,Placement[] Relative);
    private Placement[] MoveEnclosedWholeGroups(Placement[] original,SpaceGateCounts initial,
        CancellationToken cancellation)
    {
        var board=_spaceGateBoard!;
        var holes=board.EnclosedComponents();
        var current=original;
        var before=initial;
        foreach(var hole in holes)
        {
            cancellation.ThrowIfCancellationRequested();
            var stillEnclosed=board.EnclosedComponents().SelectMany(s=>s).ToHashSet();
            var available=hole.Where(stillEnclosed.Contains).ToHashSet();
            if(available.Count==0)continue;
            var byId=current.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
            Placement[]? best=null;SpaceGateCounts? bestCounts=null;
            (int,int,int,int) bestKey=default;string? bestKind=null;
            foreach(var plan in EnclosedPlans(original,byId))
            {
                int area=plan.Relative.Sum(p=>p.Mask.Area);
                if(area>available.Count)continue;
                int minX=hole.Min(p=>p.X),minY=hole.Min(p=>p.Y);
                int maxX=hole.Max(p=>p.X)-plan.Relative.Max(p=>p.X+p.Mask.Width-1);
                int maxY=hole.Max(p=>p.Y)-plan.Relative.Max(p=>p.Y+p.Mask.Height-1);
                for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(plan.Relative.Any(p=>p.Mask.RawCells.Any(c=>!available.Contains(new(x+p.X+c.X,y+p.Y+c.Y)))))continue;
                    var moved=plan.Relative.ToDictionary(p=>p.StableId,p=>p with {X=p.X+x,Y=p.Y+y},StringComparer.Ordinal);
                    var q=current.Select(p=>moved.TryGetValue(p.StableId,out var z)?z:p).ToArray();
                    if(!ValidateLayout(_p,q))throw new InvalidOperationException("Illegal direct enclosed-hole move.");
                    var counts=MeasureSpaceGate(board,q);
                    if(counts.Enclosed>=before.Enclosed||!SpaceGateBoard.Passes(before,counts,true))continue;
                    var key=(counts.Enclosed,counts.B,counts.A,available.Count-area);
                    int cmp=best==null?-1:key.CompareTo(bestKey);
                    if(cmp>0||(cmp==0&&StringComparer.Ordinal.Compare(plan.Kind,bestKind)>=0))continue;
                    best=q;bestCounts=counts;bestKey=key;bestKind=plan.Kind;
                }
            }
            if(best!=null){current=best;before=bestCounts!;}
            // Candidate measurements overwrite the scratch board. Restore the current winner before the next hole.
            MeasureSpaceGate(board,current,restoreBoard:true);
        }
        return current;
    }

    private IEnumerable<EnclosedPlan> EnclosedPlans(Placement[] original,Dictionary<string,Placement> current)
    {
        foreach(var group in original.GroupBy(p=>Type(_docs[p.StableId]),StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            var members=group.OrderBy(p=>p.Y).ThenBy(p=>p.X).ThenBy(p=>p.StableId,StringComparer.Ordinal)
                .Select(p=>_docs[current[p.StableId].StableId]).ToArray();
            if(members.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)||!i.Orientations.Any(o=>o.GameOrientation==0)))continue;
            foreach(string axis in members.Length==1?new[]{"single"}:new[]{"row","column"})
            {
                int x=0,y=0;var pins=new List<Placement>();
                foreach(var i in members)
                {
                    var o=i.Orientations.First(o=>o.GameOrientation==0);
                    pins.Add(At(i,x,y,o));
                    if(axis=="row")x+=o.Mask.Width;
                    if(axis=="column")y+=o.Mask.Height;
                }
                yield return new(group.Key,pins.ToArray());
            }
        }
    }
}
