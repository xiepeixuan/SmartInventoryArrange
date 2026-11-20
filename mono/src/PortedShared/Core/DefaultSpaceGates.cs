namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private SpaceGateBoard? _spaceGateBoard;
    internal sealed record SpaceGateCounts(int A,int B,int Edge,int Enclosed,int Height,int Unlock,int LeftEdge,int Floating,
        int[] Components,int[] Largest);
    private Ranked SelectSpaceCandidate(List<Ranked> ranks,Ranked first,CancellationToken cancellation,out SpaceGateCounts after)
    {
        if(_spaceGateBoard==null||!ReferenceEquals(_spaceGateBoard.Problem,_p))
            _spaceGateBoard=new SpaceGateBoard(_p);
        var board=_spaceGateBoard;
        var baseline=MeasureSpaceGate(board,first.Q);
        after=baseline;
        if(baseline.A!=0||baseline.B!=0||baseline.Enclosed!=0)
            for(int i=1;i<ranks.Count;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var next=MeasureSpaceGate(board,ranks[i].Q);
                if(next.A==baseline.A&&next.B==baseline.B&&
                    (i>=5||!SufficientEnclosedGain(baseline,next)))continue;
                if(!SpaceGateBoard.Passes(baseline,next,true))continue;
                after=next;return ranks[i];
            }
        return first;
    }

    private static bool SufficientEnclosedGain(SpaceGateCounts a,SpaceGateCounts b)
        => a.Enclosed-b.Enclosed>=2 || a.Height-b.Height>=1;

    private SpaceGateCounts MeasureSpaceGate(SpaceGateBoard board,Placement[] q,bool detailed=true,bool restoreBoard=false)
    {
        var cache=_compactClick?.Counts;
        if(cache!=null&&!restoreBoard)
        {
            // Complete candidate arrays are immutable. Scratch-board consumers
            // explicitly request a fresh materialization, even on a cache hit.
            if(cache.TryGetValue((q,detailed),out var saved))return saved;
            if(!detailed&&cache.TryGetValue((q,true),out saved))
            {
                var lite=saved with {B=0,Enclosed=0};
                if(cache.Count<1024)cache[(q,false)]=lite;
                return lite;
            }
        }
        var guns=FilterKnownGuns(q);
        var result=board.Measure(q,guns.Length-CountDefaultInterlocked(guns),detailed);
        if(cache!=null&&(cache.Count<1024||cache.ContainsKey((q,detailed))))
            cache[(q,detailed)]=result;
        return result;
    }

    private sealed class SpaceGateBoard
    {
        internal LayoutProblem Problem { get; }
        internal string[] Types { get; }
        private readonly int _w,_h;
        private readonly bool[] _usable,_gunBox,_seen,_inner,_isGun,_closed;
        private readonly int[] _owner,_queue,_kind,_parent,_size;
        private readonly Dictionary<string,int> _index;
        private readonly int[] _ordinal,_rows,_cols;
        private readonly bool[] _visitScratch;
        internal SpaceGateBoard(LayoutProblem p)
        {
            Problem=p;_w=p.Width;_h=p.Height;
            int len=checked(_w*_h);
            _ordinal=new int[p.Items.Count];
            _rows=new int[len];_cols=new int[len];
            _visitScratch=new bool[len];
            for(int i=0;i<len;i++){_rows[i]=i/_w;_cols[i]=i%_w;}
            _usable=new bool[len];_gunBox=new bool[len];_seen=new bool[len];_inner=new bool[len];
            _owner=new int[len];_queue=new int[len];_closed=new bool[len];
            for(int y=0;y<_h;y++)for(int x=0;x<_w;x++)_usable[y*_w+x]=p.Usable[x,y];
            Types=p.Items.Select(Type).Distinct(StringComparer.Ordinal).OrderBy(t=>t,StringComparer.Ordinal).ToArray();
            var kinds=Types.Select((type,i)=>(type,i)).ToDictionary(x=>x.type,x=>x.i,StringComparer.Ordinal);
            _index=p.Items.Select((item,i)=>(item.StableId,i)).ToDictionary(x=>x.StableId,x=>x.i,StringComparer.Ordinal);
            _kind=p.Items.Select(i=>kinds[Type(i)]).ToArray();
            _isGun=p.Items.Select(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
            _parent=new int[p.Items.Count];_size=new int[p.Items.Count];
        }
        private void RightStrips(Action<int,int> visit)
        {
            if(_w<2)return;
            int start=0,run=0;
            for(int y=0;y<=_h;y++)
            {
                int j=y*_w+_w-1;
                if(y<_h&&_usable[j]&&_owner[j]==0&&_owner[j-1]!=0)
                {if(run==0)start=y;run++;}
                else {if(run>0)visit(start,run);run=0;}
            }
        }
        internal List<(int Start,int Length)> StrictRightStrips(Placement[] q)
        {
            // Measure may have inspected a rejected candidate last; restore the selected occupancy.
            Array.Clear(_owner,0,_owner.Length);
            foreach(var p in q)foreach(var c in p.Mask.RawCells)_owner[(p.Y+c.Y)*_w+p.X+c.X]=1;
            var strips=new List<(int,int)>();
            RightStrips((start,len)=>{if(len>=3)strips.Add((start,len));});
            return strips;
        }
        internal SpaceGateCounts Measure(Placement[] q,int unlock,bool detailed=true)
        {
            Array.Clear(_owner,0,_owner.Length);Array.Clear(_gunBox,0,_gunBox.Length);Array.Clear(_closed,0,_closed.Length);
            Array.Clear(_seen,0,_seen.Length);Array.Clear(_inner,0,_inner.Length);
            for(int i=0;i<_parent.Length;i++){_parent[i]=i;_size[i]=1;}
            int top=_h,bottom=-1;
            bool useIds=q.Length<=_ordinal.Length;
            for(int at=0;at<q.Length;at++)
            {
                var p=q[at];int i=_index[p.StableId];
                if(useIds)_ordinal[at]=i;
                foreach(var c in p.Mask.RawCells)
                {
                    int y=p.Y+c.Y;_owner[y*_w+p.X+c.X]=i+1;
                    top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                }
                if(_isGun[i])
                    for(int y=p.Y;y<p.Y+p.Mask.Height;y++)
                        for(int x=p.X;x<p.X+p.Mask.Width;x++)_gunBox[y*_w+x]=true;
            }

            // Use all true occupied cells, not the bounding box. Contact
            // with one's own mask or a disabled cell is not a neighbour.
            int floating=0;
            for(int next=0;next<q.Length;next++)
            {
                var p=q[next];int self=(useIds?_ordinal[next]:_index[p.StableId])+1;bool freeLeft=true;
                foreach(var c in p.Mask.RawCells)
                {
                    int x=p.X+c.X,at=(p.Y+c.Y)*_w+x;
                    if(x==0||(_owner[at-1]!=0&&_owner[at-1]!=self)){freeLeft=false;break;}
                }
                if(freeLeft)floating++;
            }

            int left=0,right=0,a=0;
            if(_w>=2)
                for(int y=0;y<_h;y++)
                {
                    int i=y*_w;
                    if(Free(i)&&_owner[i+1]!=0)left++;
                }
            if(_w>=2)
            {
                int run=0;
                for(int y=0;y<=_h;y++)
                {
                    int j=y*_w+_w-1;
                    if(y<_h&&_usable[j]&&_owner[j]==0&&_owner[j-1]!=0)run++;
                    else{right+=run;if(run>=3)a+=run;run=0;}
                }
            }

            // Find bottom reachability on the real free graph first. Then
            // remove firearm boxes; re-component only the remaining in-span
            // cells for B. Gate 3 counts all remaining cells, no span/size cap.
            int enclosed=0,b=0;
            for(int i=0;detailed&&i<_owner.Length;i++)
            {
                if(_seen[i]||!Free(i))continue;
                int n=Flood(i,false);
                bool open=false;
                for(int j=0;j<n;j++)
                {
                    int y=_rows[_queue[j]];
                    if(y>bottom||y==_h-1){open=true;break;}
                }
                if(open)continue;
                for(int j=0;j<n;j++)
                {
                    int at=_queue[j];
                    if(_gunBox[at])continue;
                    enclosed++;_closed[at]=true;
                    int y=_rows[at];
                    if(y>=top&&y<=bottom)_inner[at]=true;
                }
            }
            if(detailed)Array.Clear(_seen,0,_seen.Length);
            for(int i=0;(detailed)&&i<_inner.Length;i++)
                if(_inner[i]&&!_seen[i])
                {
                    int n=Flood(i,true);
                    if(n>=4&&n<=12)b+=n;
                }

            for(int at=0;at<_owner.Length;at++)
            {
                int i=_owner[at]-1;if(i<0)continue;
                if((_cols[at])+1<_w)Join(i,_owner[at+1]-1);
                if(at+_w<_owner.Length)Join(i,_owner[at+_w]-1);
            }
            var components=new int[Types.Length];var largest=new int[Types.Length];
            for(int i=0;i<_parent.Length;i++)
                if(_parent[i]==i){int k=_kind[i];components[k]++;largest[k]=Math.Max(largest[k],_size[i]);}
            return new(a,b,right,enclosed,bottom+1,unlock,left,floating,components,largest);

            bool Free(int i)=>_usable[i]&&_owner[i]==0;
            int Find(int i){while(_parent[i]!=i){_parent[i]=_parent[_parent[i]];i=_parent[i];}return i;}
            void Join(int i,int j)
            {
                if(j<0||_kind[i]!=_kind[j])return;
                int x=Find(i),y=Find(j);if(x==y)return;_parent[y]=x;_size[x]+=_size[y];
            }
            int Flood(int seed,bool inner)
            {
                int n=1;_queue[0]=seed;_seen[seed]=true;
                for(int k=0;k<n;k++)
                {
                    int at=_queue[k],x=_cols[at];
                    if(x>0)Push(at-1);
                    if(x+1<_w)Push(at+1);
                    if(at>=_w)Push(at-_w);
                    if(at+_w<_owner.Length)Push(at+_w);
                }
                return n;
                void Push(int at)
                {
                    if(_seen[at]||!(inner?_inner[at]:Free(at)))return;
                    _seen[at]=true;_queue[n++]=at;
                }
            }
        }
        internal List<Cell[]> EnclosedComponents()
        {
            var seen=_visitScratch;
            Array.Clear(seen,0,seen.Length);
            var output=new List<Cell[]>();
            for(int i=0;i<_closed.Length;i++)
            {
                if(!_closed[i]||seen[i])continue;
                int head=0,tail=1;_queue[0]=i;seen[i]=true;
                while(head<tail)
                {
                    int at=_queue[head++],x=_cols[at];
                    if(x>0)Push(at-1);
                    if(x+1<_w)Push(at+1);
                    if(at>=_w)Push(at-_w);
                    if(at+_w<_closed.Length)Push(at+_w);
                }
                var result=new Cell[tail];
                for(int j=0;j<tail;j++){int at=_queue[j];result[j]=new(_cols[at],_rows[at]);}
                output.Add(result);
                void Push(int at)
                {
                    if(!_closed[at]||seen[at])return;
                    seen[at]=true;_queue[tail++]=at;
                }
            }
            return output;
        }

        internal static bool Passes(SpaceGateCounts a,SpaceGateCounts b,bool enclosedGain=false)
        {
            if(b.A>a.A||b.B>a.B||(b.A==a.A&&b.B==a.B&&(!enclosedGain||b.Enclosed==a.Enclosed))||b.Edge>a.Edge||b.Enclosed>a.Enclosed
                ||b.Height>a.Height||b.Unlock>a.Unlock||b.LeftEdge>a.LeftEdge||b.Floating>a.Floating)return false;
            for(int k=0;k<a.Components.Length;k++)
                if(b.Components[k]>a.Components[k]||b.Largest[k]<a.Largest[k])return false;
            return true;
        }
    }
}
