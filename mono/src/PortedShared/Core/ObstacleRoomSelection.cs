namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private Ranked ChooseObstacleRoom(IReadOnlyList<Ranked> ranked,Ranked original)
    {
        var source=ScoreBoard(original.Q);
        var initial=source.FreeGeometry();
        int initialGap=original.M.Middle+source.LeadingSegmentGaps();
        // Neither further pocket hunting nor a tighter pose is useful when the
        // existing rows already leave the requested reusable square.
        if(initial.Square>=4&&initialGap==0)return original;
        int[]? regions=null;int w=_p.Width;
        Ranked best=original;int bestSquare=initial.Square,bestGap=initialGap,bestWide=initial.Wide;
        foreach(var proposal in ranked.Take(96))
        {
            if(proposal.Key==original.Key||proposal.M.Regions>original.M.Regions||proposal.M.Detached>original.M.Detached||
                proposal.M.Mixed>original.M.Mixed||proposal.M.ExtraRows>original.M.ExtraRows+1||
                proposal.M.Landscape>original.M.Landscape)continue;
            var board=ScoreBoard(proposal.Q);var free=board.FreeGeometry();
            if(free.Square<initial.Square||free.Wide<initial.Wide)continue;
            int gap=proposal.M.Middle+board.LeadingSegmentGaps();
            bool squareGain=Math.Min(4,free.Square)>Math.Min(4,initial.Square)&&gap<=initialGap+1;
            bool gapGain=gap+2<=initialGap&&proposal.M.ExtraRows<=original.M.ExtraRows;
            if((!squareGain&&!gapGain)||!SameStaticRegions(proposal.Q))continue;
            if(best==original||free.Square>bestSquare||(free.Square==bestSquare&&(gap<bestGap||
                (gap==bestGap&&free.Wide>bestWide))))
            {best=proposal;bestSquare=free.Square;bestGap=gap;bestWide=free.Wide;}
        }
        return best;

        bool SameStaticRegions(Placement[] candidate)
        {
            regions??=ObstacleRegions();
            // Rank arrays are sorted by stable identity. No candidate earns a
            // room bonus by sending an item to a different disconnected bay.
            for(int i=0;i<candidate.Length;i++)
            {
                var a=original.Q[i];var b=candidate[i];
                if(a.StableId!=b.StableId)return false;
                int region=regions[(a.Y+a.Mask.RawCells[0].Y)*w+a.X+a.Mask.RawCells[0].X];
                foreach(var c in a.Mask.RawCells)if(regions[(a.Y+c.Y)*w+a.X+c.X]!=region)return false;
                foreach(var c in b.Mask.RawCells)if(regions[(b.Y+c.Y)*w+b.X+c.X]!=region)return false;
            }
            return true;
        }
    }

    private LayoutProblem? _obstacleRegionProblem;
    private int[]? _obstacleRegionMap;
    private int[] ObstacleRegions()
    {
        if(_obstacleRegionMap!=null&&ReferenceEquals(_obstacleRegionProblem,_p))return _obstacleRegionMap;
        int w=_p.Width,h=_p.Height;
        var cells=new int[w*h];var queue=new int[cells.Length];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(!_p.Usable[x,y])cells[y*w+x]=-1;
        foreach(var f in _p.Fixed)foreach(var c in f.Mask.RawCells)cells[(f.Y+c.Y)*w+f.X+c.X]=-1;
        int id=0;
        for(int i=0;i<cells.Length;i++)
        {
            if(cells[i]!=0)continue;
            int head=0,tail=0;id++;Mark(i);
            while(head<tail)
            {
                int at=queue[head++],x=at%w,y=at/w;
                if(x>0)Mark(at-1);
                if(x+1<w)Mark(at+1);
                if(y>0)Mark(at-w);
                if(y+1<h)Mark(at+w);
            }
            void Mark(int at){if(cells[at]==0){cells[at]=id;queue[tail++]=at;}}
        }
        _obstacleRegionProblem=_p;
        return _obstacleRegionMap=cells;
    }
}
