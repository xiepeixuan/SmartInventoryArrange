using RowBands = SmartInventoryArrange.Core.RowBandPacking;

namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // Count real beam expansions, not elapsed time. A capped attempt
    // exposes no witness, including one found before reaching the cap.
    private const int RowExpansionLimit=127000;
    private sealed record RowCounts(int H,int F,int Big,int Enclosed,int Unlock,int Floating);
    private sealed record RowLayout(Placement[] Q,RowCounts Counts,bool WholeGroups);

    private static int LayoutHeight(IReadOnlyList<Placement> q)=>q.Count==0?0:q.Max(p=>p.Y+p.Mask.Height);

    private static bool CompactReferencePass(SpaceGateCounts old,SpaceGateCounts next,int width,bool local)
    {
        int dh=old.Height-next.Height,b=next.B-old.B,e=next.Enclosed-old.Enclosed;
        if(dh<0)return false;
        if(dh>0)
        {
            long allowance=(long)width*dh;
            return 2L*b<=allowance&&2L*e<=allowance;
        }
        return local&&b<=0&&e<=0&&(b<0||e<0);
    }

    private static int RowTailSpace(LayoutProblem p,IReadOnlyList<Placement> q)
    {
        int[] right=new int[p.Height];Array.Fill(right,-1);
        int h=0,last=0;
        foreach(var z in q)
        {
            int end=z.Y+z.Mask.Height;
            if(end>h){h=end;last=z.Y;}else if(end==h)last=Math.Min(last,z.Y);
            foreach(var c in z.Mask.RawCells)right[z.Y+c.Y]=Math.Max(right[z.Y+c.Y],z.X+c.X);
        }
        int f=0;
        for(int y=0;y<last;y++)for(int x=right[y]+1;x<p.Width;x++)if(p.Usable[x,y])f++;
        return f;
    }

    private RowCounts BandCounts(Placement[] q,SpaceGateCounts m)=>
        new(m.Height,RowTailSpace(_p,q),m.B,m.Enclosed,m.Unlock,m.Floating);

    private RowLayout? GetRowLayout(SpaceGateBoard board,int cap,int unlock,CancellationToken token)
    {
        var memo=_compactClick!.Memo.Rows;
        var key=(cap,unlock);
        if(memo.TryGetValue(key,out var known))return known;
        var q=SolveRows(board,cap,unlock,token);
        memo.Add(key,q);
        return q;
    }

    private RowLayout? SolveRows(SpaceGateBoard board,int cap,int unlock,CancellationToken token)
    {
        if(_p.Items.Count==0||_p.Width>63||_p.Height>63||board.Types.Length>63)return null;
        var items=_p.Items.Select(i=>new RowBands.Item(i.StableId,Type(i),i.Categories.Contains("FIREARM",StringComparer.Ordinal),
            i.Orientations.Select(o=>new RowBands.Pose(o.GameOrientation,o.Mask.RawCells.Select(c=>new[]{c.X,c.Y}).ToArray())).ToArray())).ToArray();
        var disabled=new List<int[]>();
        for(int y=0;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)if(!_p.Usable[x,y])disabled.Add(new[]{x,y});
        var input=new RowBands.Input(_p.Width,_p.Height,cap,unlock,disabled.ToArray(),items);
        var l=new RowBands.Search(input,RowExpansionLimit,token).Run();
        if(l==null)return null;
        var q=l.Pins.Select(z=>At(_p.Items[z.Id],z.X,z.Y,_p.Items[z.Id].Orientations[z.Pose]))
            .OrderBy(p=>p.StableId,StringComparer.Ordinal).ToArray();
        if(!ValidateLayout(_p,q))throw new InvalidOperationException("Invalid row-band witness.");
        var m=MeasureSpaceGate(board,q);
        var c=BandCounts(q,m);
        if(c.H>cap||(c.H,c.F,c.Enclosed,c.Unlock)!=(l.H,l.F,l.Enclosed,l.Unlock))
            throw new InvalidOperationException("Row-band metrics differ from engine verification.");
        return new(q,c,m.Components.All(n=>n==1));
    }

    private Placement[] ChooseFinalRows(Placement[] r,CancellationToken token)
    {
        var board=_spaceGateBoard!;
        var old=BandCounts(r,MeasureSpaceGate(board,r));
        token.ThrowIfCancellationRequested();
        var trial=GetRowLayout(board,old.H,old.Unlock,token);
        if(trial==null)return r;
        var next=trial.Counts;
        return next.H<=old.H&&next.F<old.F&&next.Enclosed<=old.Enclosed&&next.Big<=old.Big&&
            trial.WholeGroups&&next.Unlock<=old.Unlock&&next.Floating==0?trial.Q:r;
    }
}
