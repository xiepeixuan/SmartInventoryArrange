namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private bool _deferMaterializationEnabled=true;
    private struct DeferredShelfChoice
    {
        internal readonly Template T;
        internal readonly int X,Y;
        internal Placement[]? Q;
        internal string? Key;
        internal DeferredShelfChoice(Template template,int x,int y){T=template;X=x;Y=y;Q=null;Key=null;}
    }
    private int CompareDeferredShelf(ref DeferredShelfChoice a,ref DeferredShelfChoice b)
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
    // These families are drawn from the same initialized _families table.
    // Preserve the original pass/style/layout normalization and exact sequence.
    private sealed class DeferredShelfKey : IEquatable<DeferredShelfKey>
    {
        private readonly int _pass,_hash;
        private readonly string _layout,_style;
        private readonly Family[] _groups;
        internal DeferredShelfKey(int pass,string layout,string style,Family[] groups)
        {
            _pass=pass;_layout=layout;_style=style;_groups=groups;
            unchecked
            {
                int h=(pass*31+StringComparer.Ordinal.GetHashCode(layout))*31+StringComparer.Ordinal.GetHashCode(style);
                foreach(var g in groups)h=(h*16777619)^System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(g);
                _hash=h;
            }
        }
        public bool Equals(DeferredShelfKey? other)
        {
            if(ReferenceEquals(this,other))return true;
            if(other==null||_hash!=other._hash||_pass!=other._pass||_layout!=other._layout||_style!=other._style||
                _groups.Length!=other._groups.Length)return false;
            for(int i=0;i<_groups.Length;i++)if(!ReferenceEquals(_groups[i],other._groups[i]))return false;
            return true;
        }
        public override bool Equals(object? o)=>o is DeferredShelfKey k&&Equals(k);
        public override int GetHashCode()=>_hash;
    }
    private Dictionary<DeferredShelfKey,ReusedShelf>? _deferredShelfCache;

    private void ShelfDeferred(string order,string style,string layout)
    {
        var groups = OrderedFamilies(order, layout == "unit-tail");
        DeferredShelfKey? reuseKey=null;
        if(_wordRefill||_defaultVisualActive)
        {
            string cacheLayout=layout=="unit-tail"&&!_families.Any(g=>g.Items[0].Area==1)?"compact":layout;
            reuseKey=new(_pass,cacheLayout,style,groups);
            _deferredShelfCache??=new();
            if(_deferredShelfCache.TryGetValue(reuseKey,out var saved))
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
            DeferredShelfChoice best=default;bool any=false;var occ=probe==null?Cells(placed):null;
            foreach (var t in Templates(ms, style))
            {
                var mask=probe==null?null:PlacementProbeMask(t);
                int startY = anchor || layout != "shelf" ? 0 : bandTop >= 0 && t.Height == bandHeight && t.Rows == 1 ? bandTop : floor; bool found = false;
                for (int y = startY; y + t.Height <= _p.Height && !found; y++) for (int x = 0; x + t.Width <= _p.Width; x++)
                {
                    if (probe==null?!Fits(t.Items,x,y,occ!):!PlacementProbeFits(probe,mask!,x,y)) continue;
                    var current=new DeferredShelfChoice(t,x,y);
                    if(!any||CompareDeferredShelf(ref current,ref best)<0){best=current;any=true;}
                    found=true;break;
                }
            }
            if(!any){failed=group.Key;break;}
            var template=best.T!;var selected=best.Q??=Move(template.Items,best.X,best.Y);
            placed.AddRange(selected);if(probe!=null)MarkProbeItems(probe,selected); floor = Math.Max(floor, best.Y + template.Height); if (!anchor) { bandTop = best.Y; bandHeight = template.Height; }
        }
        if(reuseKey!=null)_deferredShelfCache![reuseKey]=new(placed.Where(q=>_docs.ContainsKey(q.StableId)).ToArray(),placed.Count-_p.Fixed.Count,failed);
        string gid = $"global:{layout}:{order}:{style}"; if(!_gameTelemetryOff)_runs.Add($"{gid}:complete={failed == null}:placed={placed.Count - _p.Fixed.Count}:failed={failed ?? "none"}");
        if (failed == null) Add(placed.Where(q => _docs.ContainsKey(q.StableId)), gid);
    }
}
