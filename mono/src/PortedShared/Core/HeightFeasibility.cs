namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private sealed class HeightFeasibility
    {
        private sealed class Shape
        {
            internal readonly ShapeMask Mask;
            internal readonly int[] Rows, Columns;
            internal readonly int FirstHeight, MinColor;
            internal Shape(ShapeMask m, LayoutProblem p)
            {
                Mask=m;Rows=new int[m.Height];Columns=new int[m.Width];
                int dark=0;
                foreach(var c in m.RawCells){Rows[c.Y]++;Columns[c.X]++;dark+=(c.X+c.Y)&1;}
                MinColor=Math.Min(dark,m.Area-dark);
                FirstHeight=int.MaxValue;
                for(int y=0;y<=p.Height-m.Height;y++)
                for(int x=0;x<=p.Width-m.Width;x++)
                {
                    bool fit=true;
                    foreach(var c in m.RawCells)if(!p.Usable[x+c.X,y+c.Y]){fit=false;break;}
                    if(fit){FirstHeight=y+m.Height;return;}
                }
            }
        }
        private readonly LayoutProblem _p;
        private readonly Shape[][] _items;
        private readonly Dictionary<int,bool> _tested=new();
        internal HeightFeasibility(LayoutProblem p)
        {
            if(p.Fixed.Count!=0)throw new ArgumentException("Height proofs exclude fixed inventory.");
            _p=p;
            var catalog=new Dictionary<string,Shape>(StringComparer.Ordinal);
            Shape Get(ShapeMask m)
            {
                if(!catalog.TryGetValue(m.Signature,out var g))catalog.Add(m.Signature,g=new(m,p));
                return g;
            }
            _items=p.Items.Select(i=>i.Orientations.Select(o=>Get(o.Mask)).Distinct().ToArray()).ToArray();
        }
        internal bool CannotFit(int h)
        {
            if(h<0||h>_p.Height)throw new ArgumentOutOfRangeException(nameof(h));
            if(_tested.TryGetValue(h,out var found))return found;
            var q=Prove(h);_tested.Add(h,q);return q;
        }
        private bool Prove(int h)
        {
            int W=_p.Width;
            var choices=new Shape[_items.Length][];
            int area=0,color=0;
            for(int i=0;i<_items.Length;i++)
            {
                var options=_items[i].Where(m=>m.FirstHeight<=h).ToArray();
                if(options.Length==0)return true;
                choices[i]=options;area+=options.Min(g=>g.Mask.Area);color+=options.Min(g=>g.MinColor);
            }
            var rows=new int[h];var cols=new int[W];int available=0,dark=0;
            for(int y=0;y<h;y++)for(int x=0;x<W;x++)
            {
                if(!_p.Usable[x,y])continue;
                rows[y]++;cols[x]++;available++;dark+=(x+y)&1;
            }
            if(area>available)return true;
            int few=Math.Min(dark,available-dark);
            if(color>few)return true;
            return Axis(true,rows,h,W)||Axis(false,cols,W,h);
            bool Axis(bool row,int[] capacities,int span,int cross)
            {
                if(cross>63)return false; // no truncation of a large feasibility domain
                int total=0;
                for(int u=0;u<span;u++)
                {
                    int cap=capacities[u];ulong clip=ulong.MaxValue>>(63-cap);
                    ulong dp=1;
                    foreach(var poses in choices)
                    {
                        ulong widths=0;
                        foreach(var g in poses)
                        {
                            var slices=row?g.Rows:g.Columns;
                            int size=slices.Length,d=span-size;
                            // May miss the line altogether; allowed offsets
                            // are relaxed to the bounding rectangle.
                            if(u>=size||u<d)widths|=1;
                            int lo=Math.Max(0,u-d),hi=Math.Min(u,size-1);
                            for(int s=lo;s<=hi;s++)widths|=1UL<<slices[s];
                        }
                        ulong next=0;
                        while(widths!=0)
                        {
                            next|=dp<<DefaultBitOperations.TrailingZeroCount(widths);
                            widths&=widths-1;
                        }
                        dp=next&clip;
                        if(dp==0)return true;
                    }
                    total+=DefaultBitOperations.Log2(dp);
                }
                return area>total;
            }
        }
    }

}
