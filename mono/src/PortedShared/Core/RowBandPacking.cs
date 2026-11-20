using System.Numerics;
namespace SmartInventoryArrange.Core.RowBandPacking;

// Deterministic horizontal-band packing over the actual usable masks.
sealed record Pose(int Orientation,int[][] Cells)
{
    public int W {get;}=Cells.Max(c=>c[0])+1;
    public int H {get;}=Cells.Max(c=>c[1])+1;
}
sealed record Item(string Id,string Kind,bool Gun,Pose[] Poses);
sealed record Input(int Width,int Height,int Cap,int RefUnlock,int[][] Disabled,Item[] Items);
readonly record struct Pin(int Id,int Pose,int X,int Y);
sealed record Tile(ulong Kinds,int NGroups,int W,int H,int Area,int Unlock,Pin[] Pins,ulong[] Rows,ulong[] NeedsLeft,
    ulong RightSide,long BigDebt,long SizeWeight,int Serial);
sealed record Layer(State? Previous,Tile Tile,int X,int Y);
sealed class State
{
    public State? Prev;
    public Tile? Tile;
    public ulong Used,Right;
    public int Y,H,EndX,LockedH,UsedArea,OpenArea,Waste,Unlock,Count;
    public long BigDebt;
    public int Serial;
    public (int,int,int,int,long,int) Key;
}
sealed record Winner(Pin[] Pins,int H,int F,int Enclosed,int Unlock,long BigDebt,int[] RowFill);
sealed class Search
{
    // Fixed, deterministic beam; no timer-driven choice or case-specific rules.
    const int BeamWidth=20;
    const int PairLimitPerSize=5;
    readonly Input input;
    readonly int expansionLimit;
    readonly CancellationToken cancellation;
    readonly int W,H,cap;
    readonly Item[] items;
    readonly string[] names;
    readonly int[][] groups;
    readonly int[] kind;
    readonly int[][] widths,heights;
    readonly int[] areas;
    readonly ulong all;
    readonly ulong[] blocked;
    readonly int[,] rightPrefix;
    readonly ulong[,] fits;
    readonly ulong allKinds;
    readonly List<Tile> singles=new();
    readonly List<Tile> tiles=new();
    int serial;
    int expanded;
    Winner? best;

    public Search(Input p,int expansionLimit,CancellationToken cancellation)
    {
        if(expansionLimit<0)throw new ArgumentOutOfRangeException(nameof(expansionLimit));
        this.expansionLimit=expansionLimit;this.cancellation=cancellation;Check();
        input=p;W=p.Width;H=p.Height;cap=p.Cap;items=p.Items;
        if(W<1||W>63||H<1||H>63||cap>H)throw new ArgumentException("Unsupported row-band dimensions");
        names=items.Select(i=>i.Kind).Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
        if(names.Length>63)throw new ArgumentException("Too many groups for row-band packing");
        kind=items.Select(i=>Array.IndexOf(names,i.Kind)).ToArray();
        groups=names.Select((_,i)=>Enumerable.Range(0,items.Length).Where(j=>kind[j]==i).ToArray()).ToArray();
        widths=items.Select(i=>i.Poses.Select(o=>o.W).ToArray()).ToArray();
        heights=items.Select(i=>i.Poses.Select(o=>o.H).ToArray()).ToArray();
        areas=items.Select(i=>i.Poses[0].Cells.Length).ToArray();
        all=(1UL<<W)-1;allKinds=(1UL<<names.Length)-1;
        fits=new ulong[W+1,cap+1];
        blocked=new ulong[H];
        foreach(var b in p.Disabled)blocked[b[1]]|=1UL<<b[0];
        rightPrefix=new int[cap+1,W+1];
        for(int y=0;y<cap;y++)for(int x=0;x<=W;x++)
            rightPrefix[y+1,x]=rightPrefix[y,x]+DefaultBitOperations.PopCount((all&~blocked[y])>>x);
    }

    public Winner? Run()
    {
        Check();
        BuildTiles();
        foreach(var t in singles)fits[t.W,t.H]|=t.Kinds;
        for(int w=1;w<=W;w++)for(int h=1;h<=cap;h++)fits[w,h]|=fits[w-1,h]|fits[w,h-1];
        var total=areas.Sum();
        if(groups.Length==0)throw new ArgumentException("Cohort is not empty");
        if(!names.Where((_,j)=>!singles.Any(s=>s.Kinds==(1UL<<j))).Any())
        {
            var beams=Enumerable.Range(0,groups.Length).Select(_=>new List<State>()).ToArray();
            int iterations=0;
            beams[0].Add(new State());
            for(int depth=0;depth<beams.Length;depth++)
                foreach(var s in beams[depth])
                    foreach(var t in tiles)
                    {
                        if((++iterations&31)==0)Check();
                        if((s.Used&t.Kinds)!=0||s.Unlock+t.Unlock>input.RefUnlock)continue;
                        // Count a real append or new-band expansion, not a
                        // reused tile or timing-dependent sampling interval.
                        if(s.EndX>0)
                        {
                            if(expanded==expansionLimit){Check();return null;}
                            Try(s,t,false,total,beams);
                        }
                        if(expanded==expansionLimit){Check();return null;}
                        Try(s,t,true,total,beams);
                    }
        }
        Check();return best;
    }

    void Check()
    {
        cancellation.ThrowIfCancellationRequested();
    }

    void Try(State s,Tile t,bool start,int total,List<State>[] beams)
    {
        expanded++;
        int y=start?s.Y+s.H:s.Y,x=start?0:s.EndX;
        if(start)while(y<cap&&(blocked[y]&all)==all)y++;
        int h=start?t.H:Math.Max(s.H,t.H),end=x+t.W,count=s.Count+t.NGroups;
        if(end>W||y+h>cap)return;
        if(!start&&((s.LockedH>0&&s.LockedH!=h)||(t.NGroups>1&&t.H!=h)))return;
        if(!start)foreach(var need in t.NeedsLeft)if((s.Right&need)==0)return;
        for(int i=0;i<t.H;i++)if(((t.Rows[i]<<x)&blocked[y+i])!=0)return;
        int usedArea=s.UsedArea+t.Area;
        // The current band may grow downward, but its used left part cannot
        // be reused. Everything to the right or below is an optimistic bound.
        if(total-usedArea>rightPrefix[cap,0]-rightPrefix[y+h,0]+rightPrefix[y+h,end]-rightPrefix[y,end])return;
        int waste=s.Waste+(start?rightPrefix[y,0]-rightPrefix[s.Y,0]-s.OpenArea:0);
        int open=(start?0:s.OpenArea)+t.Area;
        int unlock=s.Unlock+t.Unlock,locked=t.NGroups>1?t.H:start?0:s.LockedH;
        ulong use=s.Used|t.Kinds;
        // Each remaining type must at least fit alongside the open band or
        // in some later band. This optimistic bound ignores other types.
        ulong possible=fits[W-end,locked>0?locked:cap-y]|fits[W,cap-y-h];
        if(((allKinds&~use)&~possible)!=0)return;
        long debt=s.BigDebt+t.BigDebt+y*t.SizeWeight;
        int leftInBand=rightPrefix[y+h,0]-rightPrefix[y,0]-rightPrefix[y+h,end]+rightPrefix[y,end];
        int internalWaste=leftInBand-open;
        var key=(3*waste+2*internalWaste+W-end,-end,y+h,-usedArea,debt,serial++);
        if(count<groups.Length)
        {
            var beam=beams[count];
            if(beam.Count>=BeamWidth&&key.CompareTo(beam[^1].Key)>=0)return;
            // A beam heuristic, not a proof of exhaustiveness: equivalent
            // frontiers do not fill all slots with permutations of one shape.
            int dupe=-1;
            for(int i=0;i<beam.Count;i++)
            {
                var a=beam[i];
                if(a.Used==use&&a.Y==y&&a.H==h&&a.EndX==end&&a.LockedH==locked&&a.Right==t.RightSide&&
                    a.Waste==waste&&a.Unlock==unlock&&a.OpenArea==open){dupe=i;break;}
            }
            if(dupe>=0){if(key.CompareTo(beam[dupe].Key)>=0)return;beam.RemoveAt(dupe);}
            var z=new State{Prev=s,Tile=t,Used=use,Right=t.RightSide,Y=y,H=h,EndX=end,LockedH=locked,
                UsedArea=usedArea,OpenArea=open,Waste=waste,Unlock=unlock,Count=count,BigDebt=debt,Serial=key.Item6,Key=key};
            int at=0;while(at<beam.Count&&key.CompareTo(beam[at].Key)>=0)at++;
            if(at==beam.Count)beam.Add(z);else beam.Insert(at,z);
            if(beam.Count>BeamWidth)beam.RemoveAt(beam.Count-1);
        }
        else
        {
            var last=new Layer(s,t,x,y);
            // Height was screened above, all groups have been placed, and
            // each non-wall item's exact left contact was checked when added.
            Assess(last,unlock,debt,y+h);
        }
    }

    void BuildTiles()
    {
        int tileSerial=0;
        for(int g=0;g<groups.Length;g++)
        {
            Check();
            var members=groups[g];
            var def=members.Select(j=>Array.FindIndex(items[j].Poses,a=>a.Orientation==0)).ToArray();
            var seen=new HashSet<string>(StringComparer.Ordinal);
            if(def.All(d=>d>=0))
            {
                int dx=members.Select((i,n)=>widths[i][def[n]]).Max(),dy=members.Select((i,n)=>heights[i][def[n]]).Max();
                for(int c=1;c<=members.Length&&c*dx<=W;c++)
                {
                    if(((members.Length+c-1)/c)*dy>cap)continue;
                    Add(members.Select((id,z)=>new Pin(id,def[z],z%c*dx,z/c*dy)).ToArray());
                }
            }
            // Allowed firearm exception: rectangular lattice of same-Y rows
            // with genuinely nonoverlapping, repeatable interlocking masks.
            if(members.Length>=2&&members.All(j=>items[j].Gun))
            {
                var first=items[members[0]];
                foreach(var a in first.Poses.Where(o=>o.W<=o.H))
                    foreach(var b in first.Poses.Where(o=>o.W<=o.H&&o.H==a.H))
                        for(int c=2;c<=members.Length;c++)
                        {
                            if(((members.Length+c-1)/c)*a.H>cap)continue;
                            var pins=new List<Pin>(members.Length);bool legal=true;
                            for(int row=0;row*c<members.Length&&legal;row++)
                            {
                                var used=new ulong[a.H];int last=-1;
                                for(int j=row*c;j<Math.Min(members.Length,(row+1)*c);j++)
                                {
                                    int id=members[j],o=(j-row*c)%2==0?a.Orientation:b.Orientation;
                                    int pi=Array.FindIndex(items[id].Poses,pp=>pp.Orientation==o);
                                    if(pi<0||heights[id][pi]!=a.H||widths[id][pi]>a.H){legal=false;break;}
                                    var mask=items[id].Poses[pi];
                                    int x=last+1;
                                    while(x+widths[id][pi]<=W&&mask.Cells.Any(v=>(used[v[1]]&(1UL<<(v[0]+x)))!=0))x++;
                                    if(x+widths[id][pi]>W){legal=false;break;}
                                    foreach(var v in mask.Cells)used[v[1]]|=1UL<<(v[0]+x);
                                    pins.Add(new(id,pi,x,row*a.H));last=x;
                                }
                            }
                            if(legal)Add(pins.ToArray());
                        }
            }

            void Add(Pin[] q)
            {
                Check();
                string key=string.Join(";",q.Select(v=>$"{v.Pose},{v.X},{v.Y}"));
                if(!seen.Add(key))return;
                if(Make(q,1UL<<g,1,tileSerial++) is {} tile)singles.Add(tile);
            }
        }
        tiles.AddRange(singles);
        var rectangular=singles.Where(s=>s.Area==s.W*s.H).GroupBy(s=>s.W);
        foreach(var g in rectangular)
        {
            var a=g.OrderByDescending(x=>x.Pins.Max(p=>areas[p.Id])).ThenBy(t=>t.Serial).ToArray();
            var added=new Dictionary<int,int>();
            for(int i=0;i<a.Length;i++)for(int j=i+1;j<a.Length;j++)
            {
                if((j&31)==0)Check();
                var p=a[i];var q=a[j];int h=p.H+q.H;
                if((p.Kinds&q.Kinds)!=0||h>cap||added.GetValueOrDefault(h)>=PairLimitPerSize)continue;
                var pins=p.Pins.Concat(q.Pins.Select(x=>x with{Y=x.Y+p.H})).ToArray();
                if(Make(pins,p.Kinds|q.Kinds,2,tileSerial++) is {} t)
                {tiles.Add(t);added[h]=added.GetValueOrDefault(h)+1;}
            }
        }
        // Ordering only breaks heuristic ties; final rank uses exact measures.
        tiles.Sort((a,b)=>(-a.W,-a.Area,a.H,a.Serial).CompareTo((-b.W,-b.Area,b.H,b.Serial)));
    }

    Tile? Make(Pin[] q,ulong kinds,int n,int tserial)
    {
        int w=0,h=0;
        foreach(var p in q){w=Math.Max(w,p.X+widths[p.Id][p.Pose]);h=Math.Max(h,p.Y+heights[p.Id][p.Pose]);}
        if(w>W||h>cap)return null;
        var owner=new int[w*h];
        var rows=new ulong[h];
        var roots=Enumerable.Range(0,q.Length).ToArray();
        int area=0;long debt=0,sizeWeight=0;
        for(int i=0;i<q.Length;i++)
        {
            var p=q[i];long weight=(long)areas[p.Id]*areas[p.Id];debt+=weight*p.Y;sizeWeight+=weight;
            foreach(var c in items[p.Id].Poses[p.Pose].Cells)
            {
                int x=p.X+c[0],y=p.Y+c[1],at=y*w+x;
                if(owner[at]!=0)return null;
                owner[at]=i+1;rows[y]|=1UL<<x;area++;
            }
        }
        var left=new List<ulong>();
        for(int i=0;i<q.Length;i++)
        {
            var p=q[i];ulong touches=0;bool hasOther=false;
            foreach(var c in items[p.Id].Poses[p.Pose].Cells)
            {
                int x=p.X+c[0],y=p.Y+c[1],at=y*w+x;
                if(x==0)touches|=1UL<<y;
                if(x>0)
                {
                    int other=owner[at-1]-1;
                    if(other>=0&&other!=i){hasOther=true;Join(i,other);}
                }
                if(y>0)
                {
                    int other=owner[at-w]-1;
                    if(other>=0&&other!=i)Join(i,other);
                }
            }
            if(!hasOther)
            {
                if(touches==0)return null;
                left.Add(touches);
            }
        }
        var connected=new Dictionary<int,int>();
        for(int i=0;i<q.Length;i++)
        {
            int g=kind[q[i].Id],r=Find(i);
            if(connected.TryGetValue(g,out int prev)&&prev!=r)return null;
            connected[g]=r;
        }
        var guns=q.Where(p=>items[p.Id].Gun).ToArray();var locked=new bool[guns.Length];
        for(int i=0;i<guns.Length;i++)for(int j=i+1;j<guns.Length;j++)
        {
            var a=guns[i];var b=guns[j];
            int aw=widths[a.Id][a.Pose],ah=heights[a.Id][a.Pose],bw=widths[b.Id][b.Pose],bh=heights[b.Id][b.Pose];
            if(aw<=ah&&bw<=bh&&ah==bh&&a.Y==b.Y&&Math.Min(a.X+aw,b.X+bw)>Math.Max(a.X,b.X))
            {locked[i]=true;locked[j]=true;}
        }
        ulong right=0;
        for(int y=0;y<h;y++)if((rows[y]&(1UL<<(w-1)))!=0)right|=1UL<<y;
        return new(kinds,n,w,h,area,locked.Count(v=>!v),q,rows,left.ToArray(),right,debt,sizeWeight,tserial);

        int Find(int i){while(roots[i]!=i){roots[i]=roots[roots[i]];i=roots[i];}return i;}
        void Join(int i,int j){if(kind[q[i].Id]==kind[q[j].Id])roots[Find(i)]=Find(j);}
    }

    void Assess(Layer leaf,int unlock,long debt,int h)
    {
        var pins=new List<Pin>(items.Length);
        var used=new ulong[H];
        var boxes=new ulong[H];
        int bottomStart=h;
        Add(leaf.Tile,leaf.X,leaf.Y);
        for(var s=leaf.Previous;s?.Tile!=null;s=s.Prev)Add(s.Tile,s.EndX-s.Tile.W,s.Y);
        int f=0;
        for(int y=0;y<bottomStart;y++)
        {
            int x=used[y]==0?0:64-DefaultBitOperations.LeadingZeroCount(used[y]);
            f+=DefaultBitOperations.PopCount((all&~(used[y]|blocked[y]))>>x);
        }
        if(best!=null&&best.Enclosed==0&&f>best.F)return;
        int enclosed=Enclosed(used,boxes,h);
        if(best!=null)
        {
            int zero=(enclosed!=0).CompareTo(best.Enclosed!=0);
            int tail=f.CompareTo(best.F);
            int cmp=zero;
            if(cmp==0)cmp=tail;
            if(cmp==0)cmp=debt.CompareTo(best.BigDebt);
            for(int y=0;y<H&&cmp==0;y++)cmp=best.RowFill[y].CompareTo(DefaultBitOperations.PopCount(used[y]));
            if(cmp==0)cmp=enclosed.CompareTo(best.Enclosed);
            if(cmp==0)cmp=h.CompareTo(best.H);
            if(cmp>=0)return;
        }
        best=new(pins.ToArray(),h,f,enclosed,unlock,debt,used.Select(y=>DefaultBitOperations.PopCount(y)).ToArray());

        void Add(Tile t,int x,int y)
        {
            for(int j=0;j<t.H;j++)used[y+j]|=t.Rows[j]<<x;
            foreach(var p in t.Pins)
            {
                var z=p with{X=p.X+x,Y=p.Y+y};
                pins.Add(z);
                int ph=heights[z.Id][z.Pose];
                if(z.Y+ph==h)bottomStart=Math.Min(bottomStart,z.Y);
                if(items[z.Id].Gun)
                {
                    ulong span=((1UL<<widths[z.Id][z.Pose])-1)<<z.X;
                    for(int j=z.Y;j<z.Y+ph;j++)boxes[j]|=span;
                }
            }
        }
    }

    int Enclosed(ulong[] used,ulong[] boxes,int height)
    {
        var free=new ulong[H];var open=new ulong[H];
        for(int y=0;y<H;y++)free[y]=all&~(used[y]|blocked[y]);
        for(int y=Math.Min(height,H-1);y<H;y++)open[y]=free[y];
        // Flood through exact free cells before excluding firearm cavities.
        bool changed;
        do
        {
            changed=false;
            for(int sweep=0;sweep<2;sweep++)for(int row=0;row<H;row++)
            {
                int y=sweep==0?H-1-row:row;ulong reach=open[y];
                if(y>0)reach|=open[y-1];if(y<H-1)reach|=open[y+1];reach&=free[y];
                while(true)
                {
                    ulong expanded=reach|(((reach<<1)|(reach>>1))&free[y]);
                    if(expanded==reach)break;
                    reach=expanded;
                }
                if(reach!=open[y]){changed=true;open[y]=reach;}
            }
        }while(changed);
        int count=0;
        for(int y=0;y<H;y++)count+=DefaultBitOperations.PopCount(free[y]&~(open[y]|boxes[y]));
        return count;
    }
}
