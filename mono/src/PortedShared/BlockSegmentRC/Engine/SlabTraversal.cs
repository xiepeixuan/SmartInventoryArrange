using System.Numerics;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    // Same first-free slab/residual traversal as mini-review. On ordinary boards
    // hot path uses value words; arbitrary larger boards retain precise BigInteger.
    private readonly struct Board : IEquatable<Board>
    {
        private readonly ulong a,b,c,d,e,f,g,h;
        private readonly BigInteger wide;
        internal Board(BigInteger x)
        {
            if(x.GetByteCount(isUnsigned:true)>64){wide=x;a=b=c=d=e=f=g=h=0;return;}
            Span<ulong> lanes=stackalloc ulong[8];lanes.Clear();
            x.TryWriteBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(lanes),out _,isUnsigned:true);
            a=lanes[0];b=lanes[1];c=lanes[2];d=lanes[3];e=lanes[4];f=lanes[5];g=lanes[6];h=lanes[7];wide=0;
        }
        private Board(ulong a,ulong b,ulong c,ulong d,ulong e,ulong f,ulong g,ulong h)
        {this.a=a;this.b=b;this.c=c;this.d=d;this.e=e;this.f=f;this.g=g;this.h=h;wide=0;}
        internal BigInteger ToBig()
        {
            if(!wide.IsZero)return wide;
            Span<ulong> w=stackalloc ulong[8]{a,b,c,d,e,f,g,h};
            return new BigInteger(System.Runtime.InteropServices.MemoryMarshal.AsBytes(w),isUnsigned:true);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Intersects(in Board o)
            =>wide.IsZero&&o.wide.IsZero?((a&o.a)|(b&o.b)|(c&o.c)|(d&o.d)|(e&o.e)|(f&o.f)|(g&o.g)|(h&o.h))!=0:(ToBig()&o.ToBig())!=0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Board Union(in Board o)=>wide.IsZero&&o.wide.IsZero?
            new(a|o.a,b|o.b,c|o.c,d|o.d,e|o.e,f|o.f,g|o.g,h|o.h):new(ToBig()|o.ToBig());
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool SubsetOf(in Board o)
            =>wide.IsZero&&o.wide.IsZero?((a&~o.a)|(b&~o.b)|(c&~o.c)|(d&~o.d)|(e&~o.e)|(f&~o.f)|(g&~o.g)|(h&~o.h))==0:(ToBig()&~o.ToBig())==0;
        internal Board Minus(in Board o)=>wide.IsZero&&o.wide.IsZero?
            new(a&~o.a,b&~o.b,c&~o.c,d&~o.d,e&~o.e,f&~o.f,g&~o.g,h&~o.h):new(ToBig()&~o.ToBig());
        internal Board ShiftNarrow(int shift)
        {
            int words=shift>>6,k=shift&63;
            static ulong Get(in Board b,int s)=>s switch {0=>b.a,1=>b.b,2=>b.c,3=>b.d,4=>b.e,5=>b.f,6=>b.g,7=>b.h,_=>0};
            static ulong At(in Board b,int s,int k)=>k==0?Get(b,s):(Get(b,s)<<k)|(Get(b,s-1)>>(64-k));
            return new(At(this,-words,k),At(this,1-words,k),At(this,2-words,k),At(this,3-words,k),
                At(this,4-words,k),At(this,5-words,k),At(this,6-words,k),At(this,7-words,k));
        }
        internal int First()
        {
            if(!wide.IsZero)return DefaultBlockSegmentGenerator.First(wide);
            if(a!=0)return Low(a);if(b!=0)return 64+Low(b);if(c!=0)return 128+Low(c);if(d!=0)return 192+Low(d);
            if(e!=0)return 256+Low(e);if(f!=0)return 320+Low(f);if(g!=0)return 384+Low(g);if(h!=0)return 448+Low(h);
            return -1;
        }
        private static int Low(ulong x)
        {
            int n=0;if((uint)x==0){n+=32;x>>=32;}if((ushort)x==0){n+=16;x>>=16;}if((byte)x==0){n+=8;x>>=8;}
            if((x&15)==0){n+=4;x>>=4;}if((x&3)==0){n+=2;x>>=2;}return n+(int)((x&1)^1UL);
        }
        public bool Equals(Board o)=>a==o.a&&b==o.b&&c==o.c&&d==o.d&&e==o.e&&f==o.f&&g==o.g&&h==o.h&&wide==o.wide;
        public override bool Equals(object? o)=>o is Board other&&Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                ulong key=(a*31+b)*31+c;key=((key*31+d)*31+e)*31+f;key=(key*31+g)*31+h;
                return ((int)key^(int)(key>>32))*31+wide.GetHashCode();
            }
        }
    }
    private readonly record struct RootStart(Block? Sidebar,int Height);
    private readonly record struct SlabOption(Block Block,int X,int Y,Board Occupied,Board Gun);
    private readonly record struct SlabDead(BigInteger Groups,Board Free,Board Occupied,Board Gun);
    private readonly List<SlabOption> _slabPicks=new();
    private PooledSlabSet<SlabDead>? _slabDead;
    private SlabOption[][] _slabOptions=Array.Empty<SlabOption[]>();
    private int _slabOptionCount;
    private int[][] _residualIndices=Array.Empty<int[]>();
    private int[] _regularIndices=Array.Empty<int>();
    private readonly Dictionary<(int Y,int Height),Band?> _bandCache=new();
    private sealed record Band(Board Target,int Cells);
    private Board[] _miniCells=Array.Empty<Board>();
    private Block[] _regular=Array.Empty<Block>(),_byRootHeight=Array.Empty<Block>();
    private (Board Cells,Board Gun)[] _miniShapes=Array.Empty<(Board,Board)>();
    private Board _blockedBoard;
    private int _miniHeight=-1,_miniVersion=-1;
    private int _area;
    private readonly BudgetPlan _budget;
    private readonly CancellationToken _cancel;
    private int _scheduledRoots,_rounds;
    private const long _compatWork=0;
    private readonly List<int> _rootHeights=new();

    private void SetupSlabBoard()
    {
        if(_miniHeight==_height&&_miniVersion==_blocks.Count)return;
        Charge(WorkStage.Slab,900+420L*_wide*_p.Width*_height+230L*_blocks.Count);
        _miniHeight=_height;_miniVersion=_blocks.Count;
        ReleaseOptionRows();
        _slabOptions=new SlabOption[_p.Width*_height][];
        _slabOptionCount=_ordered.Length;
        _residualIndices=new int[_slabOptions.Length][];
        _regularIndices=Enumerable.Range(0,_ordered.Length).Where(i=>_ordered[i].Regular).ToArray();
        _miniShapes=_p.Width*_p.Height<=512?_ordered.Select(b=>(new Board(b.Bits),new Board(b.GunBits))).ToArray():
            Array.Empty<(Board,Board)>();
        _blockedBoard=new Board(_blocked);
        _bandCache.Clear();
        if(_miniCells.Length<_slabOptions.Length)
            _miniCells=Enumerable.Range(0,_slabOptions.Length).Select(i=>new Board(BigInteger.One<<i)).ToArray();
        _area=_p.Items.Sum(i=>i.Area);
        // Order intentionally matches the released mini-review stream.
        _regular=_ordered.Where(b=>b.Regular).ToArray();
        _byRootHeight=_regular.OrderByDescending(b=>b.Area).ThenByDescending(b=>b.Width).ToArray();
    }
    private void ReleaseOptionRows()
    {
        foreach(var row in _slabOptions)if(row!=null)ArrayPool<SlabOption>.Shared.Return(row,true);
        _slabOptions=Array.Empty<SlabOption[]>();
    }
    public void Dispose()=>ReleaseOptionRows();
    private SlabOption[] OptionsAt(int at,WorkStage stage)
    {
        if(_slabOptions[at]!=null)return _slabOptions[at];
        Charge(stage,360+230L*_wide*_ordered.Length);
        int x=at%_p.Width,y=at/_p.Width;
        var options=ArrayPool<SlabOption>.Shared.Rent(_ordered.Length);
        for(int j=0;j<_ordered.Length;j++)
        {
            var b=_ordered[j];int bx=x-b.PivotX;
            var prior=new SlabOption(b,bx,y,default,default);
            if(_miniShapes.Length!=0)
            {
                if(bx>=0&&bx+b.Width<=_p.Width&&y+b.Height<=_height)
                {
                    int shift=y*_p.Width+bx;
                    Board cells=_miniShapes[j].Cells.ShiftNarrow(shift);
                    if(!cells.Intersects(_blockedBoard))
                    {options[j]=new(b,bx,y,cells,_miniShapes[j].Gun.ShiftNarrow(shift));continue;}
                }
                prior=prior with{X=-1};
            }
            else if(Place(b,bx,y,_blocked,out var bits))prior=new(b,bx,y,new Board(bits),new Board(GunBox(b,bx,y)));
            else prior=prior with{X=-1};
            options[j]=prior;
        }
        return _slabOptions[at]=options;
    }

    private bool MiniCapture()
    {
        Charge(WorkStage.Witness,1100+230L*_p.Items.Count);
        foreach(var s in _slabPicks)foreach(var q in s.Block.Slots)
            _placed.Add(q with{X=q.X+s.X,Y=q.Y+s.Y});
        try{return Capture();}
        finally{_placed.Clear();}
    }
    private int StartRow(int y,BigInteger used)
    {
        // y only advances; the first free row above y does not become a slab.
        int at=First((_available&~used)>>(y*_p.Width));
        return at<0?_height:y+at/_p.Width;
    }
    private int[] Heights(int y,BigInteger gs)
    {
        Charge(WorkStage.Slab,450+90L*_wide*_byRootHeight.Length);
        return _byRootHeight.Where(b=>(b.Groups&gs)==0&&b.Height+y<=_height).Select(b=>b.Height).Distinct().ToArray();
    }
    private Band? BandAt(int y,int height)
    {
        if(_bandCache.TryGetValue((y,height),out var band))return band;
        Charge(WorkStage.Slab,310L*_wide*height+130L*_wide*_p.Width*height);
        BigInteger rowMask=(BigInteger.One<<_p.Width)-1;
        BigInteger first=(_blocked>>(y*_p.Width))&rowMask;
        for(int i=1;i<height;i++)if(((_blocked>>((y+i)*_p.Width))&rowMask)!=first)
        {_bandCache[(y,height)]=null;return null;}
        BigInteger target=(((BigInteger.One<<(height*_p.Width))-1)<<(y*_p.Width))&~_blocked;
        band=target==0?null:new(new Board(target),Pop(target));_bandCache[(y,height)]=band;return band;
    }

    private void MiniSlabs(int start,BigInteger groups,BigInteger used,int area,int depth,int rootHeight=-1)
    {
        if(_hit)return;
        Charge(WorkStage.Slab,580L*_wide);
        if(groups==_allGroups){MiniCapture();return;}
        int y=StartRow(start,used);
        if(y>=_height)return;
        var usedBoard=new Board(used);
        foreach(int height in Heights(y,groups))
        {
            Charge(WorkStage.Slab,95L);
            if(rootHeight==0||rootHeight>0&&height!=rootHeight)continue;
            var band=BandAt(y,height);if(band==null)continue;
            if(depth==0&&_rootHeights.Count<128)_rootHeights.Add(height);
            var rest=band.Target.Minus(usedBoard);
            if(used!=_blocked)Charge(WorkStage.Slab,105L*_wide*band.Cells);
            int areaHere=used==_blocked||band.Target.Intersects(new Board(used&~_blocked))==false?band.Cells:Pop(rest.ToBig());
            using var failed=new PooledSlabSet<(BigInteger,Board)>();
            Fill(groups,rest,areaHere);
            if(_hit)return;
            bool Fill(BigInteger gs,in Board leftBits,int left)
            {
                if(_hit)return false;
                Charge(WorkStage.Slab,260L*_wide);
                int at=leftBits.First();
                if(at<0){_slabBands++;MiniSlabs(y+height,gs,usedBoard.Union(band.Target).ToBig(),area+areaHere,depth+1);return true;}
                var state=(gs,leftBits);
                if(failed.Contains(state)){_bandMemoHits++;return false;}
                if(!AreaPossible(gs,left))return false;
                bool tiled=false;
                int yy=at/_p.Width;
                var options=OptionsAt(at,WorkStage.Slab);
                Charge(WorkStage.Slab,39L*_wide*_regularIndices.Length);
                foreach(int i in _regularIndices)
                {
                    ref readonly var q=ref options[i];
                    var b=q.Block;
                    if((b.Groups&gs)!=0||yy+b.Height>y+height)continue;
                    if(!Spend(true))return tiled;
                    Charge(WorkStage.Slab,75L*_wide);
                    if(b.Area>left)continue;
                    var option=q;
                    if(b.PivotX!=0)
                    {
                        int x=at%_p.Width;
                        if(!Place(b,x,yy,_blocked,out var bits))continue;
                        option=new(b,x,yy,new Board(bits),new Board(GunBox(b,x,yy)));
                    }
                    if(option.X<0||!option.Occupied.SubsetOf(leftBits))continue;
                    _slabPicks.Add(option);
                    tiled|=Fill(gs|b.Groups,leftBits.Minus(option.Occupied),left-b.Area);
                    _slabPicks.RemoveAt(_slabPicks.Count-1);if(_hit)return tiled;
                }
                if(!tiled&&!_hit&&failed.Count<200000)failed.Add(state);
                return tiled;
            }
        }
        if(rootHeight>0)return;
        _slabResiduals++;
        Charge(WorkStage.SlabResidual,600+105L*_wide*_p.Width*(_height-y)+200L*_wide*_slabPicks.Count);
        int free=Pop(_available&~used),air=free-(_area-area);
        if(air<0)return;
        var occupied=new Board(used&~_blocked);
        Board gun=default;
        foreach(var pick in _slabPicks){var bits=new Board(GunBox(pick.Block,pick.X,pick.Y));gun=gun.Union(bits);}
        var available=new Board(_available&~used);
        var voids=new List<(BigInteger Bits,int Perimeter,int Width)>();
        if(air==0)voids.Add((0,0,0));
        else for(int width=1;width<=_p.Width;width++)
        {
            Charge(WorkStage.SlabResidual,70L);
            int rows=(air+width-1)/width;if(rows>_height-y)continue;
            for(int side=0;side<2;side++)
            {
                Charge(WorkStage.SlabResidual,130L*_wide*rows);
                BigInteger bits=0;int n=air;
                for(int yy=_height-1;yy>=_height-rows;yy--)
                {
                    int take=Math.Min(n,width);n-=take;
                    int x=side==0?_p.Width-take:0;
                    bits|=((BigInteger.One<<take)-1)<<(yy*_p.Width+x);
                }
                if((bits&used)==0)voids.Add((bits,2*(width+rows),width));
            }
        }
        foreach(var v in voids.OrderBy(a=>a.Perimeter).ThenBy(a=>a.Width))
        {
            if(_hit)break;
            Charge(WorkStage.SlabResidual,180L*_wide);
            MiniExact(groups,available.Minus(new Board(v.Bits)),occupied,gun,0);
        }
        if(!_hit)MiniExact(groups,available,occupied,gun,air);
    }
    private bool MiniExact(BigInteger groups,in Board free,in Board occupied,in Board gun,int air)
    {
        if(_hit)return false;_nodes++;
        Charge(WorkStage.SlabResidual,290L*_wide);
        if(groups==_allGroups)return MiniCapture();
        int at=free.First();if(at<0)return false;
        var state=new SlabDead(groups,free,occupied,gun);
        if(_slabDead!.Contains(state))return false;
        bool witnessed=false;
        var options=OptionsAt(at,WorkStage.SlabResidual);
        if(_residualIndices[at]==null)
        {
            Charge(WorkStage.SlabResidual,75+20L*_slabOptionCount);
            var keep=new List<int>();
            for(int i=0;i<_slabOptionCount;i++)if(options[i].X>=0)keep.Add(i);
            _residualIndices[at]=keep.ToArray();
        }
        var indices=_residualIndices[at];
        Charge(WorkStage.SlabResidual,32L*_wide*indices.Length);
        foreach(int index in indices)
        {
            ref readonly var q=ref options[index];
            if((q.Block.Groups&groups)!=0)continue;
            // Count the same attempted blocks (including misses) as mini-review.
            if(!Spend())return witnessed;
            Charge(WorkStage.SlabResidual,65L*_wide);
            if(!q.Occupied.SubsetOf(free))continue;
            _slabPicks.Add(q);
            witnessed|=MiniExact(groups|q.Block.Groups,free.Minus(q.Occupied),occupied.Union(q.Occupied),gun.Union(q.Gun),air);
            _slabPicks.RemoveAt(_slabPicks.Count-1);if(_hit)return witnessed;
        }
        if(air>0&&Spend())witnessed|=MiniExact(groups,free.Minus(_miniCells[at]),occupied,gun,air-1);
        if(!witnessed&&!_hit&&_slabDead.Count<200000)_slabDead.Add(state);
        return witnessed;
    }
    private Block[] Sidebars()
    {
        Charge(WorkStage.Slab,1200+320L*_groups.Length+90L*_blocks.Count);
        int dominant=_groups.Select(g=>g[0].Orientations.FirstOrDefault(o=>o.GameOrientation==0))
            .Where(o=>o!=null&&o.Mask.Area==o.Mask.Width*o.Mask.Height&&o.Mask.Width>1)
            .Select(o=>o!.Mask.Width).Distinct()
            .OrderByDescending(w=>_groups.Where(g=>g[0].Orientations.Any(o=>o.GameOrientation==0&&o.Mask.Width==w))
                .Sum(g=>g.Sum(i=>i.Area))).ThenByDescending(w=>w).FirstOrDefault();
        if(dominant==0||_p.Width%dominant==0)return Array.Empty<Block>();
        int strip=_p.Width%dominant;
        return _ordered.Where(b=>b.Regular&&b.Width==strip)
            .OrderByDescending(b=>b.Height).ThenByDescending(b=>b.Area).ThenBy(b=>b.Id).ToArray();
    }
    private void Sidebar(Block b,int rootHeight)
    {
        if(!Spend(true))return;
        Charge(WorkStage.Slab,550L*_wide);
        int x=_p.Width-b.Width;_sidebarPlans++;
        if(!Place(b,x,0,_blocked,out var bits))return;
        _slabPicks.Add(new(b,x,0,default,default));
        MiniSlabs(0,b.Groups,_blocked|bits,b.Area,0,rootHeight);
        _slabPicks.Clear();
    }

    // Rotate all root heights (including bare residual) from the first round.
    // Completed roots are not rerun; a yielded root never marks an unfinished state dead.
    private void SearchMini(long end,Func<Candidate,bool> alreadyGood)
    {
        SetupSlabBoard();
        using var dead=new PooledSlabSet<SlabDead>();_slabDead=dead;
        _slabPicks.Clear();
        var sides=Sidebars();
        var roots=new List<RootStart>();
        foreach(var side in new Block?[]{null}.Concat(sides))
        {
            Charge(WorkStage.Slab,360L*_wide);
            BigInteger groups=0,used=_blocked;
            if(side!=null){if(!Place(side,_p.Width-side.Width,0,_blocked,out var bits))continue;groups=side.Groups;used|=bits;}
            int y=StartRow(0,used);if(y>=_height&&groups!=_allGroups)continue;
            roots.Add(new(side,0));
            roots.AddRange(Heights(y,groups).Select(h=>new RootStart(side,h)));
        }
        Fair(roots,end,WorkStage.Slab,alreadyGood,root=>
        {
            if(root.Sidebar is { } side)Sidebar(side,root.Height);
            else MiniSlabs(0,0,_blocked,0,0,root.Height);
        },()=>{_slabPicks.Clear();_placed.Clear();});
    }
}

