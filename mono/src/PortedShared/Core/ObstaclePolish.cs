namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private ObstaclePolishBoard? _obstaclePolishBoard;
    private ObstaclePolishBoard PrepareObstaclePolishBoard(Placement[] layout)
    {
        if(_obstaclePolishBoard==null||!ReferenceEquals(_obstaclePolishBoard.Problem,_p))
            _obstaclePolishBoard=new(_p);
        _obstaclePolishBoard.Prepare(layout);
        return _obstaclePolishBoard;
    }

    private Placement[] PolishObstacleLayout(Placement[] original,int area=1)
    {
        if(original.Length==0)return original;
        var groups=original.Select((q,i)=>(q,i)).GroupBy(p=>Type(p.q),StringComparer.Ordinal);
        var board=PrepareObstaclePolishBoard(original);
        var reference=board.Quality();
        if(reference.Narrow==0&&reference.Internal==0&&reference.Leading==0)return original;
        Placement[]? best=null;
        var bestQuality=reference;
        int[]? regions=null;
        int remaining=area==1?96:48,w=_p.Width;
        foreach(var family in groups)
        {
            var group=family.ToArray();
            if(group.Any(p=>p.q.Mask.Area!=area||Anchor(_docs[p.q.StableId])||p.q.Category=="FIREARM"))continue;
            var familyCells=new HashSet<Cell>(group.SelectMany(p=>p.q.Mask.RawCells.Select(c=>new Cell(p.q.X+c.X,p.q.Y+c.Y))));
            int initialPieces=Pieces(familyCells);
            int oldRows=group.Select(p=>p.q.Y).Distinct().Count();
            foreach(var (q,index) in group)
            {
                foreach(var c in q.Mask.RawCells)familyCells.Remove(new(q.X+c.X,q.Y+c.Y));
                board.Stamp(q,0);
                for(int distance=1;distance<=2;distance++)
                for(int dx=-distance;dx<=distance;dx++)
                {
                    int dy=distance-Math.Abs(dx);
                    Probe(dx,-dy);
                    if(dy!=0)Probe(dx,dy);
                }
                board.Stamp(q,1);
                foreach(var c in q.Mask.RawCells)familyCells.Add(new(q.X+c.X,q.Y+c.Y));
                if(remaining==0)break;

                bool Touches(int x,int y)=>familyCells.Contains(new(x-1,y))||familyCells.Contains(new(x+1,y))||
                    familyCells.Contains(new(x,y-1))||familyCells.Contains(new(x,y+1));

                void Probe(int dx,int dy)
                {
                    if(remaining==0||!board.Fits(q,dx,dy))return;
                    var to=new Cell(q.X+dx,q.Y+dy);
                    if(group.Length>1&&!q.Mask.RawCells.Any(c=>Touches(to.X+c.X,to.Y+c.Y)))return;
                    regions??=ObstacleRegions();
                    foreach(var c in q.Mask.RawCells)
                        if(regions[(q.Y+c.Y)*w+q.X+c.X]!=regions[(to.Y+c.Y)*w+to.X+c.X])return;
                    remaining--;
                    board.Stamp(q,1,dx,dy);
                    var quality=board.Quality(bestQuality);
                    board.Stamp(q,0,dx,dy);
                    if(!quality.Dominates(bestQuality))return;
                    foreach(var c in q.Mask.RawCells)familyCells.Add(new(to.X+c.X,to.Y+c.Y));
                    int rows=to.Y==q.Y?oldRows:oldRows
                        -(group.Count(p=>p.q.Y==q.Y)==1?1:0)
                        +(group.All(p=>p.q.Y!=to.Y)?1:0);
                    bool acceptable=Pieces(familyCells)<=initialPieces&&(rows<=oldRows||quality.Square>reference.Square);
                    foreach(var c in q.Mask.RawCells)familyCells.Remove(new(to.X+c.X,to.Y+c.Y));
                    if(!acceptable)return;
                    best??=new Placement[original.Length];
                    Array.Copy(original,best,original.Length);
                    best[index]=q with{X=to.X,Y=to.Y};
                    bestQuality=quality;
                }
            }
            if(remaining==0)break;
        }
        return best??original;

        static IEnumerable<Cell> Neighbors(Cell c)
        {
            yield return new(c.X-1,c.Y);yield return new(c.X+1,c.Y);
            yield return new(c.X,c.Y-1);yield return new(c.X,c.Y+1);
        }
        static int Pieces(HashSet<Cell> cells)
        {
            var remaining=new HashSet<Cell>(cells);
            var queue=new Queue<Cell>();
            int pieces=0;
            while(remaining.Count>0)
            {
                var first=remaining.First();remaining.Remove(first);
                queue.Enqueue(first);pieces++;
                while(queue.Count>0)
                    foreach(var next in Neighbors(queue.Dequeue()))if(remaining.Remove(next))queue.Enqueue(next);
            }
            return pieces;
        }
    }

    private readonly record struct ObstacleQuality(int Square,int Narrow,int Isolated,int Leading,int Internal)
    {
        internal bool Dominates(ObstacleQuality other) =>
            Square>=other.Square&&Narrow<=other.Narrow&&Isolated<=other.Isolated&&Leading<=other.Leading&&Internal<=other.Internal&&
            (Square>other.Square||Narrow<other.Narrow||Isolated<other.Isolated||Leading<other.Leading||Internal<other.Internal);
    }

    private sealed class ObstaclePolishBoard
    {
        internal readonly LayoutProblem Problem;
        private readonly int _w,_h;
        private readonly byte[] _cells,_terrain,_useful;
        private readonly int[] _dp;
        internal ObstaclePolishBoard(LayoutProblem p)
        {
            Problem=p;_w=p.Width;_h=p.Height;_cells=new byte[_w*_h];_useful=new byte[_cells.Length];_dp=new int[_w+1];
            for(int y=0;y<_h;y++)for(int x=0;x<_w;x++)if(!p.Usable[x,y])_cells[y*_w+x]=2;
            foreach(var q in p.Fixed)Stamp(q,2);
            _terrain=(byte[])_cells.Clone();
        }
        internal void Prepare(Placement[] layout)
        {
            Array.Copy(_terrain,_cells,_cells.Length);
            foreach(var item in layout)Stamp(item,1);
        }

        internal void Stamp(Placement q,byte marker,int dx=0,int dy=0)
        {
            int index=(q.Y+dy)*_w+q.X+dx;
            foreach(var c in q.Mask.RawCells)_cells[index+c.Y*_w+c.X]=marker;
        }
        internal bool Fits(Placement q,int dx,int dy)
        {
            int x=q.X+dx,y=q.Y+dy;
            if(x<0||y<0||x+q.Mask.Width>_w||y+q.Mask.Height>_h)return false;
            int index=y*_w+x;
            foreach(var c in q.Mask.RawCells)if(_cells[index+c.Y*_w+c.X]!=0)return false;
            return true;
        }
        internal ObstacleQuality Quality(ObstacleQuality? incumbent=null)
        {
            int square=0,narrow=0,isolated=0,leading=0,gaps=0;
            int leadingLimit=incumbent?.Leading??int.MaxValue, gapLimit=incumbent?.Internal??int.MaxValue;
            int narrowLimit=incumbent?.Narrow??int.MaxValue, isolatedLimit=incumbent?.Isolated??int.MaxValue;
            // Each counter only increases while scanning, so an exceeded
            // limit cannot be rescued by any cell we have not visited yet.
            var rejected=new ObstacleQuality(0,int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue);
            Array.Clear(_useful,0,_useful.Length);Array.Clear(_dp,0,_dp.Length);
            for(int y=0;y<_h;y++)
            {
                int diagonal=0,pending=0;bool filled=false;
                for(int x=0;x<_w;x++)
                {
                    int i=y*_w+x,old=_dp[x+1];
                    switch(_cells[i])
                    {
                        case 0:
                            int side=1+Math.Min(diagonal,Math.Min(_dp[x],old));
                            _dp[x+1]=side;square=Math.Max(square,side);
                            if(side>=2)_useful[i]=_useful[i-1]=_useful[i-_w]=_useful[i-_w-1]=1;
                            pending++;
                            break;
                        case 1:
                            if(filled)gaps+=pending;else leading+=pending;
                            if(gaps>gapLimit||leading>leadingLimit)return rejected;
                            filled=true;pending=0;_dp[x+1]=0;
                            break;
                        default:
                            pending=0;filled=false;_dp[x+1]=0;
                            break;
                    }
                    diagonal=old;
                }
            }
            for(int x=0;x<_w;x++)
            {
                int pending=0;bool filled=false;
                for(int y=0;y<_h;y++)
                {
                    int i=y*_w+x;
                    if(_cells[i]==2){pending=0;filled=false;continue;}
                    if(_cells[i]==1){if(filled)gaps+=pending;if(gaps>gapLimit)return rejected;pending=0;filled=true;continue;}
                    pending++;
                    if(_useful[i]!=0)continue;
                    if(++narrow>narrowLimit)return rejected;
                    int degree=Degree(i,out int neighbor);
                    if(degree==0||(degree==1&&Degree(neighbor,out _)==1))
                        if(++isolated>isolatedLimit)return rejected;
                }
            }
            return new(square,narrow,isolated,leading,gaps);
        }
        private int Degree(int i,out int neighbor)
        {
            int degree=0,x=i%_w;neighbor=-1;
            if(x>0&&_cells[i-1]==0){degree++;neighbor=i-1;}
            if(x+1<_w&&_cells[i+1]==0){degree++;neighbor=i+1;}
            if(i>=_w&&_cells[i-_w]==0){degree++;neighbor=i-_w;}
            if(i+_w<_cells.Length&&_cells[i+_w]==0){degree++;neighbor=i+_w;}
            return degree;
        }
    }
}
