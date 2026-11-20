namespace SmartInventoryArrange.Core;

/// <summary>Independent admission check. Never uses the solver's original-pose exemption.</summary>
public static partial class BlockSegmentChecks
{
    public static string ValidateReference(LayoutProblem p, IReadOnlyList<Placement> q, bool requireConnected = true)
    {
        if (q.Count != p.Items.Count) return "instance-count";
        var docs = p.Items.ToDictionary(i => i.StableId, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var used = new HashSet<Cell>();
        foreach (var f in p.Fixed)
            foreach (var c in f.Mask.Cells)
            {
                var at = new Cell(f.X + c.X, f.Y + c.Y);
                if (!InBounds(p, at) || !p.Usable[at.X, at.Y] || !used.Add(at)) return "fixed-geometry";
            }
        foreach (var a in q)
        {
            if (!seen.Add(a.StableId) || !docs.TryGetValue(a.StableId, out var i)) return "instance-identity";
            if (!i.Orientations.Any(o => o.GameOrientation == a.GameOrientation && o.Mask.Signature == a.Mask.Signature)) return "mask-orientation";
            if (!i.Categories.Contains("FIREARM", StringComparer.Ordinal) && a.GameOrientation != 0) return "ordinary-rotation";
            foreach (var c in a.Mask.Cells)
            {
                var at = new Cell(a.X + c.X, a.Y + c.Y);
                if (!InBounds(p, at) || !p.Usable[at.X, at.Y] || !used.Add(at)) return "overlap-bounds-disabled";
            }
        }
        if (requireConnected)
            foreach (var g in q.GroupBy(a => docs[a.StableId].ItemId, StringComparer.Ordinal))
            {
                var cells = new HashSet<Cell>(g.SelectMany(a => a.Mask.Cells.Select(c => new Cell(a.X + c.X, a.Y + c.Y))));
                if (Parts(cells).Count != 1) return "disconnected-itemid:" + g.Key;
            }
        return "";
    }
    private static bool InBounds(LayoutProblem p, Cell c) => c.X >= 0 && c.Y >= 0 && c.X < p.Width && c.Y < p.Height;
    internal static List<HashSet<Cell>> Parts(HashSet<Cell> source)
    {
        var remaining = new HashSet<Cell>(source);var parts = new List<HashSet<Cell>>();
        while (remaining.Count != 0)
        {
            var iterator=remaining.GetEnumerator();iterator.MoveNext();var seed=iterator.Current;iterator.Dispose();
            var part = new HashSet<Cell> { seed };var queue = new Queue<Cell>();queue.Enqueue(seed);remaining.Remove(seed);
            while (queue.Count != 0)
            {
                var c = queue.Dequeue();
                foreach (var n in new[] { new Cell(c.X-1,c.Y),new Cell(c.X+1,c.Y),new Cell(c.X,c.Y-1),new Cell(c.X,c.Y+1) })
                    if (remaining.Remove(n)) { part.Add(n);queue.Enqueue(n); }
            }
            parts.Add(part);
        }
        return parts;
    }
    public static bool IsL1(IReadOnlyList<Placement> g)
    {
        if (g.Count == 0) return true;
        var m = g[0].Mask;
        if (m.Area != m.Width * m.Height || g.Any(q => q.Mask.Signature != m.Signature)) return false;
        int x = g.Min(q => q.X),y = g.Min(q => q.Y);
        if (g.Any(q => (q.X-x)%m.Width!=0 || (q.Y-y)%m.Height!=0)) return false;
        var anchors = g.Select(q => new Cell((q.X-x)/m.Width,(q.Y-y)/m.Height)).ToHashSet();
        int w=anchors.Max(c=>c.X)+1,h=anchors.Max(c=>c.Y)+1;
        if (anchors.Count != g.Count) return false;
        bool row=true,col=true;
        for(int j=0;j<h;j++)for(int i=0;i<w;i++)
        {
            if (j<h-1 && !anchors.Contains(new(i,j))) row=false;
            if (i<w-1 && !anchors.Contains(new(i,j))) col=false;
        }
        int lastRow=anchors.Count(c=>c.Y==h-1),lastCol=anchors.Count(c=>c.X==w-1);
        for(int i=0;i<lastRow;i++)if(!anchors.Contains(new(i,h-1)))row=false;
        for(int j=0;j<lastCol;j++)if(!anchors.Contains(new(w-1,j)))col=false;
        return row||col;
    }
    public sealed record Counts(int H,int Hmin,int B,int E,int F,int GunUnlock,int NonL1,int Stairs,
        int FreeComponents,int FreeBoxPerimeter,long FreeBottom,long FreeRight,int CategoryAdjacent,
        int FullPrefixRows,long LargeGroupY,bool AllFreeBottomConnected,
        IReadOnlyDictionary<string,double> GroupFill,long ScatterAnchorSum,long LargeAnchorWeighted)
    {
        public bool AbsoluteCertificate => H==Hmin && B==0 && E==0 && GunUnlock==0;
    }
    public static Counts MeasureReference(LayoutProblem p,IReadOnlyList<Placement> q)
    {
        var docs=p.Items.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        var all=q.Concat(p.Fixed).ToArray();
        var occupied=all.SelectMany(a=>a.Mask.Cells.Select(c=>new Cell(a.X+c.X,a.Y+c.Y))).ToHashSet();
        int h=occupied.Count==0?0:occupied.Max(c=>c.Y)+1,top=occupied.Count==0?0:occupied.Min(c=>c.Y);
        int cap=0,hmin=0;while(hmin<p.Height&&cap<occupied.Count){for(int x=0;x<p.Width;x++)if(p.Usable[x,hmin])cap++;hmin++;}
        if(p.Fixed.Count>0)hmin=Math.Max(hmin,p.Fixed.Max(a=>a.Y+a.Mask.Height));
        var guns=q.Where(a=>docs[a.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
        var gunbox=new HashSet<Cell>();
        foreach(var a in guns)for(int y=a.Y;y<a.Y+a.Mask.Height;y++)for(int x=a.X;x<a.X+a.Mask.Width;x++)gunbox.Add(new(x,y));
        var locked=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<guns.Length;i++)for(int j=i+1;j<guns.Length;j++)
        {
            var a=guns[i];var b=guns[j];
            if(a.Mask.Width<=a.Mask.Height&&b.Mask.Width<=b.Mask.Height&&a.Y==b.Y&&a.Mask.Height==b.Mask.Height&&Math.Min(a.X+a.Mask.Width,b.X+b.Mask.Width)>Math.Max(a.X,b.X))
            {locked.Add(a.StableId);locked.Add(b.StableId);}
        }
        var free=new HashSet<Cell>();
        for(int y=0;y<p.Height;y++)for(int x=0;x<p.Width;x++)if(p.Usable[x,y]&&!occupied.Contains(new(x,y)))free.Add(new(x,y));
        int enclosed=0,big=0,components=0,perimeter=0;long bottomSum=0,rightSum=0;bool bottomConnected=true;
        foreach(var part in Parts(free))
        {
            var measured=part.Where(c=>!gunbox.Contains(c)).ToHashSet();
            if(measured.Count==0)continue;
            components++;
            perimeter+=2*(measured.Max(c=>c.X)-measured.Min(c=>c.X)+measured.Max(c=>c.Y)-measured.Min(c=>c.Y)+2);
            bottomSum+=measured.Sum(c=>(long)c.Y);rightSum+=measured.Sum(c=>(long)c.X);
            if(!part.Any(c=>c.Y==p.Height-1))bottomConnected=false;
            // Match the existing B/E counters: flood the real graph first,
            // then remove gun boxes. Obstacles use exactly the same rule on both sides.
            if(part.Any(c=>c.Y>=h||c.Y==p.Height-1))continue;
            enclosed+=measured.Count;
            foreach(var span in Parts(measured.Where(c=>c.Y>=top&&c.Y<h).ToHashSet()))if(span.Count>=4&&span.Count<=12)big+=span.Count;
        }
        int band=h==0?0:all.Where(a=>a.Mask.Cells.Any(c=>a.Y+c.Y==h-1)).Min(a=>a.Y),f=0,prefix=0;
        for(int y=0;y<p.Height;y++)
        {
            int right=-1;for(int x=0;x<p.Width;x++)if(occupied.Contains(new(x,y)))right=x;
            if(y<band)for(int x=right+1;x<p.Width;x++)if(p.Usable[x,y])f++;
            bool full=true;for(int x=0;x<p.Width;x++)if(p.Usable[x,y]&&!occupied.Contains(new(x,y)))full=false;
            if(full&&prefix==y)prefix++;
        }
        int nonL1=0,stairs=0;long groupY=0,scatterAnchor=0,largeAnchor=0;var fill=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(var g in q.GroupBy(a=>docs[a.StableId].ItemId,StringComparer.Ordinal))
        {
            var members=g.ToArray();var cells=members.SelectMany(a=>a.Mask.Cells.Select(c=>new Cell(a.X+c.X,a.Y+c.Y))).ToArray();
            int area=cells.Length,box=(cells.Max(c=>c.X)-cells.Min(c=>c.X)+1)*(cells.Max(c=>c.Y)-cells.Min(c=>c.Y)+1);
            fill[g.Key]=(double)area/box;groupY+=(long)area*cells.Min(c=>c.Y);
            long anchor=members.Min(a=>(long)a.Y*p.Width+a.X);
            int groupWidth=cells.Max(c=>c.X)-cells.Min(c=>c.X)+1;
            if(members.Length<=2||groupWidth==1)scatterAnchor+=anchor;
            else largeAnchor+=(long)area*anchor;
            if(!IsL1(members))nonL1++;
            foreach(var shape in members.GroupBy(a=>a.Mask.Signature,StringComparer.Ordinal))
            {
                var rows=shape.GroupBy(a=>a.Y).OrderBy(r=>r.Key).ToArray();
                for(int i=1;i<rows.Length;i++)
                {
                    var a=rows[i-1];var b=rows[i];int mh=a.First().Mask.Height;
                    if(b.Key-a.Key<=mh&&Math.Min(a.Max(z=>z.X+z.Mask.Width),b.Max(z=>z.X+z.Mask.Width))>=Math.Max(a.Min(z=>z.X),b.Min(z=>z.X))&&
                        (a.Min(z=>z.X)!=b.Min(z=>z.X)||b.Key-a.Key!=mh))stairs++;
                }
            }
        }
        var owners=new Dictionary<Cell,int>();for(int i=0;i<q.Count;i++)foreach(var c in q[i].Mask.Cells)owners.Add(new(q[i].X+c.X,q[i].Y+c.Y),i);
        // The unit is a distinct unordered ItemId pair, not a contact cell or instance pair.
        var pairs=new HashSet<(string,string)>();
        foreach(var at in owners)foreach(var n in new[]{new Cell(at.Key.X+1,at.Key.Y),new Cell(at.Key.X,at.Key.Y+1)})
            if(owners.TryGetValue(n,out int j)&&j!=at.Value&&docs[q[j].StableId].Categories.Intersect(docs[q[at.Value].StableId].Categories,StringComparer.Ordinal).Any())
            {
                string a=docs[q[j].StableId].ItemId,b=docs[q[at.Value].StableId].ItemId;
                if(a==b)continue;
                pairs.Add(StringComparer.Ordinal.Compare(a,b)<0?(a,b):(b,a));
            }
        return new(h,hmin,big,enclosed,f,guns.Length-locked.Count,nonL1,stairs,components,perimeter,bottomSum,rightSum,pairs.Count,prefix,groupY,bottomConnected,fill,scatterAnchor,largeAnchor);
    }
    public static int Compare(Counts a,Counts b,bool readingOrder=true)
    {
        int[] aa={a.NonL1,a.E,a.FreeComponents,a.FreeBoxPerimeter,-a.CategoryAdjacent,-a.FullPrefixRows,a.H};
        int[] bb={b.NonL1,b.E,b.FreeComponents,b.FreeBoxPerimeter,-b.CategoryAdjacent,-b.FullPrefixRows,b.H};
        for(int i=0;i<aa.Length;i++)
        {
            int c=aa[i].CompareTo(bb[i]);if(c!=0)return c;
            if(i==3){c=b.FreeBottom.CompareTo(a.FreeBottom);if(c!=0)return c;c=b.FreeRight.CompareTo(a.FreeRight);if(c!=0)return c;}
            if(i==3&&readingOrder)
            {
                c=b.FullPrefixRows.CompareTo(a.FullPrefixRows);if(c!=0)return c;
                c=b.ScatterAnchorSum.CompareTo(a.ScatterAnchorSum);if(c!=0)return c;
                c=a.LargeAnchorWeighted.CompareTo(b.LargeAnchorWeighted);if(c!=0)return c;
            }
            if(i==5){c=a.LargeGroupY.CompareTo(b.LargeGroupY);if(c!=0)return c;}
        }
        return 0;
    }
}
