namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private bool _deferMaterializationEnabled=true;
    private sealed class DeferredShelfChoice
    {
        internal readonly Template T;
        internal readonly int X,Y;
        internal Placement[]? Q;
        internal string? Key;
        internal DeferredShelfChoice(Template template,int x,int y){T=template;X=x;Y=y;}
    }
    private int CompareDeferredShelf(DeferredShelfChoice a,DeferredShelfChoice b)
    {
        int c=a.T.Rows.CompareTo(b.T.Rows);if(c!=0)return c;
        c=a.T.Landscape.CompareTo(b.T.Landscape);if(c!=0)return c;
        c=a.Y.CompareTo(b.Y);if(c!=0)return c;c=a.X.CompareTo(b.X);if(c!=0)return c;
        c=a.T.Height.CompareTo(b.T.Height);if(c!=0)return c;c=a.T.Width.CompareTo(b.T.Width);if(c!=0)return c;
        // Original First() is stable: the caller replaces its incumbent only
        // for a strictly smaller key, never for an equal key/placement.
        a.Key??=PoolKey(a.Q??=Move(a.T.Items,a.X,a.Y));
        b.Key??=PoolKey(b.Q??=Move(b.T.Items,b.X,b.Y));
        return StringComparer.Ordinal.Compare(a.Key,b.Key);
    }
    private List<Template> TakeInterlockRowsDeferred(List<Template> next,int beam)
    {
        if(beam<=0)return new();
        var ordered=Enumerable.Range(0,next.Count).ToArray();var keys=new string?[next.Count];
        Array.Sort(ordered,(a,b)=>
        {
            int c=next[a].Width.CompareTo(next[b].Width);if(c!=0)return c;
            c=next[a].Height.CompareTo(next[b].Height);if(c!=0)return c;
            c=StringComparer.Ordinal.Compare(keys[a]??=PoolKey(next[a].Items),keys[b]??=PoolKey(next[b].Items));
            return c!=0?c:a.CompareTo(b);
        });
        return ordered.Take(beam).Select(i=>next[i]).ToList();
    }
    private void ShelfDeferred(string order,string style,string layout)
    {
        var groups = OrderedFamilies(order, layout == "unit-tail");
        string? reuseKey=null;
        if(_wordRefill||_defaultVisualActive)
        {
            // Internal numeric family indices are collision-free here; do not
            // concatenate arbitrary item names/IDs into an ambiguous key.
            string cacheLayout=layout=="unit-tail"&&!_families.Any(g=>g.Items[0].Area==1)?"compact":layout;
            reuseKey=_pass+":"+cacheLayout+":"+style+":"+string.Join(",",groups.Select(g=>_families.IndexOf(g)));
            _v7ShelfCache??=new(StringComparer.Ordinal);
            if(_v7ShelfCache.TryGetValue(reuseKey,out var saved))
            {
                string source=$"global:{layout}:{order}:{style}";
                if(!_gameTelemetryOff)_runs.Add($"{source}:complete={saved.Failed==null}:placed={saved.Placed}:failed={saved.Failed??"none"}");
                if(saved.Failed==null)Add(saved.Q,source);
                return;
            }
        }
        var placed = _p.Fixed.ToList(); int floor = 0, bandTop = -1, bandHeight = 0; string? failed = null;
        var probe=_wordRefill||_defaultVisualActive?PlacementProbeBoard(_p.Fixed):null;
        foreach (var group in groups)
        {
            var ms = group.Items; bool anchor = ms.Any(Anchor);
            if (layout == "unit-tail" && ms[0].Area == 1 && _families.Count(g => g.Items[0].Area == 1) == 1)
            { if (!UnitTail(ms, placed)) { failed = group.Key; break; } if(probe!=null)MarkProbeItems(probe,placed);continue; }
            var choices = new List<DeferredShelfChoice>(); var occ = probe==null?Cells(placed):null;
            foreach (var t in Templates(ms, style))
            {
                int penalty = t.Landscape;var mask=probe==null?null:PlacementProbeMask(t);
                int startY = anchor || layout != "shelf" ? 0 : bandTop >= 0 && t.Height == bandHeight && t.Rows == 1 ? bandTop : floor; bool found = false;
                for (int y = startY; y + t.Height <= _p.Height && !found; y++) for (int x = 0; x + t.Width <= _p.Width; x++)
                {
                    if (probe==null?!Fits(t.Items,x,y,occ!):!PlacementProbeFits(probe,mask!,x,y)) continue;
                    choices.Add(new(t,x,y)); found = true; break;
                }
            }
            if (choices.Count == 0) { failed = group.Key; break; }
            var best=choices[0];
            for(int at=1;at<choices.Count;at++)if(CompareDeferredShelf(choices[at],best)<0)best=choices[at];
            var selected=best.Q??=Move(best.T.Items,best.X,best.Y);
            placed.AddRange(selected);if(probe!=null)MarkProbeItems(probe,selected); floor = Math.Max(floor, best.Y + best.T.Height); if (!anchor) { bandTop = best.Y; bandHeight = best.T.Height; }
        }
        if(reuseKey!=null)_v7ShelfCache![reuseKey]=new(placed.Where(q=>_docs.ContainsKey(q.StableId)).ToArray(),placed.Count-_p.Fixed.Count,failed);
        string gid = $"global:{layout}:{order}:{style}"; if(!_gameTelemetryOff)_runs.Add($"{gid}:complete={failed == null}:placed={placed.Count - _p.Fixed.Count}:failed={failed ?? "none"}");
        if (failed == null) Add(placed.Where(q => _docs.ContainsKey(q.StableId)), gid);
    }
}
