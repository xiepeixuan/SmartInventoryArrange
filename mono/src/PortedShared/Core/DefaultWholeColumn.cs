namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private const int WholeColumnTrialLimit=4;

    private sealed record WholeColumnPlan(string ItemId,int Start,int Height,int StripLength,Placement[] Pins);
    private sealed record WholeColumnPick(Placement[] Q,SpaceGateCounts Counts,double Value,int Ordinal)
    {
        internal (int,int,int,double,int) Key=>(Counts.A,Counts.Enclosed,Counts.B,Value,Ordinal);
    }

    // Called after space-gate selection. Search denial is distinct from a
    // solved-but-empty memo outcome; in the former case do not cache the pass.
    private Placement[] SelectWholeColumn(Placement[] original,SpaceGateCounts baseline,
        CancellationToken cancellation,out SpaceGateCounts? selectedCounts)
    {
        var board=_spaceGateBoard!;
        var plans=PlanWholeColumns(board,original,cancellation);
        int trials=0;
        WholeColumnPick? best=null;
        foreach(var plan in plans.Take(WholeColumnTrialLimit))
        {
            cancellation.ThrowIfCancellationRequested();
            int ordinal=trials++;
            var remaining=_p.Items.Where(i=>Type(i)!=plan.ItemId).ToArray();
            IReadOnlyList<Placement> remainder=Array.Empty<Placement>();
            if(remaining.Length>0)
            {
                var reduced=SolveColumnRemainder(plan,null,remaining,cancellation);
                if(reduced?.Q is not {} q0)continue;
                remainder=q0;
            }
            var q=remainder.Concat(plan.Pins).OrderBy(p=>p.StableId,StringComparer.Ordinal).ToArray();
            if(!ValidateLayout(_p,q))throw new InvalidOperationException("Invalid whole-column candidate.");
            var counts=MeasureSpaceGate(board,q);
            if(!SpaceGateBoard.Passes(baseline,counts)||counts.Edge>=baseline.Edge)continue;
            var pick=new WholeColumnPick(q,counts,DefaultVisualValue(q,Measure(q)),ordinal);
            if(counts.A==0&&counts.B==0){best=pick;break;}
            if(best==null||pick.Key.CompareTo(best.Key)<0)best=pick;
        }
        selectedCounts=best?.Counts;
        return best?.Q??original;
    }
    private WholeColumnPlan[] PlanWholeColumns(SpaceGateBoard board,Placement[] original,CancellationToken cancellation)
    {
        int x=_p.Width-1;
        var strips=board.StrictRightStrips(original);
        var positions=original.ToDictionary(q=>q.StableId,StringComparer.Ordinal);
        var plans=new List<WholeColumnPlan>();
        foreach(var group in _p.Items.GroupBy(Type,StringComparer.Ordinal))
        {
            cancellation.ThrowIfCancellationRequested();
            var members=group.OrderBy(i=>positions[i.StableId].Y).ThenBy(i=>positions[i.StableId].X)
                .ThenBy(i=>i.StableId,StringComparer.Ordinal)
                .Select(i=>(Item:i,Direction:i.Orientations.FirstOrDefault(o=>o.GameOrientation==0))).ToArray();
            if(members.Any(m=>m.Direction?.Mask.Width!=1 || m.Item.Categories.Contains("FIREARM",StringComparer.Ordinal)))continue;
            long height=members.Sum(m=>(long)m.Direction!.Mask.Height);
            foreach(var strip in strips.OrderBy(s=>Math.Abs(height-s.Length)).ThenBy(s=>s.Start))
            {
                if(height>_p.Height-strip.Start)continue;
                var pins=new List<Placement>();int y=strip.Start;
                foreach(var m in members){pins.Add(At(m.Item,x,y,m.Direction!));y+=m.Direction!.Mask.Height;}
                if(Cells(pins).Any(c=>!_p.Usable[c.X,c.Y]))continue;
                // At most one trial per ItemId: nearest legal strip, then uppermost.
                plans.Add(new(group.Key,strip.Start,(int)height,strip.Length,pins.ToArray()));
                break;
            }
        }
        return plans.OrderBy(t=>Math.Abs(t.Height-t.StripLength))
            .ThenBy(t=>t.ItemId,StringComparer.Ordinal).ToArray();
    }
}
