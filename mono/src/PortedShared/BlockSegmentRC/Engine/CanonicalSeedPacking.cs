namespace SmartInventoryArrange.Core;

/// <summary>Cheap legal seed for 3.17.58. No original-pose data is queried.</summary>
internal static class CanonicalSeedPacking
{
    // Try a bounded set of fixed orderings, not another full arrange search.
    internal static Placement[]? TryPack(LayoutProblem p)
    {
        var items=p.Items.ToArray();var layouts=new[]{
            items.OrderByDescending(i=>i.Area).ThenByDescending(i=>i.Orientations.Max(o=>o.Mask.Height)),
            items.OrderByDescending(i=>i.Orientations.Min(o=>o.Mask.Width)).ThenByDescending(i=>i.Area),
            items.OrderByDescending(i=>i.Orientations.Max(o=>o.Mask.Height)).ThenByDescending(i=>i.Area),
            items.OrderBy(i=>i.ItemId,StringComparer.Ordinal).ThenByDescending(i=>i.Area)
        };
        var board=new bool[p.Width,p.Height];
        var q=new Placement[items.Length];
        foreach(var order in layouts)
        {
            for(int y=0;y<p.Height;y++)for(int x=0;x<p.Width;x++)board[x,y]=!p.Usable[x,y];
            foreach(var pin in p.Fixed)foreach(var c in pin.Mask.Cells)board[pin.X+c.X,pin.Y+c.Y]=true;
            int n=0;
            foreach(var item in order.ThenBy(i=>i.ItemId,StringComparer.Ordinal).ThenBy(i=>i.StableId,StringComparer.Ordinal))
            {
                Orientation? chosen=null;int bx=-1,by=-1,bottom=int.MaxValue;
                foreach(var pose in item.Orientations.OrderBy(o=>o.Mask.Width>o.Mask.Height).ThenBy(o=>o.GameOrientation))
                for(int y=0;y+pose.Mask.Height<=p.Height&&y+pose.Mask.Height<=bottom;y++)
                {
                    bool rowFound=false;
                    for(int x=0;x+pose.Mask.Width<=p.Width;x++)
                    {
                        bool fits=true;foreach(var c in pose.Mask.Cells)if(board[x+c.X,y+c.Y]){fits=false;break;}
                        if(!fits)continue;
                        int end=y+pose.Mask.Height;
                        if(end<bottom||end==bottom&&(y<by||y==by&&x<bx))
                        {chosen=pose;bx=x;by=y;bottom=end;}
                        rowFound=true;break;
                    }
                    if(rowFound)break;
                }
                if(chosen==null)break;
                foreach(var c in chosen.Mask.Cells)board[bx+c.X,by+c.Y]=true;
                q[n++]=new(item.StableId,bx,by,chosen.GameOrientation,chosen.Mask,item.PrimaryCategory,chosen.Rotated);
            }
            if(n==items.Length)return q.OrderBy(a=>a.StableId,StringComparer.Ordinal).ToArray();
        }
        return null;
    }
}

