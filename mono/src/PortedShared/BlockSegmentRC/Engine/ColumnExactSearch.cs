using System.Diagnostics;
using System.Numerics;
namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    private readonly record struct GraphKey(int Height,int LibraryVersion,BigInteger Groups,BigInteger Occupied,BigInteger Optional);
    private readonly record struct ResidualKey(int Height,int LibraryVersion,BigInteger Groups,BigInteger Occupied,BigInteger Gunbox);
    // Keep these per solve: cache history must not affect which frontier is affordable.
    private (GraphKey Key,BitsetCoverGraph Graph,BigInteger[] Voids)? _lastGraph;
    private readonly HashSet<ResidualKey> _coverDead=new();
    private int _coverDeadHits;
    private sealed record TemplateSet(Placement[][] Patterns,long ChargedNs,long RawNs);
    private static readonly Dictionary<string,TemplateSet> GunTemplates=new(StringComparer.Ordinal);
    private int _gunTemplateCacheHits,_gunTemplateCacheMisses;
    private long _firstSolutionWork=-1,_bestSolutionWork=-1;
    private Candidate? _bestSeen;
    private int _graphCacheHits,_graphBuilds,_coverCalls,_columnBands;
    private double _graphBuildMs;
    private long _matrixWords;
    private readonly Dictionary<int,(int Area,int Aspect)> _blockPrimary=new();
    private Dictionary<string,string>? _primaryDocs;
    private readonly Dictionary<(int Version,int Height,int Width,BigInteger Groups),int[]> _widthOptions=new();
    private Dictionary<int,Block[]> _rectanglesByWidth=new();
    private Block[] _columnRectangles=Array.Empty<Block>();
    private int _rectangleVersion=-1;

    private (int Area,int Aspect) Primary(Block b)
    {
        if(_blockPrimary.TryGetValue(b.Id,out var score))return score;
        Charge(_expanded?WorkStage.Columns:WorkStage.Library,1850+570L*b.Slots.Length);
        var docs=_primaryDocs??= _p.Items.ToDictionary(i=>i.StableId,i=>i.ItemId,StringComparer.Ordinal);
        score=b.Slots.GroupBy(q=>docs[q.StableId],StringComparer.Ordinal).Select(g=>
        {
            int w=g.Max(q=>q.X+q.Mask.Width)-g.Min(q=>q.X),h=g.Max(q=>q.Y+q.Mask.Height)-g.Min(q=>q.Y);
            return(Area:g.Sum(q=>q.Mask.Area),Aspect:Math.Abs(w-h));
        }).OrderByDescending(g=>g.Area).ThenBy(g=>g.Aspect).First();
        _blockPrimary.Add(b.Id,score);return score;
    }
    private readonly List<string> _firstBands=new();
    private readonly List<(Block B,int X,int Y)> _columnPicks=new();

    private void LoadLibrary()
    {
        Charge(WorkStage.Library,460L*_p.Items.Count+150L*_occupiedArea+180L*_p.Usable.Length);
        BuildL1AndIrregular();
        foreach(var b in _blocks)Primary(b);
    }
    private bool _expanded;
    private int _miniBlockCount=-1;
    private Block[]? _extensions;
    private string[]? _extensionKeys;
    private void TakeExtensions()
    {
        Charge(WorkStage.Library,850+160L*_blocks.Count);
        if(_extensions!=null){_blocks.AddRange(_extensions);_templateKeys.UnionWith(_extensionKeys!);return;}
        var originalKeys=new HashSet<string>(_templateKeys,StringComparer.Ordinal);
        BuildCornerCompletions();BuildCombinedGuns();
        _extensions=_blocks.Skip(_miniBlockCount).ToArray();_extensionKeys=_templateKeys.Where(k=>!originalKeys.Contains(k)).ToArray();
    }
    public void ReturnToSlabs()
    {
        if(!_expanded)return;
        Charge(WorkStage.Library,850+180L*(_blocks.Count-_miniBlockCount));
        _blocks.RemoveRange(_miniBlockCount,_blocks.Count-_miniBlockCount);
        _templateKeys.ExceptWith(_extensionKeys!);
        _lastGraph=null;_coverDead.Clear();_residualFrontiers.Clear();_residualFifo.Clear();_widthOptions.Clear();_expanded=false;
    }
    public void Expand()
    {
        if(_expanded)return;
        _expanded=true;_miniBlockCount=_blocks.Count;TakeExtensions();
    }
    private BigInteger Rectangle(int width,int height,int x=0,int y=0)
    {
        BigInteger bits=0,row=(BigInteger.One<<width)-1;
        for(int j=0;j<height;j++)bits|=row<<((y+j)*_p.Width+x);
        return bits;
    }
    private void BuildCornerCompletions()
    {
        Charge(WorkStage.Library,150+65L*_blocks.Count);
        var source=_blocks.ToArray();
        foreach(var b in source.Where(b=>b.Regular&&!b.Rectangle))
        {
            Charge(WorkStage.Library,570+220L*_wide*b.Height);
            var gap=Rectangle(b.Width,b.Height)^b.Bits;
            if(gap==0)continue;
            var positions=new List<int>();for(int at=First(gap);at>=0;at=First(gap)){Charge(WorkStage.Library,200L*_wide);positions.Add(at);gap&=~(BigInteger.One<<at);}
            int x=positions.Min(a=>a%_p.Width),y=positions.Min(a=>a/_p.Width);
            int w=positions.Max(a=>a%_p.Width)-x+1,h=positions.Max(a=>a/_p.Width)-y+1;
            if(positions.Count!=w*h)continue;
            Charge(WorkStage.Library,65L*_wide*source.Length);
            foreach(var c in source.Where(c=>c.Regular&&c.Rectangle&&c.Width==w&&c.Height==h&&(c.Groups&b.Groups)==0))
                Add(b.Slots.Concat(c.Slots.Select(a=>a with{X=a.X+x,Y=a.Y+y})));
        }
    }
    private void BuildCombinedGuns()
    {
        Charge(WorkStage.Library,550+170L*_p.Items.Count);
        var guns=_p.Items.Where(i=>_gunIds.Contains(i.StableId)).ToArray();
        if(guns.Select(i=>i.ItemId).Distinct(StringComparer.Ordinal).Count()<2)return;
        foreach(var pattern in IrregularPatterns(guns,true))Add(pattern);
    }
    private Placement[][] IrregularPatterns(LayoutItem[] items,bool combined)
    {
        // Key contains only this gun set, legal masks/categories and requested dimensions.
        // Ordinary goods, caller coordinates, fixed items and disabled cells do not enter it.
        Charge(WorkStage.Template,1700+75L*_p.Usable.Length+1100L*items.Length);
        var full=new bool[_p.Width,_p.Height];for(int y=0;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)full[x,y]=true;
        var description=new LayoutProblem{Width=_p.Width,Height=_p.Height,Usable=full,Items=items,CategoryOrder=_p.CategoryOrder};
        string key=(combined?"mixed/":"single/")+GlobalArrangeController.ProblemSignature(description);
        lock(GunTemplates)
        {
            if(_ledger!=null&&GunTemplates.TryGetValue(key,out var cached))
            {
                _ledger.DebitCalibrated(WorkStage.Template,cached.ChargedNs,cached.RawNs);
                _gunTemplateCacheHits++;return cached.Patterns;
            }
            long before=_ledger?.Used??0;
            long beforeRaw=_ledger?.RawFor(WorkStage.Template)??0;
            _gunTemplateCacheMisses++;
            int minimum=items.Min(i=>i.Orientations.Min(o=>o.Mask.Width));
            if(combined)minimum=Math.Max(items.Max(i=>i.Orientations.Min(o=>o.Mask.Width)),(items.Sum(i=>i.Area)+_p.Height-1)/_p.Height);
            // Wide representative first. A second single-family width probes a
            // snug block rather than rebuilding the same result at every width.
            var widths=combined?new[]{_p.Width}:new[]{_p.Width,Math.Max(minimum,items.Max(i=>i.Orientations.Min(o=>o.Mask.Width)))};
            var results=new List<Placement[]>();
            foreach(int width in widths.Distinct().Where(w=>w>=minimum&&w<=_p.Width))
            {
                Charge(WorkStage.Template,55_000+130L*width*_p.Height+1200L*items.Length);
                var usable=new bool[width,_p.Height];for(int y=0;y<_p.Height;y++)for(int x=0;x<width;x++)usable[x,y]=true;
                var sub=new LayoutProblem{Width=width,Height=_p.Height,Usable=usable,Items=items,CategoryOrder=_p.CategoryOrder};
                _legacyTemplateCalls++;
                var progress=TemplateAccounting.Run(sub,_ledger,_cancel);_templateNodes+=progress.TotalNodes;
                if(progress.TotalNodes>=4000)_legacyTemplateBudgetHits++;
                Charge(WorkStage.Template,12_000+180L*sub.Usable.Length+1000L*items.Length);
                foreach(var q in progress.Layouts)
                {
                    Charge(WorkStage.Template,1000+260L*sub.Usable.Length+1100L*items.Length);
                    if(BlockSegmentChecks.Validate(sub,q)==""){results.Add(q);break;}
                }
            }
            var value=results.ToArray();
            if(_ledger!=null){if(GunTemplates.Count>=128)GunTemplates.Clear();GunTemplates.Add(key,
                new(value,_ledger.Used-before,_ledger.RawFor(WorkStage.Template)-beforeRaw));}
            return value;
        }
    }
    private readonly record struct ColumnRoot(Block? Gun,int Height);
    private void SearchColumnsAndCovers(long end,Func<Candidate,bool> good)
    {
        Charge(WorkStage.Columns,850+110L*_p.Items.Count+75L*_blocks.Count);
        _columnPicks.Clear();
        BigInteger gunGroups=0;
        for(int i=0;i<_groups.Length;i++)if(_groups[i].Any(g=>_gunIds.Contains(g.StableId)))gunGroups|=BigInteger.One<<i;
        var heights=_ordered.Where(b=>b.Regular&&b.Rectangle).OrderByDescending(b=>Primary(b).Area)
            .ThenBy(b=>Primary(b).Aspect).ThenByDescending(b=>b.Area).ThenBy(b=>b.Id)
            .Select(b=>b.Height).Where(h=>h<=_height).Concat(Enumerable.Range(1,_height)).Distinct().ToArray();
        var guns=gunGroups==0?Array.Empty<Block>():_ordered.Where(b=>b.Groups==gunGroups).OrderBy(b=>b.Height)
            .ThenByDescending(b=>b.Width).ThenBy(b=>b.Id).ToArray();
        var roots=new List<ColumnRoot>();
        for(int i=0;i<Math.Max(heights.Length,guns.Length);i++)
        {
            if(i<guns.Length)roots.Add(new(guns[i],0));
            if(i==0)roots.Add(new(null,0));
            if(i<heights.Length)roots.Add(new(null,heights[i]));
        }
        Fair(roots,end,WorkStage.Columns,good,root=>
        {
            if(root.Gun is { } b)
            {
                for(int y=0;y+b.Height<=_height;y++)for(int x=0;x+b.Width<=_p.Width;x++)
                {
                    if(_hit)return;if(!Spend(true))return;
                    Charge(WorkStage.Columns,330L*_wide);
                    if(!Place(b,x,y,_blocked,out var bits))continue;
                    _columnPicks.Add((b,x,y));TryCover(b.Groups,bits,GunBox(b,x,y));_columnPicks.Clear();
                }
            }
            else if(root.Height==0)TryCover(0,0,0);
            else Columns(0,0,0,0,0,root.Height);
        },()=>{_columnPicks.Clear();_placed.Clear();},
          (root,q)=>root.Gun!=null?Math.Min(GenerationWork.AllowanceNs,Math.Max(24_000_000,q*7)):
            root.Height==0?Math.Min(GenerationWork.AllowanceNs,q*4):q);
    }
    private void Columns(int y,BigInteger groups,BigInteger occupied,BigInteger gunbox,int depth,int rootHeight=0)
    {
        if(_hit)return;
        Charge(WorkStage.Columns,450L*_wide);
        // A completed exact-cover proof dominates every further regular-column refinement:
        // those placements and voids are subsets of the same residual row universe.
        if(_coverDead.Contains(new ResidualKey(_height,_blocks.Count,groups,occupied,gunbox))){_coverDeadHits++;return;}
        if(groups==_allGroups){WithPrefix(()=>Capture());return;}
        while(y<_height&&(((_available&~occupied)>>(y*_p.Width))&((BigInteger.One<<_p.Width)-1))==0)
        {Charge(WorkStage.Columns,115L*_wide);y++;}
        if(y>=_height)return;
        // Do not bury every alternative first band below an unbounded residual DFS.
        // First explicitly construct two completed bands; exact coverage then sees the smaller tail.
        if(depth>=2)
        {
            TryCover(groups,occupied,gunbox);
            if(_hit||_coverDead.Contains(new ResidualKey(_height,_blocks.Count,groups,occupied,gunbox)))return;
        }
        Charge(WorkStage.Columns,950+125L*_wide*_blocks.Count);
        if(_rectangleVersion!=_blocks.Count)
        {
            Charge(WorkStage.Columns,650+570L*_blocks.Count);
            _columnRectangles=_blocks.Where(b=>b.Regular&&b.Rectangle).OrderByDescending(b=>Primary(b).Area)
                .ThenBy(b=>Primary(b).Aspect).ThenByDescending(b=>b.Area).ThenBy(b=>b.Id).ToArray();
            _rectanglesByWidth=_columnRectangles.GroupBy(b=>b.Width).ToDictionary(g=>g.Key,g=>g.ToArray());
            _rectangleVersion=_blocks.Count;
        }
        var heights=rootHeight!=0?new[]{rootHeight}:_columnRectangles.Where(b=>(b.Groups&groups)==0).Select(b=>b.Height).Where(h=>y+h<=_height)
            .Concat(Enumerable.Range(1,_height-y)).Distinct().ToArray();
        foreach(int height in heights)
        {
            if(height+y>_height)continue;
            Charge(WorkStage.Columns,260+125L*_wide*height);
            BigInteger profile=(_blocked>>(y*_p.Width))&((BigInteger.One<<_p.Width)-1);
            bool constant=true;for(int j=1;j<height;j++)if(((_blocked>>((y+j)*_p.Width))&((BigInteger.One<<_p.Width)-1))!=profile){constant=false;break;}
            if(!constant)continue;
            var failed=new HashSet<(int,BigInteger)>();
            FillAcross(0,groups,occupied,gunbox);
            if(_hit)return;
            bool FillAcross(int x,BigInteger gs,BigInteger oc,BigInteger gb)
            {
                Charge(WorkStage.Columns,270L*_wide);
                while(x<_p.Width&&((profile>>x)&BigInteger.One)!=0)x++;
                if(x==_p.Width)
                {
                    _columnBands++;if(_firstBands.Count<24)_firstBands.Add($"y={y},h={height},groups={gs}");
                    Columns(y+height,gs,oc,gb,depth+1);return true;
                }
                var state=(x,gs);if(failed.Contains(state)){_bandMemoHits++;return false;}
                int end=x;while(end<_p.Width&&((profile>>end)&BigInteger.One)==0)end++;
                bool tiled=false;
                foreach(int width in WidthOptions(height,end-x,gs))
                    tiled|=Stack(0,width,gs,oc,gb);
                if(!tiled&&!_hit)failed.Add(state);return tiled;
                bool Stack(int dy,int width,BigInteger sg,BigInteger so,BigInteger sb)
                {
                    if(_hit)return false;
                    Charge(WorkStage.Columns,100L*_wide);
                    if(dy==height)return FillAcross(x+width,sg,so,sb);
                    bool filled=false;
                    Charge(WorkStage.Columns,45L*_wide*_rectanglesByWidth[width].Length);
                    foreach(var b in _rectanglesByWidth[width])
                    {
                        if(b.Width!=width||b.Height>height-dy||(b.Groups&sg)!=0)continue;
                        if(!Spend(true))return filled;
                        Charge(WorkStage.Columns,240L*_wide);
                        if(!Place(b,x,y+dy,_blocked|so,out var bits))continue;
                        _columnPicks.Add((b,x,y+dy));filled|=Stack(dy+b.Height,width,sg|b.Groups,so|bits,sb|GunBox(b,x,y+dy));
                        _columnPicks.RemoveAt(_columnPicks.Count-1);if(_hit)return filled;
                    }
                    return filled;
                }
            }
        }
        if(rootHeight==0&&depth<2&&!_hit)TryCover(groups,occupied,gunbox);
    }
    private int[] WidthOptions(int height,int remainingWidth,BigInteger groups)
    {
        Charge(WorkStage.Columns,130L*_wide);
        var key=(_blocks.Count,height,remainingWidth,groups);
        if(_widthOptions.TryGetValue(key,out var cached))return cached;
        var options=new List<(int Width,int Area,int Aspect)>();
        foreach(var pair in _rectanglesByWidth)
        {
            Charge(WorkStage.Columns,60);
            if(pair.Key>remainingWidth)continue;int area=-1,aspect=int.MaxValue;
            Charge(WorkStage.Columns,52L*_wide*pair.Value.Length);
            ulong sums=1;
            BigInteger wideSums=1;
            foreach(var b in pair.Value)if(b.Height<=height&&(b.Groups&groups)==0)
            {
                var score=Primary(b);area=Math.Max(area,score.Area);aspect=Math.Min(aspect,score.Aspect);
                if(height<64)sums|=sums<<b.Height;else wideSums|=wideSums<<b.Height;
            }
            // Relax block compatibility. Even with mutually overlapping group
            // choices allowed in this subset sum, some widths cannot stack.
            bool canStack=height<64?((sums>>height)&1)!=0:((wideSums>>height)&BigInteger.One)!=0;
            if(area>=0&&canStack)options.Add((pair.Key,area,aspect));
        }
        options.Sort((a,b)=>{int c=b.Area.CompareTo(a.Area);if(c!=0)return c;c=a.Aspect.CompareTo(b.Aspect);return c!=0?c:b.Width.CompareTo(a.Width);});
        int[] result=options.Select(z=>z.Width).ToArray();if(_widthOptions.Count<200000)_widthOptions.Add(key,result);return result;
    }
    private void WithPrefix(Func<bool> action)
    {
        Charge(WorkStage.Witness,350+160L*_columnPicks.Sum(p=>p.B.Slots.Length));
        int before=_placed.Count;
        foreach(var pick in _columnPicks)foreach(var q in pick.B.Slots)_placed.Add(q with{X=q.X+pick.X,Y=q.Y+pick.Y});
        action();_placed.RemoveRange(before,_placed.Count-before);
    }
    private void TryCover(BigInteger groups,BigInteger occupied,BigInteger gunbox)
    {
        if(_hit)return;
        Charge(WorkStage.CoverPrep,550+90L*_p.Items.Count+5L*_height*_p.Width);
        var residualKey=new ResidualKey(_height,_blocks.Count,groups,occupied,gunbox);
        if(_coverDead.Contains(residualKey)){_coverDeadHits++;return;}
        _coverCalls++;
        int remaining=_itemArea-_columnPicks.Sum(b=>b.B.Area);
        var free=_available&~occupied;int nfree=Pop(free),air=nfree-remaining;if(air<0)return;
        BigInteger optional=free&gunbox;int optionalCount=Pop(optional);
        var key=new GraphKey(_height,_blocks.Count,groups,occupied,optional);
        BitsetCoverGraph graph;
        BigInteger[] sortedVoids;
        if(_lastGraph is { } saved&&saved.Key==key){graph=saved.Graph;sortedVoids=saved.Voids;_graphCacheHits++;}
        else
        {
            _lastGraph=null;
            // Test the original void family and residual necessary conditions
            // *before* paying to allocate the dense column/row bitsets.
            var voids=new HashSet<BigInteger>();
            for(int amount=air;amount>=Math.Max(0,air-optionalCount);amount--)
            {
                Charge(WorkStage.CoverPrep,95);
                if(amount==0){voids.Add(0);continue;}
                for(int width=1;width<=_p.Width;width++)
                {
                    Charge(WorkStage.CoverPrep,70);
                    int rows=(amount+width-1)/width;if(rows>_height)continue;
                    for(int side=0;side<2;side++)
                    {
                        Charge(WorkStage.CoverPrep,185L*_wide*rows);
                        BigInteger bits=0;int left=amount;
                        for(int yy=_height-1;left>0;yy--)
                        {
                            int take=Math.Min(left,width);left-=take;int x=side==0?_p.Width-take:0;
                            bits|=((BigInteger.One<<take)-1)<<(yy*_p.Width+x);
                        }
                        if((bits&(_blocked|occupied))==0)voids.Add(bits);
                    }
                }
            }
            if(voids.Count==0)_precheckNoVoid++;
            var spaces=voids.ToList();
            var prepared=PrepareResidual(key,groups,free,optional,spaces,air);
            if(prepared==null){_columnResidualsCompleted++;_coverDead.Add(residualKey);return;}
            sortedVoids=spaces.OrderBy(b=>VoidPerimeter(b)).ThenBy(b=>b).ToArray();
            var sw=Stopwatch.StartNew();
            graph=new BitsetCoverGraph(this,groups,occupied,optional,prepared);
            Forget(key);
            _graphBuildMs+=sw.Elapsed.TotalMilliseconds;_graphBuilds++;
            _lastGraph=(key,graph,sortedVoids);
        }
        long ticks=Stopwatch.GetTimestamp();
        bool witnessed=false;
        foreach(var space in sortedVoids)
        {
            if(_hit)break;
            witnessed|=graph.Solve(this,space);
        }
        // The shape rule is bottom-connected air, not a hard-coded corner.
        // Preserve the corner-first stream, then permit the same arbitrary
        // air as slab residual search. Capture still checks the original rule.
        if(!_hit&&air>0&&!witnessed)witnessed=graph.Solve(this,0,true);
        _exactTicks+=Stopwatch.GetTimestamp()-ticks;
        if(!_hit)_columnResidualsCompleted++;
        if(witnessed)_columnResidualWitnessed++;
        if(!witnessed&&!_hit){_coverDead.Add(residualKey);_lastGraph=null;}
    }
    private int VoidPerimeter(BigInteger b)
    {
        if(b==0)return 0;
        int x0=_p.Width,y0=_height,x1=0,y1=0;
        Charge(WorkStage.CoverPrep,140+4L*b.GetByteCount(isUnsigned:true));
        var bytes=b.ToByteArray(isUnsigned:true);
        for(int k=0;k<bytes.Length;k++)
        {
            uint word=bytes[k];if(word==0)continue;
            Charge(WorkStage.CoverPrep,170);
            for(int bit=0;bit<8&&word!=0;bit++,word>>=1)
            {
                if((word&1)==0)continue;
                int i=k*8+bit;int x=i%_p.Width,y=i/_p.Width;
                x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
            }
        }
        return 2*(x1-x0+y1-y0+2);
    }
    private static int Pop(BigInteger value)
    {
        // Nonnegative occupancy masks: same set-bit count without per-bit BigInteger allocation.
        int len=value.GetByteCount(isUnsigned:true);
        Span<byte> bytes=len<=128?stackalloc byte[len]:new byte[len];
        value.TryWriteBytes(bytes,out _,isUnsigned:true);
        int n=0;
        foreach(uint raw in bytes)
        {
            uint b=raw-((raw>>1)&0x55);b=(b&0x33)+((b>>2)&0x33);n+=(int)((b+(b>>4))&0x0f);
        }
        return n;
    }

}
