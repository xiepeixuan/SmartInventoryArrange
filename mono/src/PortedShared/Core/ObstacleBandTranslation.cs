namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private Placement[] TranslateObstacleBands(Placement[] original)
    {
        if(original.Length==0)return original;
        var board=PrepareObstaclePolishBoard(original);
        var bestQuality=board.Quality();
        if(bestQuality.Narrow==0&&bestQuality.Internal==0&&bestQuality.Leading==0)return original;
        Placement[]? best=null;
        int[]? regions=null;int width=_p.Width,remaining=48;
        foreach(var group in original.Select((q,i)=>(q,i)).GroupBy(p=>Type(p.q),StringComparer.Ordinal))
        {
            var items=group.ToArray();
            if(items.Any(p=>Anchor(_docs[p.q.StableId])||p.q.Category=="FIREARM"))continue;
            foreach(var (q,_) in items)board.Stamp(q,0);
            for(int distance=1;distance<=3;distance++)
            for(int dx=-distance;dx<=distance;dx++)
            {
                int dy=distance-Math.Abs(dx);
                Probe(dx,-dy);
                if(dy!=0)Probe(dx,dy);
            }
            foreach(var (q,_) in items)board.Stamp(q,1);
            if(remaining==0)break;

            void Probe(int dx,int dy)
            {
                if(remaining==0||items.Any(p=>!board.Fits(p.q,dx,dy)))return;
                regions??=ObstacleRegions();
                foreach(var (q,_) in items)
                    foreach(var c in q.Mask.RawCells)
                    {
                        int at=(q.Y+c.Y)*width+q.X+c.X;
                        if(regions[at]!=regions[at+dy*width+dx])return;
                    }
                remaining--;
                foreach(var (q,_) in items)board.Stamp(q,1,dx,dy);
                var quality=board.Quality(bestQuality);
                foreach(var (q,_) in items)board.Stamp(q,0,dx,dy);
                if(!quality.Dominates(bestQuality))return;
                best??=new Placement[original.Length];
                Array.Copy(original,best,original.Length);
                foreach(var (q,i) in items)best[i]=q with{X=q.X+dx,Y=q.Y+dy};
                bestQuality=quality;
            }
        }
        return best??original;
    }
}
