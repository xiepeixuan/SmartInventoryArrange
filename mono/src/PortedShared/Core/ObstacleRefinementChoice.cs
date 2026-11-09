namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private Placement[] SelectLessFragmented(IReadOnlyList<Ranked> ranked,Ranked selected,Placement[] original)
    {
        if(original.Length==0||ranked.Count<2)return original;
        var board=PrepareObstaclePolishBoard(original);
        var initial=board.Quality();
        if(initial.Narrow==0&&initial.Internal==0&&initial.Leading==0)return original;
        var best=original;var bestQuality=initial;
        int[]? regions=null;
        Dictionary<string,(int Pieces,int Rows)>? groups=null;
        int originalExtraRows=0,w=_p.Width;
        foreach(var alternative in ranked.Take(24))
        {
            var q=alternative.Q;
            if(alternative==selected||q.Length!=original.Length||alternative.M.Regions>selected.M.Regions||
               alternative.M.Mixed>selected.M.Mixed||alternative.M.Detached>selected.M.Detached)continue;
            if(!SameShapesAndAnchors(q))continue;
            foreach(var p in best)board.Stamp(p,0);
            foreach(var p in q)board.Stamp(p,1);
            var quality=board.Quality(bestQuality);
            if(!quality.Dominates(bestQuality)||!WithinRegions(q)||!GroupsRemainTogether(q,quality.Square>initial.Square))
            {
                foreach(var p in q)board.Stamp(p,0);
                foreach(var p in best)board.Stamp(p,1);
                continue;
            }
            best=q;bestQuality=quality;
        }
        return best;

        bool SameShapesAndAnchors(Placement[] candidate)
        {
            for(int i=0;i<candidate.Length;i++)
            {
                var a=original[i];var b=candidate[i];
                if(a.StableId!=b.StableId||a.GameOrientation!=b.GameOrientation||a.Mask.Signature!=b.Mask.Signature)return false;
                if((a.X!=b.X||a.Y!=b.Y)&&(a.Category=="FIREARM"||Anchor(_docs[a.StableId])))return false;
            }
            return true;
        }

        bool WithinRegions(Placement[] candidate)
        {
            regions??=ObstacleRegions();
            for(int i=0;i<candidate.Length;i++)
            {
                var a=original[i];var b=candidate[i];
                foreach(var c in a.Mask.RawCells)
                    if(regions[(a.Y+c.Y)*w+a.X+c.X]!=regions[(b.Y+c.Y)*w+b.X+c.X])return false;
            }
            return true;
        }

        bool GroupsRemainTogether(Placement[] candidate,bool largerSquare)
        {
            if(groups==null)
            {
                groups=ObstacleTypePieces(original);
                originalExtraRows=groups.Values.Sum(x=>x.Rows-1);
            }
            var changed=ObstacleTypePieces(candidate);
            foreach(var row in changed)
            {
                var old=groups[row.Key];
                if(row.Value.Pieces>old.Pieces||(!largerSquare&&row.Value.Rows>old.Rows))return false;
            }
            return changed.Values.Sum(x=>x.Rows-1)<=originalExtraRows+(largerSquare?1:0);
        }
    }

    private Dictionary<string,(int Pieces,int Rows)> ObstacleTypePieces(Placement[] q)
    {
        var result=new Dictionary<string,(int Pieces,int Rows)>(StringComparer.Ordinal);
        int w=_p.Width;
        var pending=new Stack<int>();
        foreach(var family in q.GroupBy(Type,StringComparer.Ordinal))
        {
            var cells=new HashSet<int>();var rows=new HashSet<int>();
            foreach(var p in family)
            {
                rows.Add(p.Y);
                foreach(var c in p.Mask.RawCells)cells.Add((p.Y+c.Y)*w+p.X+c.X);
            }
            int pieces=0;
            while(cells.Count>0)
            {
                var seed=cells.First();cells.Remove(seed);pending.Push(seed);pieces++;
                while(pending.Count>0)
                {
                    int at=pending.Pop(),x=at%w;
                    if(x>0&&cells.Remove(at-1))pending.Push(at-1);
                    if(x+1<w&&cells.Remove(at+1))pending.Push(at+1);
                    if(cells.Remove(at-w))pending.Push(at-w);
                    if(cells.Remove(at+w))pending.Push(at+w);
                }
            }
            result.Add(family.Key,(pieces,rows.Count));
        }
        return result;
    }
}
