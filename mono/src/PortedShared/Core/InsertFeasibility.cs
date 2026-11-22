namespace SmartInventoryArrange.Core;

// Reject only a proof of impossibility on a relaxation of the legal layout.
// Ignore movable occupancy, every native placement rule, and collisions
// between different incoming shapes (keeping these could only reduce choices).
internal sealed class InsertFeasibility
{
    private readonly bool[,] _open;
    private readonly ulong[]? _rows;
    private readonly int _w,_h,_rowRun,_colRun;
    internal int FreeAfterResidents {get;}
    internal InsertFeasibility(LayoutProblem board,IReadOnlyList<Placement> residents)
    {
        _w=board.Width;_h=board.Height;
        _open=(bool[,])board.Usable.Clone();
        foreach(var f in board.Fixed)
            foreach(var c in f.Mask.RawCells)_open[f.X+c.X,f.Y+c.Y]=false;
        _rows=_w<=64?new ulong[_h]:null;
        int available=0;var vertical=new int[_w];
        for(int y=0;y<_h;y++)
        {
            int horizontal=0;
            for(int x=0;x<_w;x++)
            {
                if(!_open[x,y]){horizontal=0;vertical[x]=0;continue;}
                available++;
                if(_rows!=null)_rows[y]|=1UL<<x;
                _rowRun=Math.Max(_rowRun,++horizontal);
                _colRun=Math.Max(_colRun,++vertical[x]);
            }
        }
        FreeAfterResidents=available-residents.Sum(r=>r.Mask.Area);
    }

    internal bool AnyIncoming(IReadOnlyList<LayoutItem> incoming)
        =>incoming.Any(i=>i.Area<=FreeAfterResidents&&i.Orientations.Any(o=>Count(o.Mask,1)!=0));

    // Count DISTINCT (mask,origin) placements up to the number needed. Copies
    // with the same legal mask set must occupy distinct such placements even
    // when their state, identity or game orientation codes differ.
    internal bool CouldPlace(LayoutItem[] required)
    {
        if(required.Any(i=>i.Orientations.Count==0))return false;
        var identical=required.GroupBy(i=>string.Join("|",i.Orientations.Select(o=>o.Mask.Signature)
            .Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal)),StringComparer.Ordinal);
        foreach(var group in identical)
        {
            int left=group.Count();
            foreach(var o in group.First().Orientations.GroupBy(o=>o.Mask.Signature,StringComparer.Ordinal).Select(g=>g.First()))
            {
                left-=Count(o.Mask,left);
                if(left==0)break;
            }
            if(left!=0)return false;
        }
        return true;
    }

    private int Count(ShapeMask shape,int limit)
    {
        int maxX=_w-shape.Width,maxY=_h-shape.Height;
        if(maxX<0||maxY<0||shape.Area==shape.Width*shape.Height&&(shape.Width>_rowRun||shape.Height>_colRun))return 0;
        int hits=0;
        if(_rows!=null)
        {
            ulong startRange=maxX==63?ulong.MaxValue:(1UL<<(maxX+1))-1;
            for(int y=0;y<=maxY;y++)
            {
                ulong starts=startRange;
                foreach(var c in shape.RawCells)
                {
                    starts&=_rows[y+c.Y]>>c.X;
                    if(starts==0)break;
                }
                while(starts!=0)
                {
                    if(++hits==limit)return limit;
                    starts&=starts-1;
                }
            }
        }
        else
        {
            for(int y=0;y<=maxY;y++)for(int x=0;x<=maxX;x++)
            {
                bool fits=true;
                foreach(var c in shape.RawCells)if(!_open[x+c.X,y+c.Y]){fits=false;break;}
                if(fits&&++hits==limit)return hits;
            }
        }
        return hits;
    }
}
