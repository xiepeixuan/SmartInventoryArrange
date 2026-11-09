namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private DefaultScoreBoard? _defaultScoreBoard;
    private DefaultScoreBoard ScoreBoard(Placement[] q)
    {
        var board=_defaultScoreBoard;
        if(board==null||!ReferenceEquals(board.Problem,_p))_defaultScoreBoard=board=new(_p);
        board.Prepare(q);return board;
    }
    private double ObstaclePreference(DefaultScoreBoard board,(int Free,int Square,int Wide) free,int middle)
    {
        // A real free square may justify using a side pocket for whole small
        // rows. With equal usable space, prefer rows that start at their own
        // segment edge instead of opening a staircase beside a fixed object.
        // Do not reward trading a leading gap for an equally large enclosed
        // gap just to make one side look flush.
        return 9.0*(board.LeadingSegmentGaps()+middle)/Math.Max(1,_usableCount-_fixedArea)
            -.55*Math.Clamp(free.Square-1,0,5)-.45*free.Wide/Math.Max(1,free.Free);
    }
    // A valid candidate has one owner per occupied cell. Ignoring only the
    // translated row/group is equivalent to rebuilding Cells(fixed + rest),
    // without allocating that set for every possible visual probe.
    private sealed class DefaultScoreBoard
    {
        internal readonly LayoutProblem Problem;
        private readonly int[] _owners,_heights,_histogram,_squares;
        private Placement[]? _prepared;
        private readonly bool[] _ignored;
        private readonly Dictionary<string,int> _ids;
        internal DefaultScoreBoard(LayoutProblem problem)
        {
            Problem=problem;_owners=new int[problem.Width*problem.Height];_heights=new int[problem.Width];_histogram=new int[problem.Width+1];_squares=new int[problem.Width+1];_ignored=new bool[problem.Items.Count+1];
            _ids=problem.Items.Select((item,index)=>(item,index)).ToDictionary(x=>x.item.StableId,x=>x.index+1,StringComparer.Ordinal);
        }
        internal void Prepare(Placement[] q)
        {
            // Solver-owned placement records, masks and arrays are immutable.
            // Every temporary ignored row/group is restored before returning.
            if(ReferenceEquals(_prepared,q))return;_prepared=q;
            Array.Clear(_owners,0,_owners.Length);Array.Clear(_ignored,0,_ignored.Length);
            foreach(var item in Problem.Fixed)foreach(var cell in item.Mask.RawCells)_owners[(item.Y+cell.Y)*Problem.Width+item.X+cell.X]=-1;
            foreach(var item in q){int id=_ids[item.StableId];foreach(var cell in item.Mask.RawCells)_owners[(item.Y+cell.Y)*Problem.Width+item.X+cell.X]=id;}
        }
        internal (int Free,int Square,int Wide) FreeGeometry()
        {
            int W=Problem.Width,H=Problem.Height,freeCount=0,maxSquare=0,wideArea=0;
            Array.Clear(_heights,0,_heights.Length);Array.Clear(_squares,0,_squares.Length);
            for(int y=0;y<H;y++)
            {
                int diagonal=0;
                for(int x=0;x<W;x++)
                {
                    bool free=Problem.Usable[x,y]&&_owners[y*W+x]==0;int previous=_squares[x+1];
                    _squares[x+1]=free?1+Math.Min(diagonal,Math.Min(_squares[x],previous)):0;
                    diagonal=previous;maxSquare=Math.Max(maxSquare,_squares[x+1]);_heights[x]=free?_heights[x]+1:0;if(free)freeCount++;
                }
                int top=0;
                for(int x=0;x<=W;x++)
                {
                    int height=x==W?0:_heights[x];
                    while(top>0&&_heights[_histogram[top-1]]>height)
                    {
                        int i=_histogram[--top],width=top==0?x:x-_histogram[top-1]-1;
                        if(width>=2&&_heights[i]>=2)wideArea=Math.Max(wideArea,width*_heights[i]);
                    }
                    _histogram[top++]=x;
                }
            }
            return(freeCount,maxSquare,wideArea);
        }
        internal int LeadingSegmentGaps()
        {
            int total=0,w=Problem.Width;
            for(int y=0;y<Problem.Height;y++)
            {
                int gap=0;bool started=false;
                for(int x=0;x<w;x++)
                {
                    int owner=_owners[y*w+x];
                    if(owner<0||!Problem.Usable[x,y]){gap=0;started=false;continue;}
                    if(started)continue;
                    if(owner==0){gap++;continue;}
                    total+=gap;started=true;
                }
            }
            return total;
        }
        internal void Ignore(IReadOnlyList<Placement> items,bool value){for(int i=0;i<items.Count;i++)_ignored[_ids[items[i].StableId]]=value;}
        internal bool Fits(IReadOnlyList<Placement> items,int dx,int dy)
        {
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                foreach(var cell in item.Mask.RawCells)
                {
                    int x=dx+item.X+cell.X,y=dy+item.Y+cell.Y;
                    if(x<0||y<0||x>=Problem.Width||y>=Problem.Height||!Problem.Usable[x,y])return false;
                    int owner=_owners[y*Problem.Width+x];if(owner<0||(owner>0&&!_ignored[owner]))return false;
                }
            }
            return true;
        }
    }
}
